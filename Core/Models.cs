using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace MacroForge.Core;

public enum MouseButtonKind
{
    Left,
    Right,
    Middle,
    X1,
    X2
}

public enum StepKind
{
    Key,
    Text,
    MouseMove,
    MouseClick,
    Wheel,
    Delay,
    Note
}

public enum RecEventKind
{
    KeyDown,
    KeyUp,
    MouseMove,
    MouseDown,
    MouseUp,
    Wheel
}

// =====================================================================
// 连点器
// =====================================================================
public sealed class ClickerSettings
{
    public MouseButtonKind Button { get; set; } = MouseButtonKind.Left;
    public bool DoubleClick { get; set; }
    public int IntervalMs { get; set; } = 100;
    public bool RandomizeInterval { get; set; }
    public int JitterMs { get; set; } = 15;
    public bool UseFixedPosition { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public bool RandomizePosition { get; set; }
    public int PositionRadius { get; set; } = 4;
    public int ClickLimit { get; set; }
    public int PressMs { get; set; }

    [JsonIgnore]
    public double Cps => IntervalMs <= 0 ? 0 : 1000.0 / IntervalMs;
}

// =====================================================================
// 宏脚本
// =====================================================================
public sealed class MacroStep
{
    public StepKind Kind { get; set; } = StepKind.Key;

    /// <summary>按键步骤：可写 "A"、"Ctrl+C"、"侧键1"。</summary>
    public string Keys { get; set; } = "A";

    /// <summary>按键按住时长 / 鼠标点击按住时长（毫秒）。</summary>
    public int HoldMs { get; set; } = 30;

    public string Text { get; set; } = "";

    public int X { get; set; }
    public int Y { get; set; }
    public bool Relative { get; set; }

    /// <summary>鼠标平滑移动耗时（毫秒），0 表示瞬移。</summary>
    public int DurationMs { get; set; }

    public MouseButtonKind Button { get; set; } = MouseButtonKind.Left;

    /// <summary>点击次数 / 滚轮格数。</summary>
    public int Count { get; set; } = 1;

    /// <summary>重复执行之间的间隔（毫秒）。</summary>
    public int IntervalMs { get; set; } = 60;

    public int WheelDelta { get; set; } = -120;

    public int DelayMs { get; set; } = 200;

    /// <summary>该步骤整体重复次数。</summary>
    public int Repeat { get; set; } = 1;

    public string Note { get; set; } = "备注";

    [JsonIgnore]
    public string KindName => Kind switch
    {
        StepKind.Key => "按键",
        StepKind.Text => "文本",
        StepKind.MouseMove => "鼠标移动",
        StepKind.MouseClick => "鼠标点击",
        StepKind.Wheel => "滚轮",
        StepKind.Delay => "等待",
        StepKind.Note => "备注",
        _ => Kind.ToString()
    };

    [JsonIgnore]
    public string Summary
    {
        get
        {
            string body;
            switch (Kind)
            {
                case StepKind.Key:
                    body = string.IsNullOrWhiteSpace(Keys) ? "（未设置按键）" : Keys;
                    break;
                case StepKind.Text:
                    body = "\"" + (Text.Length > 24 ? Text[..24] + "…" : Text.Replace("\n", "⏎")) + "\"";
                    break;
                case StepKind.MouseMove:
                    body = Relative ? $"相对移动 ({X}, {Y})" : $"移动到 ({X}, {Y})";
                    if (DurationMs > 0) body += $" · {DurationMs}ms 平滑";
                    break;
                case StepKind.MouseClick:
                    body = $"{KeyNames.MouseButtonName(Button)}{(Count > 1 ? " " + Count + " 次" : "点击")}";
                    break;
                case StepKind.Wheel:
                    body = $"{(WheelDelta < 0 ? "向下" : "向上")}滚动 {Math.Abs(Count)} 格";
                    break;
                case StepKind.Delay:
                    body = $"等待 {DelayMs} ms";
                    break;
                default:
                    body = Note;
                    break;
            }
            if (Repeat > 1 && Kind != StepKind.Delay) body += $" ×{Repeat}";
            return body;
        }
    }
}

public sealed class Macro
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "新宏";

    public override string ToString() => Name;
    public string Description { get; set; } = "";
    public List<MacroStep> Steps { get; set; } = new();

    /// <summary>整体循环次数，0 表示无限循环。</summary>
    public int LoopCount { get; set; } = 1;

    public int LoopDelayMs { get; set; } = 100;

    /// <summary>播放速度百分比（50 ~ 400）。</summary>
    public int SpeedPercent { get; set; } = 100;

    public DateTime Updated { get; set; } = DateTime.Now;

