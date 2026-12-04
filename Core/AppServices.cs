using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;

namespace MacroForge.Core;

/// <summary>全局服务容器：数据、引擎、钩子、热键的组装与调度。</summary>
public sealed class AppServices : IDisposable
{
    public static AppServices? Current { get; private set; }

    public Storage Storage { get; }
    public AppSettings Settings { get; private set; }
    public List<Macro> Macros { get; private set; }
    public List<QuickScheme> Schemes { get; private set; }
    public List<Recording> Recordings { get; private set; }

    public ClickerEngine Clicker { get; } = new();
    public MacroPlayer Player { get; } = new();
    public Recorder Recorder { get; } = new();
    public QuickMacroService Quick { get; } = new();
    public InputHookService Hooks { get; } = new();
    public GlobalHotkeyManager Hotkeys { get; } = new();

    public Dispatcher Dispatcher { get; }

    public event Action<string>? Status;
    public event Action? StateChanged;
    public event Action? HotkeysApplied;

    /// <summary>最近一次设置热键失败的原因（成功或重新应用时清空）。</summary>
    public string? LastHotkeyError { get; private set; }

    /// <summary>正在等待用户按下按键以捕获热键（由设置窗口使用）。</summary>
    public Action<string?>? CaptureCallback { get; set; }

    /// <summary>由录制页注册：全局"播放"热键触发时执行。</summary>
    public Func<bool>? PlaybackHandler { get; set; }

    /// <summary>请求主窗口切换到指定页面。</summary>
    public event Action<int>? NavigateRequested;

    /// <summary>刚创建的宏 Id，供宏脚本页切换后自动选中。</summary>
    public string? PendingMacroId { get; set; }

    public void NavigateTo(int index)
    {
        try
        {
            NavigateRequested?.Invoke(index);
        }
        catch { /* ignore */ }
    }

    private int _hClicker = -1;
    private int _hRecord = -1;
    private int _hPlay = -1;
    private int _hStop = -1;
    private volatile int _lastClickerClicks;

    private AppServices(Storage storage, Dispatcher dispatcher)
    {
        Storage = storage;
        Dispatcher = dispatcher;
        Settings = storage.LoadSettings();
        Macros = storage.LoadMacros();
        Schemes = storage.LoadSchemes();
        Recordings = storage.LoadRecordings();

        Clicker.Settings = Settings.Clicker;
        Quick.Enabled = Settings.QuickMacroEnabled;
        Quick.Scheme = ActiveScheme;

        Clicker.StateChanged += OnEngineState;
        Player.StateChanged += OnEngineState;
        Quick.Triggered += m => SetStatus($"键盘宏触发：{m.Name}");
        Quick.Finished += _ => OnEngineState();

        InputSender.UseScanCode = Settings.ScanCodeMode;
    }

    public static AppServices Create(string baseDir, Dispatcher dispatcher)
    {
        var storage = new Storage(baseDir);
        Log.Init(storage.LogPath);
        var services = new AppServices(storage, dispatcher);
        Current = services;
        Log.Write("MacroForge 启动");
        return services;
    }

    public QuickScheme? ActiveScheme
    {
        get
        {
            if (Schemes.Count == 0) return null;
            var found = Schemes.FirstOrDefault(s => s.Id == Settings.ActiveSchemeId);
            return found ?? Schemes[0];
        }
    }

    public void SetActiveScheme(string id)
    {
        Settings.ActiveSchemeId = id;
        Quick.Scheme = ActiveScheme;
        SaveSettings();
    }

    // ------------------------------------------------------------------
    // 启动 / 关闭
    // ------------------------------------------------------------------
    public void Start()
    {
        if (!Hooks.Start())
        {
            SetStatus("全局钩子安装失败，录制与键盘宏不可用（请检查安全软件）");
        }

        Hooks.KeyFilter = OnKeyEvent;
        Hooks.MouseFilter = OnMouseEvent;

        ApplyHotkeys();

        Clicker.StateChanged += () => _lastClickerClicks = Clicker.ClickCount;
    }

