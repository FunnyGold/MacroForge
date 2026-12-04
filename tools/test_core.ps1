# 核心功能自动化冒烟测试（连点器 / 录制 / 键盘宏 / 回放）
$ErrorActionPreference = 'Stop'
$root = 'E:\LinShi\DSH\软件\连点器\本体'
$exe  = Join-Path $root 'bin\Debug\net8.0-windows\MacroForge.exe'
$data = Join-Path $root 'bin\Debug\net8.0-windows\data'

Get-Process MacroForge -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item -Recurse -Force $data -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $data | Out-Null

$settings = @'
{
  "Clicker": {
    "Button": "Left",
    "DoubleClick": false,
    "IntervalMs": 60,
    "RandomizeInterval": false,
    "UseFixedPosition": true,
    "X": 40,
    "Y": 700,
    "ClickLimit": 5,
    "PressMs": 0
  },
  "SoundFeedback": false,
  "MinimizeToTray": true,
  "AcceptSimulatedInput": true,
  "RecordMoves": true,
  "RecordKeys": true,
  "MoveSampleMs": 8
}
'@
Set-Content -Path (Join-Path $data 'settings.json') -Value $settings -Encoding UTF8

$schemes = @'
[
  {
    "Id": "s1",
    "Name": "默认方案",
    "Macros": [
      {
        "Id": "m1",
        "Name": "测试 F1",
        "Trigger": "F1",
        "Keys": "a d a d",
        "Enabled": true,
        "SuppressTrigger": true,
        "RepeatWhileHeld": false,
        "HoldMs": 30,
        "IntervalMs": 60
      }
    ]
  }
]
'@
Set-Content -Path (Join-Path $data 'quickmacros.json') -Value $schemes -Encoding UTF8

$src = @'
using System;
using System.Runtime.InteropServices;
using System.Threading;

public static class T
{
    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct INPUT { public uint type; public MOUSEINPUT mi; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);

    static INPUT Mouse(int x, int y, uint flags)
    {
        int cx = GetSystemMetrics(0), cy = GetSystemMetrics(1);
        return new INPUT
        {
            type = 0,
            mi = new MOUSEINPUT
            {
                dx = (int)((long)x * 65535 / Math.Max(1, cx - 1)),
                dy = (int)((long)y * 65535 / Math.Max(1, cy - 1)),
                dwFlags = flags | 0x8000 | 0x0001
            }
        };
    }

    public static void MoveTo(int x, int y)
    {
        SendInput(1, new[] { Mouse(x, y, 0x0000) }, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void Click(int x, int y)
    {
        SendInput(1, new[] { Mouse(x, y, 0x0002) }, Marshal.SizeOf(typeof(INPUT)));
        Thread.Sleep(40);
        SendInput(1, new[] { Mouse(x, y, 0x0004) }, Marshal.SizeOf(typeof(INPUT)));
    }

    public static void Tap(byte vk)
    {
        keybd_event(vk, 0, 0, UIntPtr.Zero);
        Thread.Sleep(50);
        keybd_event(vk, 0, 2, UIntPtr.Zero);
    }
}
'@
Add-Type -TypeDefinition $src

Start-Process -FilePath $exe
Start-Sleep -Seconds 4
$p = Get-Process MacroForge -ErrorAction SilentlyContinue
if (-not $p) { throw '程序未能启动' }
Write-Host "启动成功 PID=$($p.Id) 标题=$($p.MainWindowTitle)"

# ---------- 1. 连点器：F6 启动，5 次后自动停止 ----------
[T]::MoveTo(40, 700)
Start-Sleep -Milliseconds 300
[T]::Tap(0x75)   # F6
Start-Sleep -Seconds 2

$log = Get-Content (Join-Path $data 'log.txt') -Encoding UTF8
Write-Host "--- 1) 连点器 ---"
$log | Where-Object { $_ -match '连点器' } | ForEach-Object { Write-Host $_ }

# ---------- 2. 录制：F8 开始 / 注入移动与点击 / F8 结束 ----------
[T]::Tap(0x77)
Start-Sleep -Milliseconds 400
for ($i = 0; $i -lt 40; $i++) {
    [T]::MoveTo(300 + $i * 6, 500 + [int](30 * [math]::Sin($i / 4.0)))
    Start-Sleep -Milliseconds 12
}
[T]::Click(560, 520)
Start-Sleep -Milliseconds 300
[T]::Tap(0x77)
Start-Sleep -Milliseconds 900

$recFile = Join-Path $data 'recordings.json'
if (Test-Path $recFile) {
    $recs = Get-Content $recFile -Raw -Encoding UTF8 | ConvertFrom-Json
    $r = $recs[0]
    Write-Host "--- 2) 录制：条数=$($recs.Count) 事件=$($r.Events.Count) 时长=$([math]::Round($r.DurationMs))ms"
} else { Write-Host '!! 没有生成 recordings.json' }

# ---------- 3. 键盘宏：Notepad 前台，按 F1 ----------
$np = Start-Process notepad -PassThru
Start-Sleep -Seconds 2
[T]::Tap(0x70)   # F1
Start-Sleep -Seconds 1
$log2 = Get-Content (Join-Path $data 'log.txt') -Encoding UTF8
Write-Host "--- 3) 键盘宏 ---"
$log2 | Where-Object { $_ -match '键盘宏' } | ForEach-Object { Write-Host $_ }
Stop-Process -Id $np.Id -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

Write-Host "--- 完整日志 ---"
Get-Content (Join-Path $data 'log.txt') -Encoding UTF8 | Select-Object -Last 40
