# 验证「无」热键：关闭 → 生效检查 → 重新设置
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe  = Join-Path $root 'bin\Debug\net8.0-windows\MacroForge.exe'
$data = Join-Path $root 'bin\Debug\net8.0-windows\data'

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $data | Out-Null
Set-Content -Path (Join-Path $data 'settings.json') -Value '{"SoundFeedback":false,"AcceptSimulatedInput":true}' -Encoding UTF8

$src = @'
using System;
using System.Runtime.InteropServices;
using System.Threading;
public static class K3
{
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
    public static void Tap(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); Thread.Sleep(60); keybd_event(vk, 0, 2, UIntPtr.Zero); }
}
'@
Add-Type -TypeDefinition $src

Start-Process -FilePath $exe
Start-Sleep -Seconds 4
$p = Get-Process MacroForge | Select-Object -First 1
$auto = [System.Windows.Automation.AutomationElement]::RootElement
$win = $auto.FindFirst([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)))
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker

function All($e, $d, $o) { if ($d -gt 9) { return }; $c = $walker.GetFirstChild($e); while ($c) { $o.Add($c); All $c ($d+1) $o; $c = $walker.GetNextSibling($c) } }
function Buttons($name) {
    $all = New-Object System.Collections.Generic.List[object]
    All $win 0 $all
    return @($all | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -eq $name } |
        Sort-Object { $_.Current.BoundingRectangle.Y })
}
function StatusText() {
    $all = New-Object System.Collections.Generic.List[object]
    All $win 0 $all
    $r = $win.Current.BoundingRectangle
    return (@($all | Where-Object {
        $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Text' -and
        $_.Current.BoundingRectangle.Y -gt ($r.Bottom - 35) -and
        $_.Current.BoundingRectangle.X -gt ($r.Left + 250) -and
        $_.Current.BoundingRectangle.X -lt ($r.Left + 320)
    }) | Select-Object -First 1).Current.Name
}

# 设置页
$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::List)))
$nav = $lists | Where-Object { $_.Current.BoundingRectangle.X -lt ($win.Current.BoundingRectangle.Left + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem)))
$navItems[4].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 900

# ---- 1. 点第一个「无」 ----
$none = Buttons '无'
Write-Host "「无」按钮：$($none.Count) 个"
$none[0].GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 700

$s = Get-Content (Join-Path $data 'settings.json') -Raw -Encoding UTF8 | ConvertFrom-Json
Write-Host "1) 关闭后 HotkeyClicker = '$($s.HotkeyClicker)'"
Write-Host "   状态栏 = $(StatusText)"

# ---- 2. F6 应该无效 ----
$before = (Get-Content (Join-Path $data 'log.txt') -Encoding UTF8).Count
[K3]::Tap(0x75)
Start-Sleep -Milliseconds 900
$new = @(Get-Content (Join-Path $data 'log.txt') -Encoding UTF8 | Select-Object -Skip $before)
Write-Host "2) 按 F6 新增日志 $($new.Count) 条 $($new -join '; ')"

# ---- 3. 点「设置」重新绑定 F5 ----
$set = Buttons '设置'
$row = $set | Select-Object -First 1
Write-Host "3) 点「设置」按钮 @ $([int]$row.Current.BoundingRectangle.X),$([int]$row.Current.BoundingRectangle.Y)"
$row.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 500
[K3]::Tap(0x74)   # F5
Start-Sleep -Milliseconds 800

$s2 = Get-Content (Join-Path $data 'settings.json') -Raw -Encoding UTF8 | ConvertFrom-Json
Write-Host "   重新设置后 HotkeyClicker = '$($s2.HotkeyClicker)'"
Write-Host "   状态栏 = $(StatusText)"

Write-Host '--- 日志尾部 ---'
Get-Content (Join-Path $data 'log.txt') -Encoding UTF8 | Select-Object -Last 6