    public void ApplyHotkeys()
    {
        Hotkeys.Unregister(_hClicker);
        Hotkeys.Unregister(_hRecord);
        Hotkeys.Unregister(_hPlay);
        Hotkeys.Unregister(_hStop);
        _hotkeyOwners.Clear();
        _reserved.Clear();
        LastHotkeyError = null;
        foreach (var hk in new[] { Settings.HotkeyClicker, Settings.HotkeyRecord, Settings.HotkeyPlayback, Settings.HotkeyStopAll })
        {
            if (!KeyNames.IsNone(hk)) _reserved.Add(Canonical(hk));
        }

        _hClicker = Apply("连点器", Settings.HotkeyClicker, ref _goodClicker, ToggleClicker, k => Settings.HotkeyClicker = k);
        _hRecord = Apply("录制", Settings.HotkeyRecord, ref _goodRecord, ToggleRecording, k => Settings.HotkeyRecord = k);
        _hPlay = Apply("回放", Settings.HotkeyPlayback, ref _goodPlay, () =>
        {
            var handler = PlaybackHandler;
            if (handler is null || !handler())
            {
                SetStatus("当前没有可回放的录制（请到「键鼠录制」页选择一条）");
            }
        }, k => Settings.HotkeyPlayback = k);
        _hStop = Apply("全部停止", Settings.HotkeyStopAll, ref _goodStop, () => StopAll(true), k => Settings.HotkeyStopAll = k);

        SaveSettings();
        HotkeysApplied?.Invoke();
    }

    /// <summary>已占用的热键 -> 功能名，用来发现用户把两个功能设成同一个键。</summary>
    private readonly Dictionary<string, string> _hotkeyOwners = new();

    /// <summary>四个功能当前配置的键，降低备选键时不能占用它们。</summary>
    private readonly HashSet<string> _reserved = new();

    // 每个功能最近一次真正注册成功的键，用来在设置失败时退回
    private string _goodClicker = "";
    private string _goodRecord = "";
    private string _goodPlay = "";
    private string _goodStop = "";

    /// <summary>设为「无」时直接跳过注册；设置失败则退回上一次可用的键，避免界面显示一个不生效的热键。</summary>
    private int Apply(string label, string combo, ref string lastGood, Action action, Action<string> onChanged)
    {
        if (KeyNames.IsNone(combo))
        {
            lastGood = "";
            return -1;
        }

        if (KeyNames.TryParseCombo(combo, out int mvk, out _) && KeyNames.IsMouseKey(mvk))
        {
            if (LastHotkeyError is null)
            {
                LastHotkeyError = $"全局热键不支持鼠标按键（{combo}）。\n\n请改用键盘上的键；鼠标侧键可以用在「键盘宏」的触发键上。";
            }
            SetStatus("全局热键不支持鼠标按键，请改用键盘上的键");
            return Revert(label, combo, lastGood, action, onChanged);
        }

        string key = Canonical(combo);
        if (_hotkeyOwners.TryGetValue(key, out var owner))
        {
            if (LastHotkeyError is null)
            {
                LastHotkeyError = $"{combo} 已经分配给「{owner}」了。\n\n同一个组合键不能给两个功能用，请换一个。";
            }
            SetStatus($"「{owner}」和「{label}」都设成了 {combo}，{label}已跳过");
            return Revert(label, combo, lastGood, action, onChanged);
        }

        int id = Register(combo, new[] { "Ctrl+" + combo, "Ctrl+Alt+" + combo }, action, onChanged, out string actual);
        if (id >= 0)
        {
            _hotkeyOwners[Canonical(actual)] = label;
            lastGood = actual;
            return id;
        }

        return Revert(label, combo, lastGood, action, onChanged);
    }

    /// <summary>新键没生效时，把设置恢复成上次可用的键并重新注册。</summary>
    private int Revert(string label, string combo, string lastGood, Action action, Action<string> onChanged)
    {
        if (lastGood.Length > 0 && Canonical(lastGood) == Canonical(combo)) return -1;

        string restore = lastGood;
        onChanged(restore);           // 恢复了设置（可能是空 = 无）
        if (restore.Length == 0)
        {
            SetStatus($"{label}热键 {combo} 没有生效，已恢复为「无」");
            return -1;
        }

        int id = Register(restore, new[] { "Ctrl+" + restore, "Ctrl+Alt+" + restore }, action, onChanged, out string actual);
        if (id >= 0)
        {
            _hotkeyOwners[Canonical(actual)] = label;
            SetStatus($"{label}热键 {combo} 没有生效，已退回 {actual}");
        }
        return id;
    }

