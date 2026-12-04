using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MacroForge.Core;

/// <summary>GitHub Release 里的一份更新清单。</summary>
public sealed class UpdateInfo
{
    public string Version { get; set; } = "";
    public string Url { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Size { get; set; }
    public string Notes { get; set; } = "";
}

/// <summary>
/// 自动更新：读 GitHub Release 上的 macroforge-update.json，比对版本，
/// 下载到 data\update，校验 SHA256 后替换自身并重启。
/// </summary>
public static class UpdateService
{
    public const string RepoUrl = "https://github.com/FunnyGold/MacroForge";

    /// <summary>每个 Release 都上传同名清单，latest/download 永远指向最新一份。</summary>
    public const string ManifestUrl = RepoUrl + "/releases/latest/download/macroforge-update.json";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>程序的数据目录（由 App 启动时注入）。</summary>
    public static string DataDir { get; set; } = System.IO.Path.Combine(AppContext.BaseDirectory, "data");

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("MacroForge-Update");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        return c;
    }

    /// <summary>用 exe 的文件版本（发布时改的就是它），而不是程序集版本。</summary>
    public static Version CurrentVersion
    {
        get
        {
            try
            {
                string? path = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(path))
                {
                    var fi = FileVersionInfo.GetVersionInfo(path);
                    if (Version.TryParse(fi.FileVersion, out var v)) return Normalize(v);
                }
            }
            catch { /* ignore */ }
            return Normalize(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0));
        }
    }

    /// <summary>只比较 主.次.修订，忽略第四位，避免 1.1.1 和 1.1.1.0 被判成不同。</summary>
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    public static string CurrentVersionText
    {
        get
        {
            var v = CurrentVersion;
            return v.Revision > 0 ? $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    private static Version? ParseVersion(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string s = text.Trim().TrimStart('v', 'V');
        return Version.TryParse(s, out var v) ? Normalize(v) : null;
    }

    /// <summary>检查更新；有新版返回信息，已是最新返回 null，网络失败抛异常。</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        // 加时间参数，绕开 CDN/本地缓存
        string url = ManifestUrl + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string json;
        using (var resp = await Http.GetAsync(url, ct).ConfigureAwait(false))
        {
            resp.EnsureSuccessStatusCode();
            json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }

        var info = JsonSerializer.Deserialize<UpdateInfo>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (info is null || string.IsNullOrWhiteSpace(info.Url)) return null;

        var remote = ParseVersion(info.Version);
        if (remote is null) return null;
        return remote > CurrentVersion ? info : null;
    }

    /// <summary>下载并校验，成功返回本地 exe 路径。</summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<double>? progress,
        CancellationToken ct = default)
    {
        string dir = Path.Combine(DataDir, "update");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"MacroForge-{info.Version}.exe");
        string tmp = path + ".part";

        using (var resp = await Http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead, ct)
                   .ConfigureAwait(false))
        {
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? info.Size;

            await using var source = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using (var target = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None,
                             81920, useAsync: true))
            {
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    done += read;
                    if (total > 0) progress?.Report((double)done / total);
                }
            }
        }

        var file = new FileInfo(tmp);
        if (info.Size > 0 && file.Length != info.Size)
        {
            TryDelete(tmp);
            throw new InvalidOperationException($"下载大小不对（{file.Length} / {info.Size} 字节）");
        }

        if (!string.IsNullOrWhiteSpace(info.Sha256))
        {
            string hash;
            await using (var fs = File.OpenRead(tmp))
            {
                hash = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false));
            }
            if (!hash.Equals(info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(tmp);
                throw new InvalidOperationException("下载文件的 SHA256 校验失败，已丢弃");
            }
        }

        if (File.Exists(path)) TryDelete(path);
        File.Move(tmp, path);
        return path;
    }

    /// <summary>
    /// 用新 exe 替换自己并重启。正在运行的 exe 可以改名（Windows 允许），
    /// 所以先把自己改成 .old，再把新版放回原位；失败则回滚。
    /// </summary>
    public static bool ApplyAndRestart(string newExe, out string error)
    {
        error = "";
        try
        {
            string exe = Environment.ProcessPath
                         ?? Process.GetCurrentProcess().MainModule?.FileName
                         ?? "";
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            {
                error = "拿不到当前程序路径";
                return false;
            }

            string dir = Path.GetDirectoryName(exe) ?? ".";
            string old = exe + ".old";
            if (File.Exists(old)) TryDelete(old);

            File.Move(exe, old);
            try
            {
                File.Move(newExe, exe);
            }
            catch
            {
                File.Move(old, exe);   // 放回去，别把程序弄丢
                throw;
            }

            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                WorkingDirectory = dir
            });
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>清掉上次更新留下的 .old 和下载残留。</summary>
    public static void CleanupLeftovers()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                string old = exe + ".old";
                if (File.Exists(old)) TryDelete(old);
            }

            string dir = Path.Combine(DataDir, "update");
            if (Directory.Exists(dir))
            {
                foreach (var f in Directory.GetFiles(dir))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-7)) File.Delete(f);
                    }
                    catch { }
                }
            }
        }
        catch { /* ignore */ }
    }

    /// <summary>启动时在后台静默检查一次，只回报结果、不下载。</summary>
    public static async Task StartupCheckAsync(Action<string> report)
    {
        try
        {
            var info = await CheckAsync().ConfigureAwait(false);
            if (info is not null)
            {
                report($"发现新版本 {info.Version}，可在「设置 → 版本与更新」里更新");
            }
        }
        catch
        {
            // 没网、被墙、代理都能走到这里，静默忽略
        }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch { }
    }
}
