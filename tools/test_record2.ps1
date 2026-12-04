# 两段录制：A 轨迹在窗口外（用鼠标点停止）；B 轨迹在窗口上（用 F8 停止）
$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe  = Join-Path $root 'bin\Debug\net8.0-windows\MacroForge.exe'
$data = Join-Path $root 'bin\Debug\net8.0-windows\data'

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $data | Out-Null
Set-Content -Path "$data\settings.json" -Encoding UTF8 -Value '{"SoundFeedback":false,"AcceptSimulatedInput":true,"RecordMoves":true,"RecordKeys":true,"MoveSampleMs":8,"HotkeyRecord":"F8"}'
Set-Content -Path "$data\macros.json" -Encoding UTF8 -Value '[]'

$code = @'
using System;
using System.Runtime.InteropServices;
using System.Threading;
public static class R2
{
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
    public static void MoveTo(int x, int y) { SetCursorPos(x, y); Thread.Sleep(40); }
    public static void MoveRel(int dx, int dy) { mouse_event(0x0001, dx, dy, 0, UIntPtr.Zero); }
    public static void Click(int x, int y)
    {
        SetCursorPos(x, y); Thread.Sleep(120);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); Thread.Sleep(60);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    }
    public static void Tap(byte vk) { keybd_event(vk,0,0,UIntPtr.Zero); Thread.Sleep(60); keybd_event(vk,0,2,UIntPtr.Zero); }
}
'@
Add-Type -TypeDefinition $code
Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes

Start-Process $exe
Start-Sleep -Seconds 6
$p = Get-Process MacroForge | Select-Object -First 1
$win = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$wr = $win.Current.BoundingRectangle
"窗口：{0:N0},{1:N0} {2:N0}x{3:N0}" -f $wr.X, $wr.Y, $wr.Width, $wr.Height
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e,$d,$o){ if($d -gt 10){return}; $c=$walker.GetFirstChild($e); while($c){ $o.Add($c); All $c ($d+1) $o; $c=$walker.GetNextSibling($c) } }
function Snap { $l = New-Object System.Collections.Generic.List[object]; All $win 0 $l; return $l }

$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::List)))
$nav = $lists | Where-Object { $_.Current.BoundingRectangle.X -lt ($wr.X + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))
$navItems[1].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 900

function Btn($prefix) { (Snap) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -like "$prefix*" } | Select-Object -First 1 }

# ---------- A：窗口外轨迹 + 鼠标点停止 ----------
"=== A ==="
((Btn '开始录制')).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 700
[R2]::MoveTo(80, 1010)
for ($i = 0; $i -lt 50; $i++) { [R2]::MoveRel(5, 0); Start-Sleep -Milliseconds 12 }
Start-Sleep -Milliseconds 200
$stopBtn = Btn '停止录制'
$br = $stopBtn.Current.BoundingRectangle
[R2]::Click([int]($br.X + $br.Width/2), [int]($br.Y + $br.Height/2))
Start-Sleep -Milliseconds 1200

# ---------- B：窗口上轨迹 + F8 ----------
"=== B ==="
((Btn '开始录制')).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 700
[R2]::MoveTo([int]($wr.X + 200), [int]($wr.Y + 260))
for ($i = 0; $i -lt 50; $i++) { [R2]::MoveRel(6, 2); Start-Sleep -Milliseconds 12 }
[R2]::Tap(0x77)
Start-Sleep -Milliseconds 1200

# ---------- 结果 ----------
$recFile = Join-Path $data 'recordings.json'
if (Test-Path $recFile) {
    $recs = Get-Content $recFile -Raw -Encoding UTF8 | ConvertFrom-Json
    "录制条数：$($recs.Count)"
    $i = 0
    foreach ($r in $recs) {
        "  [$i] $($r.Name)  事件=$($r.Events.Count) 时长=$([math]::Round($r.DurationMs))ms"
        $r.Events | Group-Object Kind | ForEach-Object { "       $($_.Name): $($_.Count)" }
        # 是否还有落在窗口里的点击
        $clicks = @($r.Events | Where-Object { $_.Kind -in @('MouseDown','MouseUp') -and $_.X -ge $wr.X -and $_.X -le ($wr.X+$wr.Width) -and $_.Y -ge $wr.Y -and $_.Y -le ($wr.Y+$wr.Height) })
        "       窗口内点击残留：$($clicks.Count)"
        $i++
    }
} else { "没有 recordings.json" }
"--- 日志 ---"
Get-Content "$data\log.txt" -Encoding UTF8 | Select-Object -Last 8