    private static string Canonical(string combo)
    {
        return KeyNames.TryParseCombo(combo, out int vk, out Mods mods)
            ? KeyNames.Describe(vk, mods)
            : combo.Trim().ToUpperInvariant();
    }

    /// <summary>注册热键，失败时依次尝试备选组合，并把实际生效的组合写回设置。</summary>
    private int Register(string preferred, string[] fallbacks, Action action, Action<string> onChanged, out string actual)
    {
        actual = preferred;
        int id = Hotkeys.Register(preferred, action);
        if (id >= 0) return id;

        foreach (var combo in fallbacks)
        {
            // 备选键不能抢别的功能已经在用的组合，否则会把它悄悄顶掉
            string ck = Canonical(combo);
            if (_reserved.Contains(ck) || _hotkeyOwners.ContainsKey(ck)) continue;
            id = Hotkeys.Register(combo, action);
            if (id >= 0)
            {
                actual = combo;
                onChanged(combo);
                SetStatus($"热键 {preferred} 已被占用，已自动改用 {combo}");
                return id;
            }
        }

        LastHotkeyError = $"{preferred} 注册失败：这个组合键已被其他程序占用。\n\n请换一个键（试试带 Ctrl 或 Alt 的组合）。";
        SetStatus($"热键 {preferred} 注册失败，请在「设置」中换一个组合键");
        return -1;
    }

    // ------------------------------------------------------------------
    // 钩子路由（运行在钩子线程，务必快速返回）
    // ------------------------------------------------------------------
    private bool OnKeyEvent(RawKeyEvent e)
    {
        // 1) 热键捕获模式：放在注入过滤之前，这样远程桌面/键盘软件送来的按键也能用来设置热键
        var capture = CaptureCallback;
        if (capture is not null)
        {
            if (!e.Down) return true;
            if (KeyNames.IsModifierVk(e.Vk)) return true; // 等待真正的按键
            if (e.Vk == 0x1B)
            {
                CaptureCallback = null;
                Dispatch(() => capture(null));
                return true;
            }
            string combo = BuildComboFromLiveKeys(e.Vk);
            CaptureCallback = null;
            Dispatch(() => capture(combo));
            return true;
        }

        if (!AcceptInput(e.Injected)) return false;

        // 2) 录制
        if (Recorder.IsRecording)
        {
            if (!IsRecordHotkey(e)) Recorder.FeedKey(e);
        }

        // 3) 键盘宏
        if (Settings.QuickMacroEnabled && Quick.Enabled && !(Settings.QuickMacroIgnoreSelf && IsSelfForeground()))
        {
            return Quick.HandleKey(e);
        }

        return false;
    }

    private bool OnMouseEvent(RawMouseEvent e)
    {
        // 热键捕获同样放行模拟输入（远程桌面 / 键鼠驱动）
        var capture = CaptureCallback;
        if (capture is not null)
        {
            if (e.Kind != RawMouseKind.Down) return true;
            int vk = KeyNames.ToVk(e.Button);
            string combo = BuildComboFromLiveKeys(vk);
            CaptureCallback = null;
            Dispatch(() => capture(combo));
            return true;
        }

        if (!AcceptInput(e.Injected)) return false;
        if (Recorder.IsRecording) Recorder.FeedMouse(e);

        if (Settings.QuickMacroEnabled && Quick.Enabled && !(Settings.QuickMacroIgnoreSelf && IsSelfForeground()))
        {
            return Quick.HandleMouse(e);
        }
        return false;
    }

    private static readonly uint MyPid = (uint)Environment.ProcessId;

    /// <summary>是否处理该事件（默认忽略其他程序注入的模拟输入，避免死循环）。</summary>
    private bool AcceptInput(bool injected) => !injected || Settings.AcceptSimulatedInput;

