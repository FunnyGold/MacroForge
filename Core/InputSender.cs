using System;
using System.Threading;

namespace MacroForge.Core;

/// <summary>鼠标 / 键盘输入模拟（SendInput）。</summary>
public static class InputSender
{
    /// <summary>兼容模式：按键以扫描码发送（部分游戏只识别扫描码）。</summary>
    public static bool UseScanCode { get; set; }

    private static readonly uint InputSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.INPUT>();

    // 记录最近一次自己注入的按键，避免宏/录制回放时把自己发的 F6/F8 当成用户按键
    private static int _lastInjectVk;
    private static long _lastInjectTick;

    private static void MarkInjected(int vk)
    {
        if (vk <= 0) return;
        _lastInjectVk = vk;
        _lastInjectTick = Environment.TickCount64;
    }

    /// <summary>该按键是否是我们自己刚注入的（用于过滤自身触发的全局热键）。</summary>
    public static bool WasInjectedRecently(int vk, int windowMs = 250)
    {
        return vk > 0 && _lastInjectVk == vk && Environment.TickCount64 - _lastInjectTick <= windowMs;
    }

    public static void MouseMove(int x, int y)
    {
        Native.ToAbsolute(x, y, out int nx, out int ny);
        var inp = new Native.INPUT[1];
        inp[0].type = Native.INPUT_MOUSE;
        inp[0].u.mi.dx = nx;
        inp[0].u.mi.dy = ny;
        inp[0].u.mi.dwFlags = Native.MOUSEEVENTF_MOVE | Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK;
        Native.SendInput(1, inp, (int)InputSize);
    }

    public static void MouseMoveRelative(int dx, int dy)
    {
        var inp = new Native.INPUT[1];
        inp[0].type = Native.INPUT_MOUSE;
        inp[0].u.mi.dx = dx;
        inp[0].u.mi.dy = dy;
        inp[0].u.mi.dwFlags = Native.MOUSEEVENTF_MOVE;
        Native.SendInput(1, inp, (int)InputSize);
    }

    private static void MouseFlag(uint downFlag, uint upFlag, bool down, uint data = 0)
    {
        var inp = new Native.INPUT[1];
        inp[0].type = Native.INPUT_MOUSE;
        inp[0].u.mi.mouseData = data;
        inp[0].u.mi.dwFlags = down ? downFlag : upFlag;
        Native.SendInput(1, inp, (int)InputSize);
    }

    public static void MouseButtonDown(MouseButtonKind b)
    {
        switch (b)
        {
            case MouseButtonKind.Right: MouseFlag(Native.MOUSEEVENTF_RIGHTDOWN, 0, true); break;
            case MouseButtonKind.Middle: MouseFlag(Native.MOUSEEVENTF_MIDDLEDOWN, 0, true); break;
            case MouseButtonKind.X1: MouseFlag(Native.MOUSEEVENTF_XDOWN, 0, true, Native.XBUTTON1); break;
            case MouseButtonKind.X2: MouseFlag(Native.MOUSEEVENTF_XDOWN, 0, true, Native.XBUTTON2); break;
            default: MouseFlag(Native.MOUSEEVENTF_LEFTDOWN, 0, true); break;
        }
    }

    public static void MouseButtonUp(MouseButtonKind b)
    {
        switch (b)
        {
            case MouseButtonKind.Right: MouseFlag(0, Native.MOUSEEVENTF_RIGHTUP, false); break;
            case MouseButtonKind.Middle: MouseFlag(0, Native.MOUSEEVENTF_MIDDLEUP, false); break;
            case MouseButtonKind.X1: MouseFlag(0, Native.MOUSEEVENTF_XUP, false, Native.XBUTTON1); break;
            case MouseButtonKind.X2: MouseFlag(0, Native.MOUSEEVENTF_XUP, false, Native.XBUTTON2); break;
            default: MouseFlag(0, Native.MOUSEEVENTF_LEFTUP, false); break;
        }
    }

    public static void Click(MouseButtonKind b, int pressMs = 0)
    {
        MouseButtonDown(b);
        if (pressMs > 0) Thread.Sleep(pressMs);
        MouseButtonUp(b);
    }

    public static void DoubleClick(MouseButtonKind b, int pressMs = 0, int gapMs = 15)
    {
        Click(b, pressMs);
        if (gapMs > 0) Thread.Sleep(gapMs);
        Click(b, pressMs);
    }

