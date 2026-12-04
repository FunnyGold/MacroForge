using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace MacroForge.Core;

/// <summary>鼠标 / 键盘录制器。事件来自全局钩子线程，需保证线程安全。</summary>
public sealed class Recorder
{
    private const int MaxEvents = 300_000;

    private readonly object _gate = new();
    private readonly List<RecEvent> _events = new();
    private readonly Stopwatch _clock = new();
    private bool _recordMoves;
    private bool _recordKeys;
    private int _sampleMs = 8;
    private int _lastX = int.MinValue;
    private int _lastY = int.MinValue;
    private double _lastMoveT = -9999;
    private DateTime _startedAt;

    public bool IsRecording { get; private set; }

    public int EventCount
    {
        get
        {
            lock (_gate) return _events.Count;
        }
    }

    public double ElapsedMs
    {
        get
        {
            lock (_gate) return IsRecording ? _clock.Elapsed.TotalMilliseconds : 0;
        }
    }

    public void Start(bool recordMoves, bool recordKeys, int sampleMs)
    {
        lock (_gate)
        {
            _events.Clear();
            _recordMoves = recordMoves;
            _recordKeys = recordKeys;
            _sampleMs = Math.Clamp(sampleMs, 0, 100);
            _lastX = int.MinValue;
            _lastY = int.MinValue;
            _lastMoveT = -9999;
            _startedAt = DateTime.Now;
            _clock.Restart();
            IsRecording = true;
        }
    }

    public Recording? Stop(string? name = null)
    {
        Recording rec;
        lock (_gate)
        {
            if (!IsRecording) return null;
            IsRecording = false;
            _clock.Stop();
            double duration = _events.Count > 0 ? _events[^1].T : _clock.Elapsed.TotalMilliseconds;

            rec = new Recording
            {
                Name = string.IsNullOrWhiteSpace(name) ? $"录制 {_startedAt:MM-dd HH:mm:ss}" : name!,
                Created = _startedAt,
                DurationMs = duration,
                HasKeyboard = _events.Exists(e => e.Kind is RecEventKind.KeyDown or RecEventKind.KeyUp),
                Events = new List<RecEvent>(_events)
            };
        }
        Log.Write($"结束录制：{rec.Events.Count} 个事件，时长 {rec.DurationMs:0} ms");
        return rec;
    }

    public void Cancel()
    {
        lock (_gate)
        {
            IsRecording = false;
            _clock.Stop();
            _events.Clear();
        }
    }

    public void FeedKey(RawKeyEvent e)
    {
        lock (_gate)
        {
            if (!IsRecording || !_recordKeys) return;
            if (_events.Count >= MaxEvents) return;
            _events.Add(new RecEvent
            {
                T = _clock.Elapsed.TotalMilliseconds,
                Kind = e.Down ? RecEventKind.KeyDown : RecEventKind.KeyUp,
                Vk = e.Vk
            });
        }
    }

    public void FeedMouse(RawMouseEvent e)
    {
        lock (_gate)
        {
            if (!IsRecording) return;
            if (_events.Count >= MaxEvents) return;

            double t = _clock.Elapsed.TotalMilliseconds;
            switch (e.Kind)
            {
                case RawMouseKind.Move:
                {
                    if (!_recordMoves) return;
                    if (e.X == _lastX && e.Y == _lastY) return;
                    if (t - _lastMoveT < _sampleMs) return;
                    _lastX = e.X;
                    _lastY = e.Y;
                    _lastMoveT = t;
                    _events.Add(new RecEvent { T = t, Kind = RecEventKind.MouseMove, X = e.X, Y = e.Y });
                    break;
                }
                case RawMouseKind.Down:
                    _events.Add(new RecEvent { T = t, Kind = RecEventKind.MouseDown, X = e.X, Y = e.Y, Button = e.Button });
                    break;
                case RawMouseKind.Up:
                    _events.Add(new RecEvent { T = t, Kind = RecEventKind.MouseUp, X = e.X, Y = e.Y, Button = e.Button });
                    break;
                case RawMouseKind.Wheel:
                case RawMouseKind.HWheel:
                    _events.Add(new RecEvent { T = t, Kind = RecEventKind.Wheel, X = e.X, Y = e.Y, Delta = e.Delta });
                    break;
            }
        }
    }
}