    /// <summary>当前前台窗口是否属于本程序（避免在界面里打字时误触发宏）。</summary>
    private static bool IsSelfForeground()
    {
        try
        {
            IntPtr h = Native.GetForegroundWindow();
            if (h == IntPtr.Zero) return false;
            Native.GetWindowThreadProcessId(h, out uint pid);
            return pid == MyPid;
        }
        catch
        {
            return false;
        }
    }

    private string BuildComboFromLiveKeys(int vk)
    {
        Mods mods = Mods.None;
        if (InputSender.IsKeyDown(0x11) || InputSender.IsKeyDown(0xA2) || InputSender.IsKeyDown(0xA3)) mods |= Mods.Ctrl;
        if (InputSender.IsKeyDown(0x12) || InputSender.IsKeyDown(0xA4) || InputSender.IsKeyDown(0xA5)) mods |= Mods.Alt;
        if (InputSender.IsKeyDown(0x10) || InputSender.IsKeyDown(0xA0) || InputSender.IsKeyDown(0xA1)) mods |= Mods.Shift;
        if (InputSender.IsKeyDown(0x5B) || InputSender.IsKeyDown(0x5C)) mods |= Mods.Win;
        return KeyNames.Describe(vk, mods);
    }

    private bool IsRecordHotkey(RawKeyEvent e)
    {
        if (!KeyNames.TryParseCombo(Settings.HotkeyRecord, out int vk, out Mods mods)) return false;
        if (e.Vk != vk) return false;
        Mods live = Mods.None;
        if (InputSender.IsKeyDown(0x11)) live |= Mods.Ctrl;
        if (InputSender.IsKeyDown(0x12)) live |= Mods.Alt;
        if (InputSender.IsKeyDown(0x10)) live |= Mods.Shift;
        if (InputSender.IsKeyDown(0x5B)) live |= Mods.Win;
        return live == mods;
    }

    private void Dispatch(Action action)
    {
        try
        {
            Dispatcher.BeginInvoke(action);
        }
        catch { /* 程序退出中 */ }
    }

    // ------------------------------------------------------------------
    // 动作
    // ------------------------------------------------------------------
    public void ToggleClicker()
    {
        if (Clicker.IsRunning)
        {
            Clicker.Stop();
            SetStatus("连点器已停止");
        }
        else
        {
            Clicker.Settings = Settings.Clicker;
            Clicker.Start();
            SetStatus("连点器开始运行");
        }
        Beep(Clicker.IsRunning);
        OnEngineState();
    }

    public void StopClicker()
    {
        Clicker.Stop();
        OnEngineState();
    }

    public void StartRecording()
    {
        Recorder.Start(Settings.RecordMoves, Settings.RecordKeys, Settings.MoveSampleMs);
        Log.Write($"开始录制（移动={Settings.RecordMoves} 键盘={Settings.RecordKeys} 采样={Settings.MoveSampleMs}ms）");
        SetStatus(KeyNames.IsNone(Settings.HotkeyRecord)
            ? "录制中… 再点一次「停止录制」结束"
            : "录制中… 按 " + Settings.HotkeyRecord + " 停止");
        Beep(true);
        OnEngineState();
    }

    public void ToggleRecording()
    {
        if (Recorder.IsRecording)
        {
            var rec = Recorder.Stop();
            if (rec is not null) TrimSelfClicks(rec);
            if (rec is not null && rec.Events.Count > 0)
            {
                Recordings.Insert(0, rec);
                SaveRecordings();
                SetStatus($"录制完成：{rec.Events.Count} 个事件，已保存");
            }
            else
            {
                SetStatus("录制已取消（没有记录到事件）");
            }
            Beep(false);
        }
        else
        {
            StartRecording();
        }
        OnEngineState();
    }

