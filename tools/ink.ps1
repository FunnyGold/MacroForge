# 选中第一个宏，然后对宏名称框做"墨迹行 + ASCII 预览"分析
param([string]$Out = "$env:TEMP\ink.txt")
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$code = @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

public static class Ink2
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

    public static Bitmap Capture(long hwnd)
    {
        RECT r; GetWindowRect(new IntPtr(hwnd), out r);
        var bmp = new Bitmap(r.R - r.L, r.B - r.T, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            IntPtr dc = g.GetHdc(); PrintWindow(new IntPtr(hwnd), dc, 2); g.ReleaseHdc(dc);
        }
        return bmp;
    }

    public static string Report(Bitmap bmp, int x, int y, int w, int h, int cols)
    {
        var sb = new StringBuilder();
        int first = -1, last = -1;
        for (int row = 0; row < h; row++)
        {
            int cnt = 0;
            for (int col = 0; col < w; col++)
            {
                int px = x + col, py = y + row;
                if (px < 0 || py < 0 || px >= bmp.Width || py >= bmp.Height) continue;
                Color c = bmp.GetPixel(px, py);
                if (c.R > 110 && c.G > 110 && c.B > 110) cnt++;
            }
            if (cnt > 0) { if (first < 0) first = row; last = row; }
        }

        int stepX = Math.Max(1, w / cols);
        int stepY = stepX;
        string ramp = " .:-=+*#%@";
        for (int row = 0; row < h; row += stepY)
        {
            var line = new StringBuilder();
            for (int col = 0; col < w; col += stepX)
            {
                double sum = 0; int n = 0;
                for (int dy = 0; dy < stepY && row + dy < h; dy++)
                    for (int dx = 0; dx < stepX && col + dx < w; dx++)
                    {
                        int px = x + col + dx, py = y + row + dy;
                        if (px < 0 || py < 0 || px >= bmp.Width || py >= bmp.Height) continue;
                        Color c = bmp.GetPixel(px, py);
                        sum += (c.R + c.G + c.B) / 3.0; n++;
                    }
                double v = n == 0 ? 0 : sum / n;
                int idx = (int)Math.Round(Math.Min(1.0, Math.Max(0.0, (v - 30) / 200.0)) * (ramp.Length - 1));
                line.Append(ramp[idx]);
            }
            sb.AppendLine(line.ToString());
        }
        return string.Format("box {0}x{1}  inkRows={2}..{3} visibleHeight={4}\n{5}",
            w, h, first, last, first < 0 ? 0 : last - first + 1, sb);
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing

$hwndStr = [Ink2]::Bring('MacroForge')
if ($hwndStr -eq '0') { Write-Host 'no process'; exit 1 }
$hwnd = [int64]$hwndStr
Start-Sleep -Milliseconds 500

$p = Get-Process MacroForge | Select-Object -First 1
$auto = [System.Windows.Automation.AutomationElement]::RootElement
$win = $auto.FindFirst([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)))
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e, $d, $o) { if ($d -gt 9) { return }; $c = $walker.GetFirstChild($e); while ($c) { $o.Add($c); All $c ($d+1) $o; $c = $walker.GetNextSibling($c) } }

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

# 选中宏列表第一项
$macroList = $lists | Where-Object { $_.Current.BoundingRectangle.X -gt ($win.Current.BoundingRectangle.Left + 250) } | Select-Object -First 1
if ($macroList) {
    $items = $macroList.FindAll([System.Windows.Automation.TreeScope]::Children,
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::ListItem)))
    Write-Host "宏列表项：$($items.Count)"
    if ($items.Count -gt 0) {
        try { $items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() } catch { Write-Host "选择失败: $_" }
        Start-Sleep -Milliseconds 700
    }
}

$all = New-Object System.Collections.Generic.List[object]
All $win 0 $all
$edits = @($all | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Edit' })
$wr = $win.Current.BoundingRectangle
$i = 0
foreach ($e in $edits) {
    $r = $e.Current.BoundingRectangle
    Write-Host ("[{0}] ({1:N0},{2:N0}) {3:N0}x{4:N0} name='{5}'" -f $i, $r.X, $r.Y, $r.Width, $r.Height, $e.Current.Name)
    $i++
}

$bmp = [Ink2]::Capture($hwnd)
$text = ""
foreach ($idx in 0, 1) {
    if ($idx -ge $edits.Count) { continue }
    $e = $edits[$idx]
    $r = $e.Current.BoundingRectangle
    if ($r.Width -lt 20) { continue }
    $lx = [int]($r.X - $wr.X); $ly = [int]($r.Y - $wr.Y)
    $text += "===== Edit[$idx] ($($e.Current.Name)) =====`r`n"
    $text += [Ink2]::Report($bmp, $lx, $ly, [int]$r.Width, [int]$r.Height, 70)
    $text += "`r`n"
}
[System.IO.File]::WriteAllText($Out, $text, (New-Object System.Text.UTF8Encoding($false)))
Write-Host $text
