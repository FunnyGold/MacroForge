using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MacroForge.Core;

public enum RawMouseKind
{
    Move,
    Down,
    Up,
    Wheel,
    HWheel
}

public sealed class RawKeyEvent
{
    public int Vk { get; init; }
    public bool Down { get; init; }
    public bool Injected { get; init; }
    public bool Extended { get; init; }
    public long Timestamp { get; init; }
}

public sealed class RawMouseEvent
{
    public RawMouseKind Kind { get; init; }
    public MouseButtonKind Button { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int Delta { get; init; }
    public bool Injected { get; init; }
    public long Timestamp { get; init; }
}

/// <summary>
/// 全局低级键鼠钩子。运行在独立线程的消息循环上，避免界面卡顿影响计时；
/// 回调直接在该线程执行，处理逻辑必须足够快。
/// </summary>
public sealed class InputHookService : IDisposable
{
    private Thread? _thread;
    private IntPtr _kbHook = IntPtr.Zero;
    private IntPtr _msHook = IntPtr.Zero;
    private Native.LowLevelProc? _kbProc;
    private Native.LowLevelProc? _msProc;
    private uint _threadId;
    private volatile bool _running;
    private readonly ManualResetEventSlim _ready = new(false);

    private int _lastMoveX = int.MinValue;
    private int _lastMoveY = int.MinValue;
    private long _lastMoveTick;

    /// <summary>返回 true 表示拦截该事件（不再传给系统）。</summary>
    public Func<RawKeyEvent, bool>? KeyFilter { get; set; }

    public Func<RawMouseEvent, bool>? MouseFilter { get; set; }

    public bool IsRunning => _running;

    public bool Start()
    {
        if (_running) return true;
        _ready.Reset();
        _thread = new Thread(ThreadProc)
        {
            IsBackground = true,
            Name = "MacroForge.InputHook",
            Priority = ThreadPriority.Highest
        };
        _thread.Start();
        _ready.Wait(3000);
        return _running;
    }

    public void Stop()
    {
        if (_thread is null) return;
        if (_threadId != 0)
        {
            Native.PostThreadMessage(_threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }
        _thread.Join(1500);
        _thread = null;
        _threadId = 0;
        _running = false;
    }

    private void ThreadProc()
    {
        _threadId = Native.GetCurrentThreadId();
        IntPtr hMod = Native.GetModuleHandle(null);
        _kbProc = KbProc;
        _msProc = MsProc;
        _kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _kbProc, hMod, 0);
        _msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _msProc, hMod, 0);
        _running = _kbHook != IntPtr.Zero && _msHook != IntPtr.Zero;
        _ready.Set();
        if (!_running)
        {
            Log.Write("安装全局钩子失败，请检查安全软件拦截。");
            return;
        }

        while (Native.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
        {
            Native.TranslateMessage(ref msg);
            Native.DispatchMessage(ref msg);
        }

        if (_kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_kbHook);
        if (_msHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_msHook);
        _kbHook = _msHook = IntPtr.Zero;
        _running = false;
    }

    private IntPtr KbProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            try
            {
                int msg = wParam.ToInt32();
                bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
                var data = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
                var ev = new RawKeyEvent
                {
                    Vk = (int)data.vkCode,
                    Down = down,
                    Injected = (data.flags & Native.LLKHF_INJECTED) != 0,
                    Extended = (data.flags & Native.LLKHF_EXTENDED) != 0,
                    Timestamp = Environment.TickCount64
                };
                var filter = KeyFilter;
                if (filter is not null && filter(ev)) return (IntPtr)1;
            }
            catch (Exception ex)
            {
                Log.Write("键盘钩子异常：" + ex.Message);
            }
        }
        return Native.CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    private IntPtr MsProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            try
            {
                int msg = wParam.ToInt32();
                var data = Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                long now = Environment.TickCount64;

                RawMouseEvent? ev = null;
                switch (msg)
                {
                    case Native.WM_MOUSEMOVE:
                    {
                        int dx = data.pt.X - _lastMoveX;
                        int dy = data.pt.Y - _lastMoveY;
                        if (_lastMoveX == int.MinValue || dx != 0 || dy != 0)
                        {
                            if (now - _lastMoveTick >= 3 || _lastMoveX == int.MinValue)
                            {
                                _lastMoveX = data.pt.X;
                                _lastMoveY = data.pt.Y;
                                _lastMoveTick = now;
                                ev = new RawMouseEvent
                                {
                                    Kind = RawMouseKind.Move,
                                    X = data.pt.X,
                                    Y = data.pt.Y,
                                    Injected = (data.flags & Native.LLMHF_INJECTED) != 0,
                                    Timestamp = now
                                };
                            }
                        }
                        break;
                    }
                    case Native.WM_LBUTTONDOWN:
                    case Native.WM_LBUTTONUP:
                    case Native.WM_RBUTTONDOWN:
                    case Native.WM_RBUTTONUP:
                    case Native.WM_MBUTTONDOWN:
                    case Native.WM_MBUTTONUP:
                    case Native.WM_XBUTTONDOWN:
                    case Native.WM_XBUTTONUP:
                    {
                        bool down = msg is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN
                            or Native.WM_MBUTTONDOWN or Native.WM_XBUTTONDOWN;
                        MouseButtonKind btn = msg switch
                        {
                            Native.WM_RBUTTONDOWN or Native.WM_RBUTTONUP => MouseButtonKind.Right,
                            Native.WM_MBUTTONDOWN or Native.WM_MBUTTONUP => MouseButtonKind.Middle,
                            Native.WM_XBUTTONDOWN or Native.WM_XBUTTONUP =>
                                (data.mouseData >> 16) == 2 ? MouseButtonKind.X2 : MouseButtonKind.X1,
                            _ => MouseButtonKind.Left
                        };
                        ev = new RawMouseEvent
                        {
                            Kind = down ? RawMouseKind.Down : RawMouseKind.Up,
                            Button = btn,
                            X = data.pt.X,
                            Y = data.pt.Y,
                            Injected = (data.flags & Native.LLMHF_INJECTED) != 0,
                            Timestamp = now
                        };
                        break;
                    }
                    case Native.WM_MOUSEWHEEL:
                    case Native.WM_MOUSEHWHEEL:
                    {
                        int delta = (short)(data.mouseData >> 16);
                        ev = new RawMouseEvent
                        {
                            Kind = msg == Native.WM_MOUSEWHEEL ? RawMouseKind.Wheel : RawMouseKind.HWheel,
                            X = data.pt.X,
                            Y = data.pt.Y,
                            Delta = delta,
                            Injected = (data.flags & Native.LLMHF_INJECTED) != 0,
                            Timestamp = now
                        };
                        break;
                    }
                }

                if (ev is not null)
                {
                    var filter = MouseFilter;
                    if (filter is not null && filter(ev)) return (IntPtr)1;
                }
            }
            catch (Exception ex)
            {
                Log.Write("鼠标钩子异常：" + ex.Message);
            }
        }
        return Native.CallNextHookEx(_msHook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        Stop();
        _ready.Dispose();
    }
}