    /// <summary>
    /// 去掉录制结尾那次「点停止按钮」的点击。
    /// 用户常用鼠标结束录制，那一下点击会被钩子记录下来，回放时会去点自己界面。
    /// 只删这一次点击及它之后的鼠标事件，绝不删之前的移动轨迹。
    /// </summary>
    private void TrimSelfClicks(Recording rec)
    {
        try
        {
            var win = System.Windows.Application.Current?.MainWindow;
            if (win is null || !win.IsVisible) return;

            IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
            if (hwnd == IntPtr.Zero) return;
            if (!Native.GetWindowRect(hwnd, out var r)) return;
            if (rec.Events.Count == 0) return;

            // 从结尾往前找「最后一次按在窗口里的鼠标按下」——就是点停止按钮那一下
            double tailFrom = rec.DurationMs - 1500;
            int stopIdx = -1;
            for (int i = rec.Events.Count - 1; i >= 0; i--)
            {
                var e2 = rec.Events[i];
                if (e2.T < tailFrom) break;
                if (e2.Kind != RecEventKind.MouseDown) continue;
                if (e2.X >= r.Left && e2.X <= r.Right && e2.Y >= r.Top && e2.Y <= r.Bottom)
                {
                    stopIdx = i;
                    break;
                }
            }
            // 按 F8 结束（没有点窗口）时不动任何东西
            if (stopIdx < 0) return;

            // 只删这一次按下和它之后的鼠标事件，之前的轨迹原样保留
            int removed = 0;
            for (int i = rec.Events.Count - 1; i >= stopIdx; i--)
            {
                if (rec.Events[i].Kind is RecEventKind.MouseMove or RecEventKind.MouseDown
                    or RecEventKind.MouseUp or RecEventKind.Wheel)
                {
                    rec.Events.RemoveAt(i);
                    removed++;
                }
                else
                {
                    break;
                }
            }

            if (removed > 0)
            {
                double last = rec.Events.Count > 0 ? rec.Events[^1].T : 0;
                if (rec.DurationMs > last) rec.DurationMs = last;
                Log.Write($"录制结尾的「停止」点击（{removed} 个鼠标事件）已忽略");
            }
        }
        catch { /* ignore */ }
    }

    public void StopAll(bool includeRecording = true)
    {
        Clicker.Stop();
        Player.Stop();
        Quick.StopAll();

        if (includeRecording && Recorder.IsRecording)
        {
            var rec = Recorder.Stop();
            if (rec is not null) TrimSelfClicks(rec);
            if (rec is not null && rec.Events.Count > 0)
            {
                Recordings.Insert(0, rec);
                SaveRecordings();
            }
        }

        SetStatus("已停止全部任务");
        OnEngineState();
    }

    public void Beep(bool start)
    {
        if (!Settings.SoundFeedback) return;
        try
        {
            System.Media.SystemSounds.Asterisk.Play();
        }
        catch { /* ignore */ }
    }

    public void SetStatus(string message)
    {
        Status?.Invoke(message);
        Log.Write(message);
    }

    private void OnEngineState()
    {
        try
        {
            StateChanged?.Invoke();
        }
        catch { /* ignore */ }
    }

    // ------------------------------------------------------------------
    // 持久化
    // ------------------------------------------------------------------
    public void SaveSettings()
    {
        Settings.Clicker = Clicker.Settings;
        Storage.SaveSettings(Settings);
    }

    public void SaveMacros()
    {
        Storage.SaveMacros(Macros);
        OnEngineState();
    }

    public void SaveSchemes()
    {
        Storage.SaveSchemes(Schemes);
        OnEngineState();
    }

    public void SaveRecordings()
    {
        Storage.SaveRecordings(Recordings);
        OnEngineState();
    }

    /// <summary>恢复默认设置（保留宏与录制数据）。</summary>
    public void ResetSettings()
    {
        Settings = new AppSettings();
        Clicker.Settings = Settings.Clicker;
        Quick.Enabled = Settings.QuickMacroEnabled;
        Quick.Scheme = ActiveScheme;
        InputSender.UseScanCode = Settings.ScanCodeMode;
        SaveSettings();
        ApplyHotkeys();
        OnEngineState();
    }

    public void Dispose()
    {
        try
        {
            CaptureCallback = null;
            SaveSettings();
        }
        catch { /* ignore */ }

        Clicker.Dispose();
        Player.Dispose();
        Quick.Dispose();
        Hooks.Dispose();
        Hotkeys.Dispose();
        Current = null;
        Log.Write("MacroForge 退出");
    }
}
