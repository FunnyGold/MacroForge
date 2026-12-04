# A（关键）：宏回放里发送 F6，不应误触发「连点器开关」热键
# D：第二个实例应当被拒绝
$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe  = Join-Path $root 'bin\Debug\net8.0-windows\MacroForge.exe'
$data = Join-Path $root 'bin\Debug\net8.0-windows\data'
$log  = Join-Path $data 'log.txt'

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $data | Out-Null

Set-Content -Path (Join-Path $data 'settings.json') -Value '{"SoundFeedback":false,"AcceptSimulatedInput":false}' -Encoding UTF8

$macroJson = @'
[
  {
    "Id": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
    "Name": "注入F6测试宏",
    "Description": "",
    "Steps": [
      { "Kind": "Key", "Keys": "F6", "HoldMs": 30, "Repeat": 1 },
      { "Kind": "Delay", "DelayMs": 800 }
    ],
    "LoopCount": 1,
    "LoopDelayMs": 0,
    "SpeedPercent": 100
  }
]
'@
[System.IO.File]::WriteAllText((Join-Path $data 'macros.json'), $macroJson, (New-Object System.Text.UTF8Encoding($false)))

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$code = @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class A2
{
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    public static IntPtr FindDialog(int pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, p) =>
        {
            uint wp; GetWindowThreadProcessId(h, out wp);
            if (wp != (uint)pid) return true;
            var c = new StringBuilder(64); GetClassName(h, c, 64);
            if (c.ToString() == "#32770") { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
'@
Add-Type -TypeDefinition $code

Start-Process -FilePath $exe
Start-Sleep -Seconds 4
$p = Get-Process MacroForge | Select-Object -First 1
Write-Host "启动 PID=$($p.Id)"

$auto = [System.Windows.Automation.AutomationElement]::RootElement
$win = $auto.FindFirst([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)))
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e,$d,$o){ if($d -gt 10){return}; $c=$walker.GetFirstChild($e); while($c){ $o.Add($c); All $c ($d+1) $o; $c=$walker.GetNextSibling($c) } }
function Snap($r){ $l=New-Object System.Collections.Generic.List[object]; All $r 0 $l; return $l }

# 宏脚本页
$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::List)))
$nav = $lists | Where-Object { $_.Current.BoundingRectangle.X -lt ($win.Current.BoundingRectangle.Left + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem)))
$navItems[3].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 800

$macroList = $lists | Where-Object { $_.Current.BoundingRectangle.X -gt ($win.Current.BoundingRectangle.Left + 250) } | Select-Object -First 1
$items = $macroList.FindAll([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem)))
Write-Host "宏数量：$($items.Count)（应为 1）"
$items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 700

$runBtn = (Snap $win) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -like '*运行*' } | Select-Object -First 1
if (-not $runBtn) { Write-Host '找不到运行按钮'; exit 1 }
Write-Host "点「$($runBtn.Current.Name)」"
$before = (Get-Content $log -Encoding UTF8).Count
$runBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Seconds 3
$new = @(Get-Content $log -Encoding UTF8 | Select-Object -Skip $before)
Write-Host "--- 回放期间日志 ---"
$new | ForEach-Object { "  $_" }
$started = @($new | Where-Object { $_ -like '*连点器启动*' }).Count
Write-Host "A 结果：连点器被误启动 $started 次（期望 0）"

# --- D: 第二实例 ---
$p2 = Start-Process -FilePath $exe -PassThru
Start-Sleep -Seconds 3
$dlg = [A2]::FindDialog($p2.Id)
Write-Host "D 第二实例对话框：$(if($dlg -ne [IntPtr]::Zero){'出现（符合预期）'}else{'没出现'})"
if ($dlg -ne [IntPtr]::Zero) { [A2]::PostMessage($dlg, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null }
Start-Sleep -Seconds 2
$p2.Refresh()
Write-Host "D 第二实例已退出：$($p2.HasExited)（期望 True，退出码 $($p2.ExitCode)）"
Write-Host "D 进程数：$(@(Get-Process MacroForge -ErrorAction SilentlyContinue).Count)（期望 1）"
