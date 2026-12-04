# 验证：录制是否能录到鼠标移动轨迹
$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe  = Join-Path $root 'bin\Debug\net8.0-windows\MacroForge.exe'
$data = Join-Path $root 'bin\Debug\net8.0-windows\data'

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $data | Out-Null
Set-Content -Path "$data\settings.json" -Encoding UTF8 -Value '{"SoundFeedback":false,"AcceptSimulatedInput":true,"RecordMoves":true,"RecordKeys":true,"MoveSampleMs":8}'
Set-Content -Path "$data\macros.json" -Encoding UTF8 -Value '[]'

$code = @'
using System;
using System.Runtime.InteropServices;
using System.Threading;
public static class R1
{
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    // 相对移动，会产生 LL 钩子事件
    public static void MoveRel(int dx, int dy) { mouse_event(0x0001, dx, dy, 0, UIntPtr.Zero); }
    public static void MoveTo(int x, int y) { SetCursorPos(x, y); }
}
'@
Add-Type -TypeDefinition $code
Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes

Start-Process $exe
Start-Sleep -Seconds 6
$p = Get-Process MacroForge | Select-Object -First 1
$win = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e,$d,$o){ if($d -gt 10){return}; $c=$walker.GetFirstChild($e); while($c){ $o.Add($c); All $c ($d+1) $o; $c=$walker.GetNextSibling($c) } }
function Snap { $l = New-Object System.Collections.Generic.List[object]; All $win 0 $l; return $l }
"PID=$($p.Id)"

# 键鼠录制页
$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::List)))
$nav = $lists | Where-Object { $_.Current.BoundingRectangle.X -lt ($win.Current.BoundingRectangle.Left + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))
$navItems[1].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 900

$checks = (Snap) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.CheckBox' }
"复选框："
$checks | ForEach-Object { "   '$($_.Current.Name)' 状态=$($_.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)" }

$start = (Snap) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -like '开始录制*' } | Select-Object -First 1
if (-not $start) { "找不到开始录制按钮"; exit 1 }
$start.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 800

# 生成一段"轨迹"：60 次相对移动
[R1]::MoveTo(600, 400)
Start-Sleep -Milliseconds 200
for ($i = 0; $i -lt 60; $i++) { [R1]::MoveRel(5, 3); Start-Sleep -Milliseconds 12 }
Start-Sleep -Milliseconds 300

$stop = (Snap) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -like '停止录制*' } | Select-Object -First 1
"停止按钮：$($stop.Current.Name)"
$stop.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 1200

$rec = Join-Path $data 'recordings.json'
if (Test-Path $rec) {
    $recs = Get-Content $rec -Raw -Encoding UTF8 | ConvertFrom-Json
    $r = $recs[0]
    "录制事件总数：$($r.Events.Count)  时长=$([math]::Round($r.DurationMs))ms"
    $r.Events | Group-Object Kind | ForEach-Object { "   $($_.Name): $($_.Count)" }
} else { "没有生成 recordings.json" }

"--- 日志 ---"
Get-Content "$data\log.txt" -Encoding UTF8 | Select-Object -Last 6
