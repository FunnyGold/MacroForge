using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace MacroForge.Core;

[Flags]
public enum Mods
{
    None = 0,
    Ctrl = 1,
    Shift = 2,
    Alt = 4,
    Win = 8
}

/// <summary>键名与虚拟键码之间的相互转换（含鼠标键与组合键解析）。</summary>
public static class KeyNames
{
    public const int VkLButton = 0x01;
    public const int VkRButton = 0x02;
    public const int VkMButton = 0x04;
    public const int VkXButton1 = 0x05;
    public const int VkXButton2 = 0x06;

    private static readonly Dictionary<int, string> Names = new();
    private static readonly Dictionary<string, int> Lookup = new(StringComparer.OrdinalIgnoreCase);

    static KeyNames()
    {
        void Add(int vk, string name, params string[] aliases)
        {
            Names[vk] = name;
            Lookup[name] = vk;
            Lookup[vk.ToString()] = vk;
            Lookup["0x" + vk.ToString("X2")] = vk;
            foreach (var a in aliases) Lookup[a] = vk;
        }

        Add(VkLButton, "鼠标左键", "lbutton", "lmb", "left", "左键", "鼠标左");
        Add(VkRButton, "鼠标右键", "rbutton", "rmb", "right", "右键", "鼠标右");
        Add(VkMButton, "鼠标中键", "mbutton", "mmb", "middle", "中键", "滚轮");
        Add(VkXButton1, "侧键1", "xbutton1", "x1", "mouse4", "侧键1", "鼠标4");
        Add(VkXButton2, "侧键2", "xbutton2", "x2", "mouse5", "侧键2", "鼠标5");

        Add(0x08, "退格", "backspace", "back", "bs");
        Add(0x09, "Tab", "tab", "制表");
        Add(0x0D, "回车", "enter", "return", "确定");
        Add(0x1B, "Esc", "escape", "退出");
        Add(0x20, "空格", "space", "空");
        Add(0x14, "CapsLock", "caps", "大写");
        Add(0x21, "PageUp", "pgup", "pgup", "上一页");
        Add(0x22, "PageDown", "pgdn", "pagedown", "下一页");
        Add(0x23, "End", "end", "行尾");
        Add(0x24, "Home", "home", "行首");
        Add(0x25, "←", "left", "arrowleft", "左");
        Add(0x26, "↑", "up", "arrowup", "上");
        Add(0x27, "→", "right", "arrowright", "右");
        Add(0x28, "↓", "down", "arrowdown", "下");
        Add(0x2C, "PrintScreen", "printscreen", "prtsc", "截图");
        Add(0x2D, "Insert", "insert", "ins", "插入");
        Add(0x2E, "Delete", "delete", "del", "删除");

        for (int i = 0; i <= 9; i++) Add(0x30 + i, i.ToString(), "num" + i);
        for (int i = 0; i < 26; i++) Add(0x41 + i, ((char)('A' + i)).ToString());

        for (int i = 0; i < 10; i++) Add(0x60 + i, "小键盘" + i, "num" + i, "numpad" + i);
        Add(0x6A, "小键盘*", "nummultiply", "numpad*", "小键盘乘");
        Add(0x6B, "小键盘+", "numplus", "numpad+", "小键盘加");
        Add(0x6D, "小键盘-", "numminus", "numpad-", "小键盘减");
        Add(0x6E, "小键盘.", "numdecimal", "numpad.", "小键盘点");
        Add(0x6F, "小键盘/", "numdivide", "numpad/", "小键盘除");
        Add(0x0C, "小键盘回车", "numpadenter");
        Add(0x90, "NumLock", "numlock", "数字锁定");
        Add(0x91, "ScrollLock", "scrolllock", "scroll");

        for (int i = 1; i <= 24; i++) Add(0x6F + i, "F" + i, "f" + i);
        Add(0x6F + 1, "F1", "f1");

        Add(0x10, "Shift", "shift");
        Add(0x11, "Ctrl", "ctrl", "control");
        Add(0x12, "Alt", "alt");
        Add(0x5B, "Win", "win", "lwin", "开始");
        Add(0x5C, "Win", "rwin");
        Add(0x5D, "菜单键", "apps", "menu");

        Add(0xBA, ";", "semicolon", "分号");
        Add(0xBB, "=", "equals", "equal", "等号");
        Add(0xBC, ",", "comma", "逗号");
        Add(0xBD, "-", "minus", "减号");
        Add(0xBE, ".", "period", "dot", "句号");
        Add(0xBF, "/", "slash", "斜杠");
        Add(0xC0, "`", "grave", "tilde", "反引号");
        Add(0xDB, "[", "lbracket", "左括号");
        Add(0xDC, "\\", "backslash", "反斜杠");
        Add(0xDD, "]", "rbracket", "右括号");
        Add(0xDE, "'", "quote", "单引号");

        // F1 的别名重复登记（修正上面的循环）
        Lookup["F1"] = 0x70;
        Names[0x70] = "F1";
    }

