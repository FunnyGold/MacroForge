# 截取主窗口，保存到 docs 目录（按导航项切页后各截一张）
param(
    [string]$OutDir = 'E:\LinShi\DSH\软件\连点器\本体\docs'
)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$code = @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class Shot2
{
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

    public static string Bring(string name)
    {
        var ps = System.Diagnostics.Process.GetProcessesByName(name);
        if (ps.Length == 0) return "0";
        IntPtr h = ps[0].MainWindowHandle;
        ShowWindow(h, 9); SetForegroundWindow(h);
        return h.ToInt64().ToString();
    }

    public static string Save(long hwnd, string path)
    {
        RECT r; GetWindowRect(new IntPtr(hwnd), out r);
        int w = r.R - r.L;
        int h = r.B - r.T;
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                IntPtr dc = g.GetHdc();
                PrintWindow(new IntPtr(hwnd), dc, 2);
                g.ReleaseHdc(dc);
            }
            bmp.Save(path, ImageFormat.Png);

            long lit = 0;
            long total = 0;
            for (int y = 0; y < h; y += 3)
            {
                for (int x = 0; x < w; x += 3)
                {
                    Color c = bmp.GetPixel(x, y);
                    total++;
                    if (c.R + c.G + c.B > 60) lit++;
                }
            }
            return string.Format("{0}x{1} lit={2:0.0}%", w, h, lit * 100.0 / Math.Max(1, total));
        }
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$hwndStr = [Shot2]::Bring('MacroForge')
if ($hwndStr -eq '0') { Write-Host '没有运行中的 MacroForge'; exit 1 }
$hwnd = [int64]$hwndStr
Start-Sleep -Milliseconds 600

$p = Get-Process MacroForge | Select-Object -First 1
$win = [System.Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
$wr = $win.Current.BoundingRectangle
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
$lists = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::List)))
$nav = $lists | Where-Object { $_.Current.BoundingRectangle.X -lt ($wr.X + 250) } | Select-Object -First 1
$navItems = $nav.FindAll([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::ListItem)))

foreach ($item in @(
    @{ Index = 0; File = 'screenshot-clicker.png' },
    @{ Index = 3; File = 'screenshot-script.png' },
    @{ Index = 4; File = 'screenshot-settings.png' }
)) {
    $navItems[$item.Index].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 900
    $path = Join-Path $OutDir $item.File
    $info = [Shot2]::Save($hwnd, $path)
    Write-Host ("{0}  {1}" -f $item.File, $info)
}
Get-ChildItem $OutDir | Select-Object Name, @{n='KB';e={[math]::Round($_.Length/1KB,1)}}
