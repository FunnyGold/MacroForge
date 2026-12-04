using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MacroForge.Core;

/// <summary>本地数据持久化：所有数据保存在程序目录的 data 文件夹内（绿色软件）。</summary>
public sealed class Storage
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string RootDir { get; }
    public string DataDir { get; }

    public string SettingsPath => Path.Combine(DataDir, "settings.json");
    public string MacrosPath => Path.Combine(DataDir, "macros.json");
    public string SchemesPath => Path.Combine(DataDir, "quickmacros.json");
    public string RecordingsPath => Path.Combine(DataDir, "recordings.json");
    public string LogPath => Path.Combine(DataDir, "log.txt");

    public Storage(string rootDir)
    {
        RootDir = rootDir;
        DataDir = Path.Combine(rootDir, "data");
        Directory.CreateDirectory(DataDir);
    }

    public AppSettings LoadSettings()
    {
        return LoadOrCreate(SettingsPath, () => new AppSettings()) ?? new AppSettings();
    }

    public List<Macro> LoadMacros()
    {
        var list = LoadOrCreate(MacrosPath, () => new List<Macro>());
        if (list is null || list.Count == 0)
        {
            var seeded = Seed.Macros();
            Save(MacrosPath, seeded);
            return seeded;
        }
        return list;
    }

    public List<QuickScheme> LoadSchemes()
    {
        var list = LoadOrCreate(SchemesPath, () => new List<QuickScheme>());
        if (list is null || list.Count == 0)
        {
            var seeded = Seed.Schemes();
            Save(SchemesPath, seeded);
            return seeded;
        }
        return list;
    }

    public List<Recording> LoadRecordings()
    {
        return LoadOrCreate(RecordingsPath, () => new List<Recording>()) ?? new List<Recording>();
    }

    public void SaveSettings(AppSettings s) => Save(SettingsPath, s);
    public void SaveMacros(List<Macro> macros) => Save(MacrosPath, macros);
    public void SaveSchemes(List<QuickScheme> schemes) => Save(SchemesPath, schemes);
    public void SaveRecordings(List<Recording> recs) => Save(RecordingsPath, recs);

    private static T? LoadOrCreate<T>(string path, Func<T> factory)
    {
        try
        {
            if (!File.Exists(path)) return factory();
            string json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json)) return factory();
            return JsonSerializer.Deserialize<T>(json, Json);
        }
        catch (Exception ex)
        {
            try
            {
                File.Copy(path, path + ".bad", true);
            }
            catch { /* ignore */ }
            Log.Write($"读取 {Path.GetFileName(path)} 失败：{ex.Message}");
            return factory();
        }
    }

    public void Save<T>(string path, T value)
    {
        try
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Json), new UTF8Encoding(false));
            if (File.Exists(path))
            {
                File.Replace(tmp, path, null, true);
            }
            else
            {
                File.Move(tmp, path);
            }
        }
        catch (Exception ex)
        {
            Log.Write($"保存 {Path.GetFileName(path)} 失败：{ex.Message}");
        }
    }

    /// <summary>把某个对象导出为独立的 json 文件。</summary>
    public static void Export<T>(string path, T value)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(value, Json), new UTF8Encoding(false));
    }

    public static T? Import<T>(string path)
    {
        string json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<T>(json, Json);
    }
}

/// <summary>简易日志：内存环形缓冲 + 文件追加。</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static readonly List<string> Buffer = new();
    private static string? _file;

    public static event Action<string>? Written;

    public static void Init(string path)
    {
        _file = path;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
            {
                File.Delete(path);
            }
        }
        catch { /* ignore */ }
    }

    public static void Write(string message)
    {
        string line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        lock (Gate)
        {
            Buffer.Add(line);
            if (Buffer.Count > 400) Buffer.RemoveRange(0, Buffer.Count - 400);
            try
            {
                if (_file is not null) File.AppendAllText(_file, line + Environment.NewLine);
            }
            catch { /* ignore */ }
        }
        try
        {
            Written?.Invoke(line);
        }
        catch { /* ignore */ }
    }

    public static string[] Snapshot()
    {
        lock (Gate) return Buffer.ToArray();
    }
}

/// <summary>首次运行时生成的示例数据。</summary>
internal static class Seed
{
    public static List<Macro> Macros() => new()
    {
        new Macro
        {
            Name = "示例 · 连点 10 下",
            Description = "在当前位置连续点击 10 次，每 120ms 一次。",
            LoopCount = 1,
            Steps =
            {
                new MacroStep
                {
                    Kind = StepKind.MouseClick,
                    Button = MouseButtonKind.Left,
                    Count = 10,
                    IntervalMs = 120,
                    HoldMs = 20
                }
            }
        },
        new Macro
        {
            Name = "示例 · 自动保存",
            Description = "按下 Ctrl+S，等待半秒，再输入一段文字。",
            Steps =
            {
                new MacroStep { Kind = StepKind.Key, Keys = "Ctrl+S", HoldMs = 30 },
                new MacroStep { Kind = StepKind.Delay, DelayMs = 500 },
                new MacroStep { Kind = StepKind.Text, Text = "MacroForge 你好！" }
            }
        }
    };

    public static List<QuickScheme> Schemes() => new()
    {
        new QuickScheme
        {
            Name = "默认方案",
            Macros =
            {
                new QuickMacro
                {
                    Name = "示例 · F1 连按 A/D",
                    Trigger = "F1",
                    Keys = "a d a d a d",
                    Enabled = false,
                    IntervalMs = 80,
                    HoldMs = 35
                }
            }
        }
    };
}
