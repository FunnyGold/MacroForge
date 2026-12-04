# 截取 MacroForge 主窗口（PrintWindow），可只裁一块区域
param(
    [string]$Out = "$env:TEMP\mf.png",
    [int]$X = -1, [int]$Y = -1, [int]$W = 0, [int]$H = 0
)

$code = @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class Shot
{
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

    public static Bitmap Capture(IntPtr hwnd, RECT r)
    {
        int w = r.R - r.L, hh = r.B - r.T;
        var bmp = new Bitmap(Math.Max(1, w), Math.Max(1, hh), PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            IntPtr dc = g.GetHdc();
            PrintWindow(hwnd, dc, 2);
            g.ReleaseHdc(dc);
        }
        return bmp;
    }

    public static void Save(IntPtr hwnd, string path, int x, int y, int w, int h)
    {
        RECT r; GetWindowRect(hwnd, out r);
        using (var full = Capture(hwnd, r))
        {
            if (x >= 0 && w > 0 && h > 0)
            {
                var cropRect = new Rectangle(x, y, w, h);
                cropRect.Intersect(new Rectangle(0, 0, full.Width, full.Height));
                using (var crop = full.Clone(cropRect, full.PixelFormat))
                    crop.Save(path, ImageFormat.Png);
            }
            else full.Save(path, ImageFormat.Png);
        }
    }

    public static string Bring(string procName)
    {
        var ps = System.Diagnostics.Process.GetProcessesByName(procName);
        if (ps.Length == 0) return "no-process";
        IntPtr h = ps[0].MainWindowHandle;
        if (h == IntPtr.Zero) return "no-hwnd";
        ShowWindow(h, 9);
        SetForegroundWindow(h);
        return h.ToString();
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing

Add-Type -AssemblyName System.Drawing
$r = [Shot]::Bring('MacroForge')
Write-Host "hwnd=$r"
Start-Sleep -Milliseconds 600
[Shot]::Save([IntPtr][int64]$r, $Out, $X, $Y, $W, $H)
Write-Host "saved: $Out"
