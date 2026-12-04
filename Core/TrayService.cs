using System;
using System.IO;
using System.Windows;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace MacroForge.Core;

/// <summary>系统托盘图标与菜单。</summary>
public sealed class TrayService : IDisposable
{
    private readonly WinForms.NotifyIcon _icon;
    private readonly WinForms.ToolStripMenuItem _clickerItem;
    private readonly WinForms.ToolStripMenuItem _stopItem;
    private readonly AppServices _app;
    private readonly Window _window;
    private bool _disposed;

    public TrayService(AppServices app, Window window)
    {
        _app = app;
        _window = window;

        _icon = new WinForms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "MacroForge 键鼠宏工坊",
            Visible = true
        };

        var menu = new WinForms.ContextMenuStrip();
        var show = new WinForms.ToolStripMenuItem("显示主界面");
        show.Click += (_, _) => Restore();

        _clickerItem = new WinForms.ToolStripMenuItem("连点器：开始");
        _clickerItem.Click += (_, _) =>
        {
            _app.ToggleClicker();
            RefreshText();
        };

        var stopAll = new WinForms.ToolStripMenuItem("停止全部 (F12)");
        stopAll.Click += (_, _) => _app.StopAll(true);
        _stopItem = stopAll;

        var exit = new WinForms.ToolStripMenuItem("退出");
        exit.Click += (_, _) => App.Current.ExitApp();

        menu.Items.Add(show);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_clickerItem);
        menu.Items.Add(stopAll);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(exit);
        _icon.ContextMenuStrip = menu;
        _icon.DoubleClick += (_, _) => Restore();

        _app.StateChanged += RefreshText;
        RefreshText();
    }

    private static Drawing.Icon LoadIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/app.ico");
            var stream = Application.GetResourceStream(uri)?.Stream;
            if (stream is not null)
            {
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                ms.Position = 0;
                return new Drawing.Icon(ms, 32, 32);
            }
        }
        catch { /* ignore */ }
        return Drawing.SystemIcons.Application;
    }

    private void RefreshText()
    {
        if (_disposed) return;
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(new Action(RefreshText));
            return;
        }
        try
        {
            _clickerItem.Text = _app.Clicker.IsRunning ? "连点器：停止" : "连点器：开始";
            _stopItem.Text = KeyNames.IsNone(_app.Settings.HotkeyStopAll)
                ? "停止全部"
                : $"停止全部 ({_app.Settings.HotkeyStopAll})";
        }
        catch { /* ignore */ }
    }

    public void Restore()
    {
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
        _window.Topmost = true;
        _window.Topmost = _app.Settings.TopMost;
    }

    public void ShowBalloon(string title, string text)
    {
        try
        {
            _icon.ShowBalloonTip(2500, title, text, WinForms.ToolTipIcon.Info);
        }
        catch { /* ignore */ }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _app.StateChanged -= RefreshText;
        _icon.Visible = false;
        _icon.Dispose();
    }
}