    public static void Wheel(int delta, bool horizontal = false)
    {
        var inp = new Native.INPUT[1];
        inp[0].type = Native.INPUT_MOUSE;
        inp[0].u.mi.mouseData = unchecked((uint)delta);
        inp[0].u.mi.dwFlags = horizontal ? Native.MOUSEEVENTF_HWHEEL : Native.MOUSEEVENTF_WHEEL;
        Native.SendInput(1, inp, (int)InputSize);
    }

    public static void KeyDown(int vk)
    {
        var inp = new Native.INPUT[1];
        inp[0].type = Native.INPUT_KEYBOARD;
        uint flags = 0;
        ushort scan = 0;
        if (UseScanCode)
        {
            flags |= Native.KEYEVENTF_SCANCODE;
            scan = (ushort)Native.MapVirtualKey((uint)vk, Native.MAPVK_VK_TO_VSC);
        }
        if (Native.IsExtendedKey(vk)) flags |= Native.KEYEVENTF_EXTENDEDKEY;
        inp[0].u.ki.wVk = (ushort)vk;
        inp[0].u.ki.wScan = scan;
        inp[0].u.ki.dwFlags = flags;
        Native.SendInput(1, inp, (int)InputSize);
        MarkInjected(vk);
    }

    public static void KeyUp(int vk)
    {
        var inp = new Native.INPUT[1];
        inp[0].type = Native.INPUT_KEYBOARD;
        uint flags = Native.KEYEVENTF_KEYUP;
        ushort scan = 0;
        if (UseScanCode)
        {
            flags |= Native.KEYEVENTF_SCANCODE;
            scan = (ushort)Native.MapVirtualKey((uint)vk, Native.MAPVK_VK_TO_VSC);
        }
        if (Native.IsExtendedKey(vk)) flags |= Native.KEYEVENTF_EXTENDEDKEY;
        inp[0].u.ki.wVk = (ushort)vk;
        inp[0].u.ki.wScan = scan;
        inp[0].u.ki.dwFlags = flags;
        Native.SendInput(1, inp, (int)InputSize);
        MarkInjected(vk);
    }

    public static void KeyPress(int vk, int holdMs = 20)
    {
        KeyDown(vk);
        if (holdMs > 0) Thread.Sleep(holdMs);
        KeyUp(vk);
    }

    /// <summary>按下组合键，例如 Ctrl+C。</summary>
    public static void Combo(int vk, Mods mods, int holdMs = 30)
    {
        var pressed = new System.Collections.Generic.List<int>(4);
        if ((mods & Mods.Ctrl) != 0) { KeyDown(0x11); pressed.Add(0x11); }
        if ((mods & Mods.Alt) != 0) { KeyDown(0x12); pressed.Add(0x12); }
        if ((mods & Mods.Shift) != 0) { KeyDown(0x10); pressed.Add(0x10); }
        if ((mods & Mods.Win) != 0) { KeyDown(0x5B); pressed.Add(0x5B); }
        if (pressed.Count > 0) Thread.Sleep(8);

        if (KeyNames.IsMouseKey(vk))
        {
            Click(KeyNames.ToMouseButton(vk), holdMs);
        }
        else
        {
            KeyPress(vk, holdMs);
        }

        for (int i = pressed.Count - 1; i >= 0; i--) KeyUp(pressed[i]);
    }

    /// <summary>输入一段文本（Unicode，不依赖输入法）。</summary>
    public static void Text(string text, int perCharDelayMs = 4)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (char ch in text)
        {
            if (ch == '\n')
            {
                KeyPress(0x0D, 15);
            }
            else if (ch == '\r')
            {
                continue;
            }
            else
            {
                SendUnicode(ch, true);
                SendUnicode(ch, false);
            }
            if (perCharDelayMs > 0) Thread.Sleep(perCharDelayMs);
        }
    }

    private static void SendUnicode(char ch, bool down)
    {
        var inp = new Native.INPUT[1];
        inp[0].type = Native.INPUT_KEYBOARD;
        inp[0].u.ki.wVk = 0;
        inp[0].u.ki.wScan = ch;
        inp[0].u.ki.dwFlags = Native.KEYEVENTF_UNICODE | (down ? 0u : Native.KEYEVENTF_KEYUP);
        Native.SendInput(1, inp, (int)InputSize);
    }

    public static void GetCursor(out int x, out int y)
    {
        Native.GetCursorPos(out var p);
        x = p.X;
        y = p.Y;
    }

    public static bool IsKeyDown(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;
}
