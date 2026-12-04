# C: 长按触发键只应触发一次键盘宏
# E: 录制结尾落在本程序窗口里的鼠标事件应被剔除
$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe  = Join-Path $root 'bin\Debug\net8.0-windows\MacroForge.exe'
$data = Join-Path $root 'bin\Debug\net8.0-windows\data'
$log  = Join-Path $data 'log.txt'

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $data | Out-Null
Set-Content -Path (Join-Path $data 'settings.json') -Encoding UTF8 -Value '{"SoundFeedback":false,"AcceptSimulatedInput":true,"QuickMacroEnabled":true,"QuickMacroIgnoreSelf":false,"ActiveSchemeId":"s1"}'
Set-Content -Path (Join-Path $data 'macros.json') -Encoding UTF8 -Value '[]'

$scheme = @'
[
  {
    "Id": "s1",
    "Name": "测试方案",
    "Macros": [
      {
        "Id": "q1",
        "Name": "F1测试",
        "Trigger": "F1",
        "Keys": "a b",
        "SuppressTrigger": false,
        "Enabled": true,
        "RepeatWhileHeld": false,
        "HoldMs": 20,
        "IntervalMs": 60
      }
    ]
  }
]
'@
[System.IO.File]::WriteAllText((Join-Path $data 'quickmacros.json'), $scheme, (New-Object System.Text.UTF8Encoding($false)))

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$code = @'
using System;
using System.Runtime.InteropServices;
using System.Threading;
public static class A3
{
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    public static void KeyDown(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); }
    public static void KeyUp(byte vk) { keybd_event(vk, 0, 2, UIntPtr.Zero); }
    public static void Click(int x, int y)
    {
        SetCursorPos(x, y); Thread.Sleep(90);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(60);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    }
}
'@
Add-Type -TypeDefinition $code

Start-Process -FilePath $exe
Start-Sleep -Seconds 4
$p = Get-Process MacroForge | Select-Object -First 1
$auto = [System.Windows.Automation.AutomationElement]::RootElement
$win = $auto.FindFirst([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)))
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e,$d,$o){ if($d -gt 10){return}; $c=$walker.GetFirstChild($e); while($c){ $o.Add($c); All $c ($d+1) $o; $c=$walker.GetNextSibling($c) } }
function Snap($r){ $l=New-Object System.Collections.Generic.List[object]; All $r 0 $l; return $l }
Write-Host "启动 PID=$($p.Id)"

# ---------- C ----------
$before = (Get-Content $log -Encoding UTF8).Count
[A3]::KeyDown(0x70)
for ($i = 0; $i -lt 5; $i++) { Start-Sleep -Milliseconds 220; [A3]::KeyDown(0x70) }   # 模拟长按自动重复
[A3]::KeyUp(0x70)
Start-Sleep -Milliseconds 600
$new = @(Get-Content $log -Encoding UTF8 | Select-Object -Skip $before)
$trig = @($new | Where-Object { $_ -like '*键盘宏触发*' }).Count
Write-Host "C 长按 F1 一次（含 5 次自动重复）触发 $trig 次（期望 1）"
$new | ForEach-Object { "   $_" }

# ---------- E ----------
$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::List)))
$nav = $lists | Where-Object { $_.Current.BoundingRectangle.X -lt ($win.Current.BoundingRectangle.Left + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem)))
$navItems[1].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 800

$start = (Snap $win) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -like '开始录制*' } | Select-Object -First 1
if (-not $start) { Write-Host '找不到开始录制按钮'; exit 1 }
$start.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 900

# 在本程序窗口中间点两下（会被录制），再点一个空白处
$wr = $win.Current.BoundingRectangle
$cx = 120
$cy = 120
[A3]::Click($cx, $cy)
Start-Sleep -Milliseconds 250
[A3]::Click($cx + 30, $cy + 10)
Start-Sleep -Milliseconds 400

$stop = (Snap $win) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -like '停止录制*' } | Select-Object -First 1
if (-not $stop) { Write-Host '找不到停止录制按钮'; exit 1 }
$stop.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 1200

$recFile = Join-Path $data 'recordings.json'
if (Test-Path $recFile) {
    $recs = Get-Content $recFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $rec = $recs[0]
    Write-Host "E 录制事件数：$($rec.Events.Count)"
    $inWin = @($rec.Events | Where-Object {
        $_.Kind -in @('MouseDown','MouseUp','MouseMove','Wheel') -and
        $_.X -ge $wr.X -and $_.X -le ($wr.X + $wr.Width) -and
        $_.Y -ge $wr.Y -and $_.Y -le ($wr.Y + $wr.Height) })
    Write-Host "E 落在窗口内的鼠标事件：$($inWin.Count)（期望 0）"
    $rec.Events | Select-Object -Last 4 | ForEach-Object { "   last: $($_.Kind) ($($_.X),$($_.Y)) t=$([math]::Round($_.T))" }
} else { Write-Host "E recordings.json 不存在" }

Write-Host "--- 日志尾部 ---"
Get-Content $log -Encoding UTF8 | Select-Object -Last 5
