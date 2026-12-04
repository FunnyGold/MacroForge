# 复现「设了没生效」：把录制热键设成已被连点器占用的 F6
$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe  = Join-Path $root 'bin\Debug\net8.0-windows\MacroForge.exe'
$data = Join-Path $root 'bin\Debug\net8.0-windows\data'

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Set-Content -Path "$data\settings.json" -Encoding UTF8 -Value '{"SoundFeedback":false,"AcceptSimulatedInput":true,"HotkeyClicker":"F6","HotkeyRecord":"","HotkeyPlayback":"","HotkeyStopAll":"Ctrl+F12"}'
Start-Process $exe
Start-Sleep -Seconds 6

$code = @'
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
public static class C1
{
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
    public static void Click(int x, int y) { SetCursorPos(x, y); Thread.Sleep(150); mouse_event(0x0002,0,0,0,UIntPtr.Zero); Thread.Sleep(70); mouse_event(0x0004,0,0,0,UIntPtr.Zero); }
    public static void Tap(byte vk) { keybd_event(vk,0,0,UIntPtr.Zero); Thread.Sleep(70); keybd_event(vk,0,2,UIntPtr.Zero); }
    public static IntPtr FindDialog(int pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, p) => {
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
Add-Type -AssemblyName UIAutomationClient; Add-Type -AssemblyName UIAutomationTypes

$p = Get-Process MacroForge | Select-Object -First 1
$win = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e,$d,$o){ if($d -gt 10){return}; $c=$walker.GetFirstChild($e); while($c){ $o.Add($c); All $c ($d+1) $o; $c=$walker.GetNextSibling($c) } }
function Snap { $l = New-Object System.Collections.Generic.List[object]; All $win 0 $l; return $l }

$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::List)))
$nav = $lists | Where-Object { $_.Current.BoundingRectangle.X -lt ($win.Current.BoundingRectangle.Left + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))
$navItems[4].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 900

# 第二行（录制）的「设置」
$btn = (Snap) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -eq '设置' } | Sort-Object { $_.Current.BoundingRectangle.Y } | Select-Object -First 1
$r = $btn.Current.BoundingRectangle
"点连点器行的「设置」@({0:N0},{1:N0})" -f ($r.X + $r.Width/2), ($r.Y + $r.Height/2)
[C1]::Click([int]($r.X + $r.Width/2), [int]($r.Y + $r.Height/2))
Start-Sleep -Milliseconds 600

[C1]::Tap(0x77)   # F6，已被连点器占用
Start-Sleep -Milliseconds 1200

$dlg = [C1]::FindDialog($p.Id)
"错误提示框出现：$($dlg -ne [IntPtr]::Zero)"
if ($dlg -ne [IntPtr]::Zero) {
    $d = [System.Windows.Automation.AutomationElement]::FromHandle($dlg)
    "提示内容：$($d.Current.Name)"
    $texts = $d.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text)))
    foreach ($t in $texts) { "   · $($t.Current.Name)" }
    [C1]::PostMessage($dlg, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
}
Start-Sleep -Milliseconds 900

$a = Snap
$y0 = $r.Y - 12; $y1 = $r.Y + $r.Height + 12
$row = ($a | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Text' -and $_.Current.BoundingRectangle.Y -ge $y0 -and $_.Current.BoundingRectangle.Y -le $y1 } | ForEach-Object { $_.Current.Name }) -join ' | '
"录制行现在显示：$row"
$s = Get-Content "$data\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json
"落盘：Record='$($s.HotkeyRecord)' Clicker='$($s.HotkeyClicker)'"
