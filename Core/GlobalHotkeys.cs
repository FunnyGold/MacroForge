using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace MacroForge.Core;

/// <summary>全局热键（RegisterHotKey），可与其他程序共存。</summary>
public sealed class GlobalHotkeyManager : IDisposable
{
    private HwndSource? _source;
    private readonly Dictionary<int, Action> _actions = new();
    private readonly Dictionary<int, string> _combos = new();
    private int _nextId = 0x4D00;

    public GlobalHotkeyManager()
    {
        try
        {
            var p = new HwndSourceParameters("MacroForge.HotkeySink")
            {
                Width = 0,
                Height = 0,
                PositionX = 0,
                PositionY = 0,
                WindowStyle = unchecked((int)0x80000000), // WS_POPUP
                ParentWindow = new IntPtr(-3) // HWND_MESSAGE
            };
            _source = new HwndSource(p);
            _source.AddHook(WndProc);
        }
        catch (Exception ex)
        {
            Log.Write("创建热键窗口失败：" + ex.Message);
            _source = null;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_actions.TryGetValue(id, out var action))
            {
                handled = true;
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    Log.Write("热键处理异常：" + ex.Message);
                }
            }
        }
        return IntPtr.Zero;
    }

    /// <summary>注册组合键；失败返回 -1 并给出原因。</summary>
    public int Register(string combo, Action action)
    {
        if (_source is null) return -1;
        if (!KeyNames.TryParseCombo(combo, out int vk, out Mods mods)) return -1;
        if (KeyNames.IsMouseKey(vk)) return -1;

        int id = _nextId++;
        uint mod = Native.MOD_NOREPEAT;
        if ((mods & Mods.Ctrl) != 0) mod |= Native.MOD_CONTROL;
        if ((mods & Mods.Alt) != 0) mod |= Native.MOD_ALT;
        if ((mods & Mods.Shift) != 0) mod |= Native.MOD_SHIFT;
        if ((mods & Mods.Win) != 0) mod |= Native.MOD_WIN;

        if (!Native.RegisterHotKey(_source.Handle, id, mod, (uint)vk))
        {
            int err = Marshal.GetLastWin32Error();
            Log.Write($"注册热键 {combo} 失败（错误码 {err}），可能已被其他程序占用。");
            return -1;
        }

        // WM_HOTKEY 对模拟输入同样有效，因此这里过滤掉「我们自己刚注入了这个键」的情况，
        // 否则宏里发送 F6/F8/F7/F12 会把连点器/录制/回放开关误触发。
        int hotkeyVk = vk;
        _actions[id] = () =>
        {
            if (InputSender.WasInjectedRecently(hotkeyVk)) return;
            action();
        };
        _combos[id] = combo;
        return id;
    }

    public void Unregister(int id)
    {
        if (id < 0 || _source is null) return;
        if (_actions.Remove(id))
        {
            Native.UnregisterHotKey(_source.Handle, id);
            _combos.Remove(id);
        }
    }

    public void UnregisterAll()
    {
        if (_source is null) return;
        foreach (int id in new List<int>(_actions.Keys))
        {
            Native.UnregisterHotKey(_source.Handle, id);
        }
        _actions.Clear();
        _combos.Clear();
    }

    public void Dispose()
    {
        UnregisterAll();
        _source?.RemoveHook(WndProc);
        _source?.Dispose();
        _source = null;
    }
}
