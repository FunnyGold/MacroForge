# 验证步骤对话框里的多行「要输入的文字」不再被裁切
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$code = @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;

public static class Dlg
{
    public delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

    public static long[] WindowsOf(int pid)
    {
        var list = new List<long>();
        EnumWindows((h, p) =>
        {
            uint wpid; GetWindowThreadProcessId(h, out wpid);
            if (wpid == (uint)pid && IsWindowVisible(h)) list.Add(h.ToInt64());
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }

    public static string TitleOf(long hwnd)
    {
        var sb = new StringBuilder(512);
        GetWindowText(new IntPtr(hwnd), sb, 512);
        return sb.ToString();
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

    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);

    public static void Click(int x, int y)
    {
        SetCursorPos(x, y);
        System.Threading.Thread.Sleep(120);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(60);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    }

    public static string Rows(Bitmap bmp, int x, int y, int w, int h)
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
                if (c.R > 200 && c.G > 200 && c.B > 200) cnt++;
            }
            counts[row] = cnt;
            if (cnt > 0) { if (first < 0) first = row; last = row; }
        }
        var prof = new StringBuilder();
        for (int i = 0; i < h; i++) prof.Append(counts[i]).Append(i == h - 1 ? "" : ",");
        return string.Format("box {0}x{1} inkRows={2}..{3} firstInkRow={4} lastInkRow={5}\n{6}",
            w, h, first, last, first, last, prof);
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing

$p = Get-Process MacroForge | Select-Object -First 1
$auto = [System.Windows.Automation.AutomationElement]::RootElement
$win = $auto.FindFirst([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $p.Id)))
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
function All($e, $d, $o) { if ($d -gt 10) { return }; $c = $walker.GetFirstChild($e); while ($c) { $o.Add($c); All $c ($d+1) $o; $c = $walker.GetNextSibling($c) } }
function Snap($root) { $l = New-Object System.Collections.Generic.List[object]; All $root 0 $l; return $l }

# 主窗口 → 宏脚本页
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

$macroList = $lists | Where-Object { $_.Current.BoundingRectangle.X -gt ($win.Current.BoundingRectangle.Left + 250) } | Select-Object -First 1
$items = $macroList.FindAll([System.Windows.Automation.TreeScope]::Children,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem)))
Write-Host "宏条目数：$($items.Count)"
if ($items.Count -gt 0) { $items[0].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 600 }

$add = (Snap $win) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Button' -and $_.Current.Name -eq '+ 添加步骤' } | Select-Object -First 1
if (-not $add) { Write-Host '找不到「+ 添加步骤」'; exit 1 }
$add.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
Start-Sleep -Milliseconds 1200

# 找对话框窗口
$handles = [Dlg]::WindowsOf($p.Id)
Write-Host "进程窗口数：$($handles.Count)"
$hMain = $p.MainWindowHandle.ToInt64()
$dlgHwnd = $null
foreach ($h in $handles) {
    if ($h -ne $hMain) {
        $t = [Dlg]::TitleOf($h)
        Write-Host ("  窗口 {0} 标题='{1}'" -f $h, $t)
        if ($t -eq '步骤') { $dlgHwnd = $h }
    }
}
if (-not $dlgHwnd) { Write-Host '对话框窗口没找到'; exit 1 }
$dlg = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$dlgHwnd)

# 步骤类型 -> 文本
$combo = $dlg.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ComboBox))) | Select-Object -First 1
$combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
Start-Sleep -Milliseconds 600
$kinds = $dlg.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::ListItem)))
foreach ($k in $kinds) { Write-Host ("  类型项：" + $k.Current.Name) }
$textItem = $kinds | Where-Object { $_.Current.Name -eq '文本' -and $_.Current.BoundingRectangle.Width -gt 10 } | Select-Object -First 1
if (-not $textItem) { Write-Host '找不到「文本」类型'; exit 1 }
$tr2 = $textItem.Current.BoundingRectangle
Write-Host ("  点击「文本」@({0},{1})" -f [int]($tr2.X + $tr2.Width / 2), [int]($tr2.Y + $tr2.Height / 2))
[Dlg]::Click([int]($tr2.X + $tr2.Width / 2), [int]($tr2.Y + $tr2.Height / 2))
Start-Sleep -Milliseconds 900

# 填入多行文字
$edits = @((Snap $dlg) | Where-Object { $_.Current.ControlType.ProgrammaticName -eq 'ControlType.Edit' })
Write-Host "对话框输入框：$($edits.Count)"
foreach ($e in $edits) { Write-Host ("  Edit {0}x{1} @({2},{3})" -f $e.Current.BoundingRectangle.Width, $e.Current.BoundingRectangle.Height, $e.Current.BoundingRectangle.X, $e.Current.BoundingRectangle.Y) }
$body = $edits | Where-Object { $_.Current.BoundingRectangle.Height -gt 50 } | Select-Object -First 1
if (-not $body) { Write-Host '找不到多行输入框'; exit 1 }
$body.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue("第一行文字`n第二行文字`n第三行文字`n第四行文字`n第五行文字")
Start-Sleep -Milliseconds 700

# 截图测量
$br = $body.Current.BoundingRectangle
$dr = $dlg.Current.BoundingRectangle
$bmp = [Dlg]::Capture($dlgHwnd)
$report = [Dlg]::Rows($bmp, [int]($br.X - $dr.X), [int]($br.Y - $dr.Y), [int]$br.Width, [int]$br.Height)
Write-Host "--- 多行文本域墨迹 ---"
Write-Host $report
$bmp.Save('E:\LinShi\DSH\软件\连点器\本体\tools\dlg.png', [System.Drawing.Imaging.ImageFormat]::Png)
