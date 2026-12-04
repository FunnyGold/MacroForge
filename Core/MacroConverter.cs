using System;
using System.Collections.Generic;
using System.Linq;

namespace MacroForge.Core;

/// <summary>把鼠标/键盘录制转换成可编辑的宏脚本步骤。</summary>
public static class MacroConverter
{
    public static Macro FromRecording(Recording rec, string? name = null)
    {
        var steps = new List<MacroStep>();
        var events = rec.Events;
        double t = 0;
        int lastX = int.MinValue, lastY = int.MinValue;
        double lastMoveT = -9999;
        Mods heldMods = Mods.None;
        var downKeys = new Dictionary<int, (double T, Mods Mods)>();

        static MacroStep Delay(double ms) => new() { Kind = StepKind.Delay, DelayMs = (int)Math.Round(ms) };

        for (int i = 0; i < events.Count && steps.Count < 4000; i++)
        {
            var e = events[i];
            switch (e.Kind)
            {
                case RecEventKind.MouseMove:
                {
                    bool tiny = lastX != int.MinValue
                                && Math.Abs(e.X - lastX) <= 4
                                && Math.Abs(e.Y - lastY) <= 4
                                && e.T - lastMoveT < 30;
                    if (tiny) continue;

                    double gap = e.T - t;
                    if (gap >= 6) steps.Add(Delay(gap));
                    t = e.T;
                    steps.Add(new MacroStep { Kind = StepKind.MouseMove, X = e.X, Y = e.Y });
                    lastX = e.X;
                    lastY = e.Y;
                    lastMoveT = e.T;
                    break;
                }
                case RecEventKind.MouseDown:
                {
                    double gap = e.T - t;
                    if (gap >= 6) steps.Add(Delay(gap));
                    t = e.T;

                    double hold = 40;
                    for (int j = i + 1; j < events.Count; j++)
                    {
                        if (events[j].Kind == RecEventKind.MouseUp && events[j].Button == e.Button)
                        {
                            hold = events[j].T - e.T;
                            t = events[j].T;
                            break;
                        }
                    }

                    steps.Add(new MacroStep
                    {
                        Kind = StepKind.MouseClick,
                        Button = e.Button,
                        Count = 1,
                        HoldMs = (int)Math.Clamp(hold, 10, 5000),
                        IntervalMs = 10
                    });
                    break;
                }
                case RecEventKind.Wheel:
                {
                    double gap = e.T - t;
                    if (gap >= 6) steps.Add(Delay(gap));
                    t = e.T;
                    steps.Add(new MacroStep
                    {
                        Kind = StepKind.Wheel,
                        WheelDelta = e.Delta,
                        Count = 1,
                        IntervalMs = 10
                    });
                    break;
                }
                case RecEventKind.KeyDown:
                {
                    if (KeyNames.IsModifierVk(e.Vk))
                    {
                        heldMods |= KeyNames.ModsOf(e.Vk);
                    }
                    else
                    {
                        double gap = e.T - t;
                        if (gap >= 6) steps.Add(Delay(gap));
                        t = e.T;
                        downKeys[e.Vk] = (e.T, heldMods);
                    }
                    break;
                }
                case RecEventKind.KeyUp:
                {
                    if (KeyNames.IsModifierVk(e.Vk))
                    {
                        heldMods &= ~KeyNames.ModsOf(e.Vk);
                    }
                    else if (downKeys.TryGetValue(e.Vk, out var info))
                    {
                        downKeys.Remove(e.Vk);
                        steps.Add(new MacroStep
                        {
                            Kind = StepKind.Key,
                            Keys = KeyNames.Describe(e.Vk, info.Mods),
                            HoldMs = (int)Math.Clamp(e.T - info.T, 15, 8000)
                        });
                        t = e.T;
                    }
                    break;
                }
            }
        }

        if (rec.DurationMs - t > 50)
        {
            steps.Add(Delay(rec.DurationMs - t));
        }

        var macro = new Macro
        {
            Name = string.IsNullOrWhiteSpace(name) ? rec.Name + " · 宏" : name!,
            Description = $"由录制「{rec.Name}」转换，{rec.Events.Count} 个事件，原始时长 {rec.DurationMs / 1000.0:0.0} 秒。",
            LoopCount = 1,
            SpeedPercent = 100,
            Steps = steps
        };

        return macro;
    }
}
