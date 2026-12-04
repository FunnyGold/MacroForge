# 托盘关闭行为验证：WM_CLOSE 后隐藏而非退出，热键仍有效
$root = 'E:\LinShi\DSH\软件\连点器\本体\发布'
$exe  = Join-Path $root 'MacroForge.exe'
$data = Join-Path $root 'data'

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue

Set-Content -Path (Join-Path $data 'settings.json') -Value '{"SoundFeedback":false,"MinimizeToTray":true,"Clicker":{"IntervalMs":80,"ClickLimit":3,"UseFixedPosition":true,"X":40,"Y":700}}' -Encoding UTF8 -ErrorAction SilentlyContinue

$src = @'
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
public static class Q
{
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
    public static void Tap(byte vk) { keybd_event(vk, 0, 0, UIntPtr.Zero); Thread.Sleep(45); keybd_event(vk, 0, 2, UIntPtr.Zero); }
}
'@
Add-Type -TypeDefinition $src

Start-Process -FilePath $exe
Start-Sleep -Seconds 4
$p = Get-Process MacroForge | Select-Object -First 1
$h = $p.MainWindowHandle
Write-Host "启动: PID=$($p.Id) hwnd=$h visible=$([Q]::IsWindowVisible($h))"

[Q]::PostMessage($h, 0x0010, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null   # WM_CLOSE
Start-Sleep -Milliseconds 1200

$p2 = Get-Process -Id $p.Id -ErrorAction SilentlyContinue
if (-not $p2) { Write-Host '!! 进程已退出（应为隐藏到托盘）'; exit 1 }
Write-Host "关闭后: 进程仍在=$([bool]$p2) 窗口可见=$([Q]::IsWindowVisible($h))"

# 隐藏状态下热键是否仍然有效
[Q]::Tap(0x75)   # F6
Start-Sleep -Seconds 1.5
Write-Host '--- 日志 ---'
Get-Content (Join-Path $data 'log.txt') -Encoding UTF8 | Select-Object -Last 8