    public static string NameOf(int vk)
    {
        if (Names.TryGetValue(vk, out var n)) return n;
        return "VK" + vk.ToString("X2");
    }

    public static bool TryParseKey(string? text, out int vk)
    {
        vk = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (Lookup.TryGetValue(text, out vk)) return true;
        if (text.Length == 1 && char.IsLetter(text[0]))
        {
            vk = char.ToUpperInvariant(text[0]);
            return true;
        }
        return false;
    }

    public static bool IsModifierVk(int vk) =>
        vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;

    public static Mods ModsOf(int vk) => vk switch
    {
        0x11 or 0xA2 or 0xA3 => Mods.Ctrl,
        0x10 or 0xA0 or 0xA1 => Mods.Shift,
        0x12 or 0xA4 or 0xA5 => Mods.Alt,
        0x5B or 0x5C => Mods.Win,
        _ => Mods.None
    };

    /// <summary>规范化修饰键显示顺序：Ctrl → Alt → Shift → Win。</summary>
    public static string Describe(int vk, Mods mods)
    {
        var sb = new StringBuilder();
        if ((mods & Mods.Ctrl) != 0) sb.Append("Ctrl+");
        if ((mods & Mods.Alt) != 0) sb.Append("Alt+");
        if ((mods & Mods.Shift) != 0) sb.Append("Shift+");
        if ((mods & Mods.Win) != 0) sb.Append("Win+");
        sb.Append(NameOf(vk));
        return sb.ToString();
    }

    /// <summary>空值或「无」表示这个热键被关闭。</summary>
    public static bool IsNone(string? hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey)) return true;
        return hotkey.Trim() switch
        {
            "无" or "没有" or "none" or "None" or "off" or "-" => true,
            _ => false
        };
    }

    /// <summary>用于界面显示的热键文本（关闭时显示「无」）。</summary>
    public static string Display(string? hotkey) => IsNone(hotkey) ? "无" : hotkey!.Trim();

    /// <summary>解析 "Ctrl+Shift+A" / "x1" / "F6" 这类写法。</summary>
    public static bool TryParseCombo(string? text, out int vk, out Mods mods)
    {
        vk = 0;
        mods = Mods.None;
        if (string.IsNullOrWhiteSpace(text)) return false;

        string[] parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;

        // 允许 "+" 本身作为按键
        if (parts.Length == 1 && text.Trim() == "+")
        {
            vk = 0xBB;
            return true;
        }

        for (int i = 0; i < parts.Length - 1; i++)
        {
            string p = parts[i];
            if (p.Equals("ctrl", StringComparison.OrdinalIgnoreCase) || p.Equals("control", StringComparison.OrdinalIgnoreCase))
                mods |= Mods.Ctrl;
            else if (p.Equals("shift", StringComparison.OrdinalIgnoreCase)) mods |= Mods.Shift;
            else if (p.Equals("alt", StringComparison.OrdinalIgnoreCase)) mods |= Mods.Alt;
            else if (p.Equals("win", StringComparison.OrdinalIgnoreCase)) mods |= Mods.Win;
            else return false;
        }

        return TryParseKey(parts[^1], out vk);
    }

    public static bool IsMouseKey(int vk) => vk is >= VkLButton and <= VkXButton2 && vk != 0x03;

    public static MouseButtonKind ToMouseButton(int vk) => vk switch
    {
        VkRButton => MouseButtonKind.Right,
        VkMButton => MouseButtonKind.Middle,
        VkXButton1 => MouseButtonKind.X1,
        VkXButton2 => MouseButtonKind.X2,
        _ => MouseButtonKind.Left
    };

    public static int ToVk(MouseButtonKind b) => b switch
    {
        MouseButtonKind.Right => VkRButton,
        MouseButtonKind.Middle => VkMButton,
        MouseButtonKind.X1 => VkXButton1,
        MouseButtonKind.X2 => VkXButton2,
        _ => VkLButton
    };

    public static string MouseButtonName(MouseButtonKind b) => b switch
    {
        MouseButtonKind.Right => "右键",
        MouseButtonKind.Middle => "中键",
        MouseButtonKind.X1 => "侧键1",
        MouseButtonKind.X2 => "侧键2",
        _ => "左键"
    };
}