    [JsonIgnore]
    public string Subtitle
    {
        get
        {
            string loop = LoopCount <= 0 ? "无限循环" : LoopCount == 1 ? "单次" : $"循环 {LoopCount} 次";
            return $"{Steps.Count} 个步骤 · {loop} · {SpeedPercent}%";
        }
    }

    [JsonIgnore]
    public string UpdatedText => Updated.ToString("MM-dd HH:mm");
}

// =====================================================================
// 键盘宏（触发键 → 按键序列）
// =====================================================================
public sealed class QuickMacro
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "新宏";

    public override string ToString() => Name;
    public string Trigger { get; set; } = "F1";

    /// <summary>空格分隔的按键序列，支持 "q"、"Ctrl+C"、"空格"。</summary>
    public string Keys { get; set; } = "q a d";

    public bool SuppressTrigger { get; set; } = true;
    public bool Enabled { get; set; } = true;
    public bool RepeatWhileHeld { get; set; }
    public int HoldMs { get; set; } = 35;
    public int IntervalMs { get; set; } = 80;

    [JsonIgnore]
    public string TriggerText => string.IsNullOrWhiteSpace(Trigger) ? "未设置" : Trigger;

    [JsonIgnore]
    public string KeyCountText
    {
        get
        {
            var list = Keys.Split(new[] { ' ', ',', ';', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return list.Length + " 个按键";
        }
    }
}

public sealed class QuickScheme
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "默认方案";
    public List<QuickMacro> Macros { get; set; } = new();
}

// =====================================================================
// 录制
// =====================================================================
public sealed class RecEvent
{
    public double T { get; set; }
    public RecEventKind Kind { get; set; }
    public int Vk { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public MouseButtonKind Button { get; set; }
    public int Delta { get; set; }
}

public sealed class Recording
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "未命名录制";

    public override string ToString() => Name;
    public DateTime Created { get; set; } = DateTime.Now;
    public double DurationMs { get; set; }
    public bool HasKeyboard { get; set; }
    public List<RecEvent> Events { get; set; } = new();

    [JsonIgnore]
    public string DurationText
    {
        get
        {
            var ts = TimeSpan.FromMilliseconds(DurationMs);
            return ts.TotalMinutes >= 1
                ? $"{(int)ts.TotalMinutes}:{ts.Seconds:00}.{ts.Milliseconds / 100}"
                : $"{ts.Seconds}.{ts.Milliseconds / 100:00} 秒";
        }
    }

    [JsonIgnore]
    public string InfoText
    {
        get
        {
            int moves = 0, clicks = 0, keys = 0, wheels = 0;
            foreach (var e in Events)
            {
                switch (e.Kind)
                {
                    case RecEventKind.MouseMove: moves++; break;
                    case RecEventKind.MouseDown: clicks++; break;
                    case RecEventKind.KeyDown: keys++; break;
                    case RecEventKind.Wheel: wheels++; break;
                }
            }

            var parts = new System.Collections.Generic.List<string> { $"{Events.Count} 个事件" };
            if (moves > 0) parts.Add($"移动 {moves}");
            if (clicks > 0) parts.Add($"点击 {clicks}");
            if (keys > 0) parts.Add($"按键 {keys}");
            if (wheels > 0) parts.Add($"滚轮 {wheels}");
            parts.Add(DurationText);
            parts.Add($"{Created:MM-dd HH:mm}");
            return string.Join(" · ", parts);
        }
    }

    [JsonIgnore]
    public string TypeText => HasKeyboard ? "键鼠" : "鼠标";
}

// =====================================================================
// 全局设置
// =====================================================================
public sealed class AppSettings
{
    public ClickerSettings Clicker { get; set; } = new();

    public string HotkeyClicker { get; set; } = "F6";
    public string HotkeyRecord { get; set; } = "F8";
    public string HotkeyPlayback { get; set; } = "F7";
    public string HotkeyStopAll { get; set; } = "F12";

    public bool MinimizeToTray { get; set; } = true;
    public bool StartMinimized { get; set; }
    public bool TopMost { get; set; }
    public bool SoundFeedback { get; set; } = true;

    public bool QuickMacroEnabled { get; set; } = true;
    public bool QuickMacroIgnoreSelf { get; set; } = true;
    public string ActiveSchemeId { get; set; } = "";

    public bool RecordMoves { get; set; } = true;
    public bool RecordKeys { get; set; } = true;
    public int MoveSampleMs { get; set; } = 8;

    public double PlaybackSpeed { get; set; } = 1.0;
    public int PlaybackLoops { get; set; } = 1;
    public bool PlaybackSmooth { get; set; } = true;

    public bool ScanCodeMode { get; set; }
    public bool AcceptSimulatedInput { get; set; }
    /// <summary>启动时自动到 GitHub 检查新版本（只提示，不自动安装）。</summary>
    public bool AutoCheckUpdate { get; set; } = true;
    public int LastPageIndex { get; set; }
}
