# A: 注入的 F6 不应触发连点器；PostMessage 冒充真实 WM_HOTKEY 应当能触发
# D: 第二个实例应当拒绝启动
$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe = Join-Path $root 'bin\Debug\net8.0-windows\MacroForge.exe'
$data = Join-Path $root 'bin\Debug\net8.0-windows\data'
$log = Join-Path $data 'log.txt'

$code = @'
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text;

public static class A1
{
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
    [DllImport("user32.dll")] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);

    public static void Tap(byte vk)
    {
        keybd_event(vk, 0, 0, UIntPtr.Zero);
        Thread.Sleep(60);
        keybd_event(vk, 0, 2, UIntPtr.Zero);
    }

    public static string FindSink()
    {
        IntPtr h = FindWindowEx(new IntPtr(-3), IntPtr.Zero, null, "MacroForge.HotkeySink");
        return h == IntPtr.Zero ? "" : h.ToInt64().ToString();
    }

    public static bool PostHotkey(long hwnd, int id)
    {
        return PostMessage(new IntPtr(hwnd), 0x0312, new IntPtr(id), IntPtr.Zero);
    }
}
'@
Add-Type -TypeDefinition $code

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $data | Out-Null
Set-Content -Path (Join-Path $data 'settings.json') -Value '{"SoundFeedback":false,"AcceptSimulatedInput":false}' -Encoding UTF8

Start-Process -FilePath $exe
Start-Sleep -Seconds 4
$p = Get-Process MacroForge | Select-Object -First 1
Write-Host "启动 PID=$($p.Id)"

function LogLines { Get-Content $log -Encoding UTF8 }

# --- A1: 注入 F6，应当被忽略 ---
$before = (LogLines).Count
[A1]::Tap(0x75)
Start-Sleep -Milliseconds 900
$new = @(LogLines | Select-Object -Skip $before)
Write-Host "A1 注入 F6 新增日志 $($new.Count) 条：$($new -join ' | ')"

# --- A2: 找到热键隐藏窗口，PostMessage WM_HOTKEY(=真实按键路径)，应当触发 ---
$sink = [A1]::FindSink()
Write-Host "A2 热键窗口：$(if($sink){$sink}else{'未找到'})"
if ($sink) {
    $before2 = (LogLines).Count
    [A1]::PostHotkey([int64]$sink, 0x4D00) | Out-Null
    Start-Sleep -Milliseconds 900
    $new2 = @(LogLines | Select-Object -Skip $before2)
    Write-Host "A2 投递 WM_HOTKEY 新增日志 $($new2.Count) 条：$($new2 -join ' | ')"
    # 停掉
    [A1]::PostHotkey([int64]$sink, 0x4D00) | Out-Null
    Start-Sleep -Milliseconds 500
}

# --- D: 第二个实例 ---
$p2 = Start-Process -FilePath $exe -PassThru
Start-Sleep -Seconds 3
$alive = -not $p2.HasExited
Write-Host "D 第二个实例是否还活着：$alive（期望 False）"
if (-not $alive) { Write-Host "D 第二个实例退出码：$($p2.ExitCode)" }
$count = @(Get-Process MacroForge -ErrorAction SilentlyContinue).Count
Write-Host "D 当前 MacroForge 进程数：$count（期望 1）"

# 关掉弹出来的「已经在运行」提示框
$wsh = New-Object -ComObject WScript.Shell
Start-Sleep -Milliseconds 300
[void]$wsh.AppActivate('MacroForge')
Start-Sleep -Milliseconds 300
$wsh.SendKeys('{ENTER}')

Start-Sleep -Milliseconds 800
Write-Host "--- 日志尾部 ---"
LogLines | Select-Object -Last 6
