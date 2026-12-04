# 端到端：跑 1.1.0 → 点「检查更新」→ 自动下载替换重启 → 变成 1.1.1
$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe  = Join-Path $root '_updtest\install\MacroForge.exe'

Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$code = @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class U1
{
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);

    public static IntPtr FindDialog(int pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, p) => {
            uint wp; GetWindowThreadProcessId(h, out wp);
            if (wp != (uint)pid || !IsWindowVisible(h)) return true;
            var c = new StringBuilder(64); GetClassName(h, c, 64);
            if (c.ToString() == "#32770") { found = h; return false; }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static string Title(IntPtr h) { var s = new StringBuilder(256); GetWindowText(h, s, 256); return s.ToString(); }
}
'@
Add-Type -TypeDefinition $code

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 700

"测试用安装目录 exe 版本：$((Get-Item $exe).VersionInfo.FileVersion)"
Start-Process $exe
Start-Sleep -Seconds 6
$p = Get-Process MacroForge | Select-Object -First 1
"启动 PID=$($p.Id)"

$win = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$wr = $win.Current.BoundingRectangle
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e,$d,$o){ if($d -gt 10){return}; $c=$walker.GetFirstChild($e); while($c){ $o.Add($c); All $c ($d+1) $o; $c=$walker.GetNextSibling($c) } }
function Snap { $l = New-Object System.Collections.Generic.List[object]; All $win 0 $l; return $l }

$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::List)))
$nav = $lists | Where-Object { $_.Current.BoundingRectangle.X -lt ($wr.X + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))
$navItems[4].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
Start-Sleep -Milliseconds 1000

$version = (Snap) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Text' -and $_.Current.Name -like '当前版本*' } | Select-Object -First 1
"页面显示：$($version.Current.Name)"

$btn = (Snap) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -eq '检查更新' } | Select-Object -First 1
if (-not $btn) { "找不到「检查更新」按钮"; exit 1 }
"点击「检查更新」"
$btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()

# 等确认框
$dlg = [IntPtr]::Zero
for ($i = 0; $i -lt 40 -and $dlg -eq [IntPtr]::Zero; $i++) {
    Start-Sleep -Milliseconds 500
    $dlg = [U1]::FindDialog($p.Id)
}
if ($dlg -eq [IntPtr]::Zero) { "没等到确认框（可能网络失败）"; (Snap) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Text' -and $_.Current.Name -like '*新版本*' } | ForEach-Object { "   $($_.Current.Name)" }; exit 1 }
"确认框：$([U1]::Title($dlg))"
Start-Sleep -Milliseconds 400
[U1]::PostMessage($dlg, 0x0111, [IntPtr]6, [IntPtr]::Zero) | Out-Null   # WM_COMMAND IDYES

# 等替换重启
for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Milliseconds 500
    $now = Get-Process MacroForge -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($now -and $now.Id -ne $p.Id) { "新进程已启动 PID=$($now.Id)"; break }
}
Start-Sleep -Seconds 3
$final = Get-Process MacroForge -ErrorAction SilentlyContinue | Select-Object -First 1
if ($final) { "当前进程 PID=$($final.Id) 路径=$($final.Path)" }
"安装目录 exe 版本：$((Get-Item $exe).VersionInfo.FileVersion)（期望 1.1.1.0）"
"残留 .old：$(Test-Path ($exe + '.old'))"
"--- 日志 ---"
Get-Content (Join-Path $root '_updtest\install\data\log.txt') -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -Last 6
