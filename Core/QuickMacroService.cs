using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace MacroForge.Core;

/// <summary>键盘宏：按下触发键后按顺序发送一串按键。运行在钩子线程之外。</summary>
public sealed class QuickMacroService : IDisposable
{
    private readonly object _gate = new();
    private readonly HashSet<int> _heldMods = new();
    private readonly Dictionary<string, CancellationTokenSource> _running = new();
    /// <summary>已触发但还没松开的触发键（防止长按自动重复时反复触发）。</summary>
    private readonly HashSet<string> _armed = new();

    public bool Enabled { get; set; } = true;

    public QuickScheme? Scheme { get; set; }

    public event Action<QuickMacro>? Triggered;
    public event Action<QuickMacro>? Finished;

    public bool IsAnyRunning
    {
        get
        {
            lock (_gate) return _running.Count > 0;
        }
    }

    public bool HandleKey(RawKeyEvent e)
    {
        int vk = e.Vk;
        bool isMod = KeyNames.IsModifierVk(vk);

        if (isMod)
        {
            lock (_gate)
            {
                if (e.Down) _heldMods.Add(vk);
                else _heldMods.Remove(vk);
            }
            return false;
        }

        if (!Enabled || Scheme is null) return false;

        if (!e.Down)
        {
            lock (_gate) _armed.Remove("k:" + vk);
            CancelMatchingHoldTriggers(vk, null);
            return false;
        }

        Mods mods = CurrentMods();
        QuickMacro? match = FindKeyMacro(vk, mods);
        if (match is null) return false;

        lock (_gate)
        {
            // 长按会不断产生 KeyDown，只在第一次按下时触发
            if (!_armed.Add("k:" + vk)) return match.SuppressTrigger;
        }

        Start(match);
        return match.SuppressTrigger;
    }

    public bool HandleMouse(RawMouseEvent e)
    {
        if (!Enabled || Scheme is null) return false;

        if (e.Kind == RawMouseKind.Up)
        {
            lock (_gate) _armed.Remove("m:" + e.Button);
            CancelMatchingHoldTriggers(0, e.Button);
            return false;
        }
        if (e.Kind != RawMouseKind.Down) return false;

        QuickMacro? match = FindMouseMacro(e.Button);
        if (match is null) return false;

        lock (_gate)
        {
            if (!_armed.Add("m:" + e.Button)) return match.SuppressTrigger;
        }

        Start(match);
        return match.SuppressTrigger;
    }

    private Mods CurrentMods()
    {
        Mods m = Mods.None;
        lock (_gate)
        {
            foreach (int vk in _heldMods)
            {
                m |= KeyNames.ModsOf(vk);
            }
        }
        return m;
    }

    private QuickMacro? FindKeyMacro(int vk, Mods held)
    {
        var scheme = Scheme;
        if (scheme is null) return null;

        foreach (var m in scheme.Macros)
        {
            if (!m.Enabled) continue;
            if (!KeyNames.TryParseCombo(m.Trigger, out int tvk, out Mods tmods)) continue;
            if (KeyNames.IsMouseKey(tvk)) continue;
            if (tvk != vk) continue;
            if (tmods != held) continue;
            return m;
        }
        return null;
    }

    private QuickMacro? FindMouseMacro(MouseButtonKind button)
    {
        var scheme = Scheme;
        if (scheme is null) return null;
        Mods held = CurrentMods();

        foreach (var m in scheme.Macros)
        {
            if (!m.Enabled) continue;
            if (!KeyNames.TryParseCombo(m.Trigger, out int tvk, out Mods tmods)) continue;
            if (!KeyNames.IsMouseKey(tvk)) continue;
            if (KeyNames.ToMouseButton(tvk) != button) continue;
            if (tmods != held) continue;
            return m;
        }
        return null;
    }

    private void CancelMatchingHoldTriggers(int vk, MouseButtonKind? button)
    {
        var scheme = Scheme;
        if (scheme is null) return;

        List<QuickMacro> toStop = new();
        foreach (var m in scheme.Macros)
        {
            if (!m.RepeatWhileHeld) continue;
            if (!KeyNames.TryParseCombo(m.Trigger, out int tvk, out _)) continue;
            if (KeyNames.IsMouseKey(tvk))
            {
                if (button is not null && KeyNames.ToMouseButton(tvk) == button.Value) toStop.Add(m);
            }
            else if (tvk == vk && vk != 0)
            {
                toStop.Add(m);
            }
        }

        foreach (var m in toStop) StopMacro(m.Id);
    }

    private void Start(QuickMacro m)
    {
        CancellationTokenSource cts;
        lock (_gate)
        {
            if (_running.ContainsKey(m.Id)) return; // 防止连击叠加
            cts = new CancellationTokenSource();
            _running[m.Id] = cts;
        }

        try
        {
            Triggered?.Invoke(m);
        }
        catch { /* ignore */ }

        var thread = new Thread(() =>
        {
            try
            {
                RunSequence(m, cts.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Log.Write("键盘宏异常：" + ex.Message);
            }
            finally
            {
                lock (_gate)
                {
                    if (_running.TryGetValue(m.Id, out var cur) && cur == cts)
                    {
                        _running.Remove(m.Id);
                    }
                }
                cts.Dispose();
                try
                {
                    Finished?.Invoke(m);
                }
                catch { /* ignore */ }
            }
        })
        {
            IsBackground = true,
            Name = "MacroForge.QuickMacro",
            Priority = ThreadPriority.AboveNormal
        };
        thread.Start();
    }

    private static List<(int vk, Mods mods)> ParseSequence(string keys)
    {
        var list = new List<(int, Mods)>();
        var parts = (keys ?? "").Split(new[] { ' ', ',', ';', '\t', '\r', '\n' },
            StringSplitOptions.RemoveEmptyEntries);
        foreach (var p in parts)
        {
            if (KeyNames.TryParseCombo(p, out int vk, out Mods mods))
            {
                list.Add((vk, mods));
            }
            else
            {
                Log.Write($"键盘宏中无法识别的按键：{p}");
            }
        }
        return list;
    }

    private void RunSequence(QuickMacro m, CancellationToken ct)
    {
        var seq = ParseSequence(m.Keys);
        if (seq.Count == 0) return;

        int interval = Math.Max(1, m.IntervalMs);
        int hold = Math.Max(1, m.HoldMs);

        do
        {
            foreach (var (vk, mods) in seq)
            {
                ct.ThrowIfCancellationRequested();
                InputSender.Combo(vk, mods, hold);
                MacroPlayer.SleepMs(interval, ct);
            }
            if (m.RepeatWhileHeld) MacroPlayer.SleepMs(30, ct);
        }
        while (m.RepeatWhileHeld && !ct.IsCancellationRequested);
    }

    private void StopMacro(string id)
    {
        lock (_gate)
        {
            if (_running.TryGetValue(id, out var cts))
            {
                try
                {
                    cts.Cancel();
                }
                catch { /* ignore */ }
            }
        }
    }

    public void StopAll()
    {
        List<CancellationTokenSource> all;
        lock (_gate)
        {
            all = _running.Values.ToList();
        }
        foreach (var cts in all)
        {
            try
            {
                cts.Cancel();
            }
            catch { /* ignore */ }
        }
    }

    public void ClearModifiers()
    {
        lock (_gate)
        {
            _heldMods.Clear();
            _armed.Clear();
        }
    }

    public void Dispose()
    {
        StopAll();
    }
}
