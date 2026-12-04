# 新建一个宏，用已知文本测量 NameBox 的实际墨迹高度
param([string]$Out = "$env:TEMP\probe.txt")
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$code = @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

public static class Ink3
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
        var counts = new int[h];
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
            counts[row] = cnt;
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

        var prof = new StringBuilder();
        for (int row = 0; row < h; row++) prof.Append(counts[row].ToString()).Append(row == h - 1 ? "" : ",");

        return string.Format("box {0}x{1}  inkRows={2}..{3} visibleHeight={4}\nrowCounts={5}\n{6}",
            w, h, first, last, first < 0 ? 0 : last - first + 1, prof, sb);
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing

$hwndStr = [Ink3]::Bring('MacroForge')
if ($hwndStr -eq '0') { Write-Host 'no process'; exit 1 }
$hwnd = [int64]$hwndStr
Start-Sleep -Milliseconds 400

$p = Get-Process MacroForge | Select-Object -First 1
$auto = [System.Windows.Automation.AutomationElement]::RootElement
$win = $auto.FindFirst([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)))
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e, $d, $o) { if ($d -gt 10) { return }; $c = $walker.GetFirstChild($e); while ($c) { $o.Add($c); All $c ($d+1) $o; $c = $walker.GetNextSibling($c) } }
function Snapshot() { $l = New-Object System.Collections.Generic.List[object]; All $win 0 $l; return $l }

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
Start-Sleep -Milliseconds 700

# 点「+ 新建宏」
$before = Snapshot
$btn = $before | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -eq '+ 新建宏' } | Select-Object -First 1
if (-not $btn) { Write-Host '没找到「+ 新建宏」按钮'; exit 1 }
$btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 900

$all = Snapshot
$edits = @($all | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Edit' })
$wr = $win.Current.BoundingRectangle
$i = 0
foreach ($e in $edits) {
    $r = $e.Current.BoundingRectangle
    $val = ''
    try { $val = $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { }
    Write-Host ("[{0}] ({1:N0},{2:N0}) {3:N0}x{4:N0} value='{5}'" -f $i, $r.X, $r.Y, $r.Width, $r.Height, $val)
    $i++
}

$bmp = [Ink3]::Capture($hwnd)
$text = ''
foreach ($e in $edits) {
    $r = $e.Current.BoundingRectangle
    if ($r.Width -lt 300) { continue }         # 只看宽的（宏名称）
    $val = ''
    try { $val = $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { }
    if ([string]::IsNullOrWhiteSpace($val)) { continue }
    $lx = [int]($r.X - $wr.X); $ly = [int]($r.Y - $wr.Y)
    $text += "===== Edit value='$val' 字号16 Height=38 =====`r`n"
    $text += [Ink3]::Report($bmp, $lx, $ly, 150, [int]$r.Height, 150)
    $text += "`r`n"
}
[System.IO.File]::WriteAllText($Out, $text, (New-Object System.Text.UTF8Encoding($false)))
Write-Host $text
