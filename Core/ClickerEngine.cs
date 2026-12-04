using System;
using System.Diagnostics;
using System.Threading;

namespace MacroForge.Core;

/// <summary>连点器引擎：高精度独立线程，支持随机间隔 / 随机坐标 / 次数限制。</summary>
public sealed class ClickerEngine : IDisposable
{
    private Thread? _thread;
    private CancellationTokenSource? _cts;
    private readonly object _gate = new();
    private volatile bool _running;
    private readonly Random _rnd = new();

    public ClickerSettings Settings { get; set; } = new();

    public bool IsRunning => _running;

    public int ClickCount { get; private set; }

    public double ElapsedMs { get; private set; }

    /// <summary>运行状态变化（在后台线程触发）。</summary>
    public event Action? StateChanged;

    public bool Start()
    {
        lock (_gate)
        {
            if (_running) return true;
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            ClickCount = 0;
            ElapsedMs = 0;
            _running = true;
            _thread = new Thread(() => Run(ct))
            {
                IsBackground = true,
                Name = "MacroForge.Clicker",
                Priority = ThreadPriority.Highest
            };
            _thread.Start();
        }
        SafeRaiseState();
        Log.Write($"连点器启动：{KeyNames.MouseButtonName(Settings.Button)}，间隔 {Settings.IntervalMs}ms");
        return true;
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        Thread? t;
        lock (_gate)
        {
            if (!_running) return;
            cts = _cts;
            t = _thread;
        }
        try
        {
            cts?.Cancel();
        }
        catch { /* ignore */ }
        if (t is not null && t != Thread.CurrentThread)
        {
            t.Join(2000);
        }
    }

    public void Toggle()
    {
        if (_running) Stop();
        else Start();
    }

    private void Run(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        double nextDue = 0;
        int count = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var s = Settings;

                if (s.UseFixedPosition)
                {
                    int x = s.X;
                    int y = s.Y;
                    if (s.RandomizePosition && s.PositionRadius > 0)
                    {
                        x += _rnd.Next(-s.PositionRadius, s.PositionRadius + 1);
                        y += _rnd.Next(-s.PositionRadius, s.PositionRadius + 1);
                    }
                    InputSender.MouseMove(x, y);
                    Thread.Sleep(2);
                }
                else if (s.RandomizePosition && s.PositionRadius > 0)
                {
                    InputSender.MouseMoveRelative(_rnd.Next(-s.PositionRadius, s.PositionRadius + 1),
                                                  _rnd.Next(-s.PositionRadius, s.PositionRadius + 1));
                }

                if (s.DoubleClick)
                {
                    InputSender.DoubleClick(s.Button, s.PressMs, 20);
                }
                else
                {
                    InputSender.Click(s.Button, s.PressMs);
                }

                count++;
                ClickCount = count;
                ElapsedMs = sw.Elapsed.TotalMilliseconds;

                if (s.ClickLimit > 0 && count >= s.ClickLimit)
                {
                    break;
                }

                int interval = s.IntervalMs;
                if (s.RandomizeInterval && s.JitterMs > 0)
                {
                    interval += _rnd.Next(-s.JitterMs, s.JitterMs + 1);
                }
                if (interval < 1) interval = 1;

                nextDue += interval;
                WaitUntil(sw, nextDue, ct);
            }
        }
        catch (OperationCanceledException) { /* 正常停止 */ }
        catch (Exception ex)
        {
            Log.Write("连点器异常：" + ex.Message);
        }
        finally
        {
            lock (_gate)
            {
                _running = false;
                ElapsedMs = sw.Elapsed.TotalMilliseconds;
            }
            SafeRaiseState();
            Log.Write($"连点器停止，共点击 {ClickCount} 次");
        }
    }

    private static void WaitUntil(Stopwatch sw, double dueMs, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            double remain = dueMs - sw.Elapsed.TotalMilliseconds;
            if (remain <= 0) return;
            if (remain > 12) Thread.Sleep(8);
            else if (remain > 1.5) Thread.Sleep(1);
            else Thread.SpinWait(120);
        }
    }

    private void SafeRaiseState()
    {
        try
        {
            StateChanged?.Invoke();
        }
        catch { /* ignore */ }
    }

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }
}
