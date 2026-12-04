# 端到端复现：点「设置」→ 按 F9 → 看是否成功
$code = @'
using System;
using System.Runtime.InteropServices;
using System.Threading;
public static class M3
{
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
    public static void Click(int x, int y) { SetCursorPos(x, y); Thread.Sleep(150); mouse_event(0x0002,0,0,0,UIntPtr.Zero); Thread.Sleep(70); mouse_event(0x0004,0,0,0,UIntPtr.Zero); }
    public static void Tap(byte vk) { keybd_event(vk,0,0,UIntPtr.Zero); Thread.Sleep(70); keybd_event(vk,0,2,UIntPtr.Zero); }
}
'@
Add-Type -TypeDefinition $code
Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes

$p = Get-Process MacroForge -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { "没有进程"; exit 1 }
$h = $p.MainWindowHandle
if ($h -eq [IntPtr]::Zero) { "主窗口句柄为空"; exit 1 }
$win = [System.Windows.Automation.AutomationElement]::FromHandle($h)
"窗口：$($win.Current.Name)"

$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e,$d,$o){ if($d -gt 10){return}; $c=$walker.GetFirstChild($e); while($c){ $o.Add($c); All $c ($d+1) $o; $c=$walker.GetNextSibling($c) } }
function Snap { $l = New-Object System.Collections.Generic.List[object]; All $win 0 $l; return $l }

# 切到设置页
$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::List)))
$nav = $lists | Where-Object { $_.Current.BoundingRectangle.X -lt ($win.Current.BoundingRectangle.Left + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))
$navItems[4].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 1000

$btn = (Snap) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -eq '设置' } | Sort-Object { $_.Current.BoundingRectangle.Y } | Select-Object -First 1
$r = $btn.Current.BoundingRectangle
$cx = [int]($r.X + $r.Width / 2); $cy = [int]($r.Y + $r.Height / 2)
"点「设置」@($cx,$cy)"
[M3]::Click($cx, $cy)
Start-Sleep -Milliseconds 700

function RowText {
    $a = Snap
    $y0 = $r.Y - 12; $y1 = $r.Y + $r.Height + 12
    return (($a | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Text' -and $_.Current.BoundingRectangle.Y -ge $y0 -and $_.Current.BoundingRectangle.Y -le $y1 } | ForEach-Object { $_.Current.Name }) -join ' | ')
}
"点完后：$(RowText)"

[M3]::Tap(0x7B)   # F9
Start-Sleep -Milliseconds 1000
"按下 F9 后：$(RowText)"
"--- 日志 ---"
Get-Content 'E:\LinShi\DSH\软件\连点器\本体\bin\Debug\net8.0-windows\data\log.txt' -Encoding UTF8 | Select-Object -Last 3
