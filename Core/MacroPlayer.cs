using System;
using System.Diagnostics;
using System.Threading;

namespace MacroForge.Core;

/// <summary>宏脚本 / 键鼠录制的回放引擎。</summary>
public sealed class MacroPlayer : IDisposable
{
    private Thread? _thread;
    private CancellationTokenSource? _cts;
    private volatile bool _running;
    private volatile string _status = "";

    public bool IsRunning => _running;
    public string Status => _status;
    public int CurrentLoop { get; private set; }
    public int TotalLoops { get; private set; }
    public double Progress { get; private set; }

    public event Action? StateChanged;

    public bool PlayMacro(Macro macro, int loops, int speedPercent)
    {
        if (macro is null || macro.Steps.Count == 0) return false;
        if (!Begin()) return false;
        TotalLoops = loops <= 0 ? -1 : loops;
        var ct = _cts!.Token;
        _thread = new Thread(() =>
        {
            try
            {
                RunMacro(macro, loops, speedPercent, ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Log.Write("宏播放异常：" + ex.Message);
            }
            finally
            {
                Finish("宏播放结束");
            }
        })
        {
            IsBackground = true,
            Name = "MacroForge.MacroPlayer"
        };
        _thread.Start();
        return true;
    }

    public bool PlayRecording(Recording rec, double speed, int loops, bool smooth)
    {
        if (rec is null || rec.Events.Count == 0) return false;
        if (!Begin()) return false;
        TotalLoops = loops <= 0 ? -1 : loops;
        var ct = _cts!.Token;
        _thread = new Thread(() =>
        {
            try
            {
                RunRecording(rec, speed, loops, smooth, ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Log.Write("录制回放异常：" + ex.Message);
            }
            finally
            {
                Finish("回放结束");
            }
        })
        {
            IsBackground = true,
            Name = "MacroForge.RecordPlayer"
        };
        _thread.Start();
        return true;
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
        }
        catch { /* ignore */ }
        var t = _thread;
        if (t is not null && t != Thread.CurrentThread && !t.Join(2000))
        {
            // 线程未能及时退出，交给后台收尾
        }
    }

    private bool Begin()
    {
        if (_running) return false;
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        _running = true;
        Progress = 0;
        CurrentLoop = 0;
        _status = "启动中…";
        SafeRaise();
        return true;
    }

    private void Finish(string message)
    {
        _running = false;
        _status = message;
        Progress = 1;
        SafeRaise();
        Log.Write(message);
    }

    private void SafeRaise()
    {
        try
        {
            StateChanged?.Invoke();
        }
        catch { /* ignore */ }
    }

    private void RunMacro(Macro macro, int loops, int speedPercent, CancellationToken ct)
    {
        double factor = 100.0 / Math.Clamp(speedPercent, 10, 500);
        int loop = 0;
        while (!ct.IsCancellationRequested)
        {
            loop++;
            CurrentLoop = loop;
            int index = 0;
            int total = Math.Max(1, macro.Steps.Count);
            foreach (var step in macro.Steps)
            {
                ct.ThrowIfCancellationRequested();
                index++;
                _status = $"第 {loop} 轮 · 步骤 {index}/{total} · {step.KindName}";
                Progress = (index - 1.0) / total;
                ExecuteStep(step, factor, ct);
            }
            if (loops > 0 && loop >= loops) break;
            SleepMs((int)Math.Round(macro.LoopDelayMs * factor), ct);
        }
    }

    private void ExecuteStep(MacroStep step, double factor, CancellationToken ct)
    {
        int repeat = Math.Max(1, step.Repeat);
        for (int r = 0; r < repeat; r++)
        {
            ct.ThrowIfCancellationRequested();
            switch (step.Kind)
            {
                case StepKind.Key:
                {
                    if (KeyNames.TryParseCombo(step.Keys, out int vk, out Mods mods))
                    {
                        InputSender.Combo(vk, mods, Math.Max(1, (int)(step.HoldMs * factor)));
                    }
                    else
                    {
                        Log.Write($"无法识别的按键：{step.Keys}");
                    }
                    break;
                }
                case StepKind.Text:
                    InputSender.Text(step.Text ?? "");
                    break;
                case StepKind.MouseMove:
                {
                    InputSender.GetCursor(out int cx, out int cy);
                    int tx = step.Relative ? cx + step.X : step.X;
                    int ty = step.Relative ? cy + step.Y : step.Y;
                    if (step.DurationMs > 0)
                    {
                        SmoothMove(cx, cy, tx, ty, (int)(step.DurationMs * factor), ct);
                    }
                    else
                    {
                        InputSender.MouseMove(tx, ty);
                    }
                    break;
                }
                case StepKind.MouseClick:
                {
                    int count = Math.Max(1, step.Count);
                    for (int i = 0; i < count; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        InputSender.Click(step.Button, Math.Max(0, (int)(step.HoldMs * factor)));
                        if (i < count - 1) SleepMs((int)(step.IntervalMs * factor), ct);
                    }
                    break;
                }
                case StepKind.Wheel:
                {
                    int count = Math.Max(1, step.Count);
                    for (int i = 0; i < count; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        InputSender.Wheel(step.WheelDelta);
                        SleepMs((int)(step.IntervalMs * factor), ct);
                    }
                    break;
                }
                case StepKind.Delay:
                    SleepMs((int)(step.DelayMs * factor), ct);
                    break;
                case StepKind.Note:
                default:
                    break;
            }

            if (r < repeat - 1) SleepMs((int)(step.IntervalMs * factor), ct);
        }
    }

    private void RunRecording(Recording rec, double speed, int loops, bool smooth, CancellationToken ct)
    {
        speed = Math.Clamp(speed, 0.1, 10.0);
        int loop = 0;
        while (!ct.IsCancellationRequested)
        {
            loop++;
            CurrentLoop = loop;
            var sw = Stopwatch.StartNew();
            double lastX = -1, lastY = -1;
            double lastT = 0;
            int total = rec.Events.Count;
            int index = 0;

            foreach (var e in rec.Events)
            {
                ct.ThrowIfCancellationRequested();
                index++;
                double target = e.T / speed;
                double remain = target - sw.Elapsed.TotalMilliseconds;
                if (remain > 0) SleepMs((int)Math.Round(remain), ct);
                Progress = (double)index / total;

                if (index % 20 == 0)
                {
                    _status = $"回放中 {Progress * 100:0}%（第 {loop} 轮）";
                }

                switch (e.Kind)
                {
                    case RecEventKind.MouseMove:
                    {
                        if (smooth && lastX >= 0 && target - lastT > 8)
                        {
                            double dur = Math.Min(40, target - lastT);
                            SmoothMove((int)lastX, (int)lastY, e.X, e.Y, (int)dur, ct);
                        }
                        else
                        {
                            InputSender.MouseMove(e.X, e.Y);
                        }
                        lastX = e.X;
                        lastY = e.Y;
                        lastT = target;
                        break;
                    }
                    case RecEventKind.MouseDown:
                        InputSender.MouseButtonDown(e.Button);
                        break;
                    case RecEventKind.MouseUp:
                        InputSender.MouseButtonUp(e.Button);
                        break;
                    case RecEventKind.Wheel:
                        InputSender.Wheel(e.Delta);
                        break;
                    case RecEventKind.KeyDown:
                        InputSender.KeyDown(e.Vk);
                        break;
                    case RecEventKind.KeyUp:
                        InputSender.KeyUp(e.Vk);
                        break;
                }
            }

            if (loops > 0 && loop >= loops) break;
            SleepMs(60, ct);
        }
    }

    private static void SmoothMove(int x0, int y0, int x1, int y1, int durationMs, CancellationToken ct)
    {
        if (durationMs <= 0)
        {
            InputSender.MouseMove(x1, y1);
            return;
        }
        int steps = Math.Max(2, Math.Min(60, durationMs / 8));
        for (int i = 1; i <= steps; i++)
        {
            ct.ThrowIfCancellationRequested();
            double t = (double)i / steps;
            int x = (int)Math.Round(x0 + (x1 - x0) * t);
            int y = (int)Math.Round(y0 + (y1 - y0) * t);
            InputSender.MouseMove(x, y);
            SleepMs(durationMs / steps, ct);
        }
    }

    internal static void SleepMs(int ms, CancellationToken ct)
    {
        if (ms <= 0) return;
        var sw = Stopwatch.StartNew();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            double remain = ms - sw.Elapsed.TotalMilliseconds;
            if (remain <= 0) return;
            if (remain > 15) Thread.Sleep(10);
            else if (remain > 2) Thread.Sleep(1);
            else Thread.SpinWait(120);
        }
    }

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }
}
