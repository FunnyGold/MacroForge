# UI 驱动测试：宏脚本播放 + 录制回放
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe  = Join-Path $root 'bin\Debug\net8.0-windows\MacroForge.exe'
$data = Join-Path $root 'bin\Debug\net8.0-windows\data'

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500

$macros = @'
[
  {
    "Id": "testmacro",
    "Name": "测试宏",
    "LoopCount": 1,
    "LoopDelayMs": 100,
    "SpeedPercent": 100,
    "Steps": [
      { "Kind": "Delay", "DelayMs": 200 },
      { "Kind": "Key", "Keys": "A", "HoldMs": 40, "Repeat": 1, "RepeatIntervalMs": 100 },
      { "Kind": "Delay", "DelayMs": 300 },
      { "Kind": "Key", "Keys": "B", "HoldMs": 40, "Repeat": 1, "RepeatIntervalMs": 100 }
    ]
  }
]
'@
Set-Content -Path (Join-Path $data 'macros.json') -Value $macros -Encoding UTF8

Start-Process -FilePath $exe
Start-Sleep -Seconds 4

$p = Get-Process MacroForge | Select-Object -First 1
$auto = [System.Windows.Automation.AutomationElement]::RootElement
$win = $auto.FindFirst([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)))
if (-not $win) { throw '找不到窗口' }

$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
$winRect = $win.Current.BoundingRectangle

function All($e, $depth, $out) {
    if ($depth -gt 8) { return }
    $c = $walker.GetFirstChild($e)
    while ($c) { $out.Add($c); All $c ($depth + 1) $out; $c = $walker.GetNextSibling($c) }
}

$navLists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::List))
)
$nav = $navLists | Where-Object { $_.Current.BoundingRectangle.X -lt ($winRect.Left + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem)))

function Goto($index) {
    $it = $navItems[$index]
    $it.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 800
}

function PageList() {
    $lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::List))
    )
    $lists | Where-Object { $_.Current.BoundingRectangle.X -gt ($winRect.Left + 250) } | Select-Object -First 1
}

function FindButton($name) {
    $all = New-Object System.Collections.Generic.List[object]
    All $win 0 $all
    $all | Where-Object {
        $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and
        $_.Current.Name -like $name
    } | Select-Object -First 1
}

# ---------- 宏脚本播放 ----------
Goto 3
$list = PageList
$items = $list.FindAll([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem))
)
Write-Host "宏列表项：$($items.Count) -> $(($items | ForEach-Object { $_.Current.Name }) -join ', ')"
$items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 600

$run = FindButton '*运行宏*'
if (-not $run) { throw '找不到运行按钮' }
Write-Host "点击：$($run.Current.Name)"
$run.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Seconds 3

$run2 = FindButton '*运行宏*'
if (-not $run2) { $run2 = FindButton '*停止*' }
Write-Host "运行结束后按钮：$($run2.Current.Name)"

# ---------- 录制回放 ----------
Goto 1
$list2 = PageList
$items2 = $list2.FindAll([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem))
)
Write-Host "录制列表项：$($items2.Count)"
$items2[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 600

$play = FindButton '*播放选中*'
Write-Host "点击：$($play.Current.Name)"
$play.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Seconds 4
$play2 = FindButton '*播放选中*'
Write-Host "回放结束后按钮：$($play2.Current.Name)"

Write-Host "--- 日志 ---"
Get-Content (Join-Path $data 'log.txt') -Encoding UTF8 | Select-Object -Last 15
