# 回放刚才录的轨迹，采样光标位置看是否真的在走
$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe  = Join-Path $root 'bin\Debug\net8.0-windows\MacroForge.exe'
$data = Join-Path $root 'bin\Debug\net8.0-windows\data'

$code = @'
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
public static class P1
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    public static int[] Sample(int ms, int every)
    {
        var xs = new List<int>(); var ys = new List<int>();
        var end = Environment.TickCount + ms;
        while (Environment.TickCount < end)
        {
            POINT p; GetCursorPos(out p);
            xs.Add(p.X); ys.Add(p.Y);
            System.Threading.Thread.Sleep(every);
        }
        var r = new int[xs.Count * 2 + 2];
        r[0] = xs.Count;
        for (int i = 0; i < xs.Count; i++) { r[1 + i * 2] = xs[i]; r[2 + i * 2] = ys[i]; }
        return r;
    }
}
'@
Add-Type -TypeDefinition $code
Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes

$p = Get-Process MacroForge -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { "程序没在运行"; exit 1 }
$win = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$wr = $win.Current.BoundingRectangle
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e,$d,$o){ if($d -gt 10){return}; $c=$walker.GetFirstChild($e); while($c){ $o.Add($c); All $c ($d+1) $o; $c=$walker.GetNextSibling($c) } }
function Snap { $l = New-Object System.Collections.Generic.List[object]; All $win 0 $l; return $l }

# 确保在键鼠录制页
$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::List)))
$nav = $lists | Where-Object { $_.Current.BoundingRectangle.X -lt ($wr.X + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))
$navItems[1].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 900

# 录制列表（右侧的列表）
$recList = $lists | Where-Object { $_.Current.BoundingRectangle.X -gt ($wr.X + 250) } | Select-Object -First 1
$items = $recList.FindAll([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))
"录制条目数：$($items.Count)"
if ($items.Count -eq 0) { exit 1 }
$items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 600

$play = (Snap) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -like '播放选中录制*' } | Select-Object -First 1
"播放按钮：$($play.Current.Name)"

$play.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
$task = [P1]::Sample(2400, 25)

$n = $task[0]
"采样点数：$n"
$xs = @(); $ys = @()
for ($i = 0; $i -lt $n; $i++) { $xs += $task[1 + $i*2]; $ys += $task[2 + $i*2] }
"X 范围：$(($xs | Measure-Object -Minimum).Minimum) .. $(($xs | Measure-Object -Maximum).Maximum)"
"Y 范围：$(($ys | Measure-Object -Minimum).Minimum) .. $(($ys | Measure-Object -Maximum).Maximum)"
"不同的 X 值个数：$((($xs | Sort-Object -Unique)).Count)"
"--- 日志 ---"
Get-Content "$data\log.txt" -Encoding UTF8 | Select-Object -Last 4
