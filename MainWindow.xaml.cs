using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MacroForge.Core;
using MacroForge.Views;

namespace MacroForge;

public sealed class NavItem
{
    public string Title { get; init; } = "";
    public Geometry Icon { get; init; } = Geometry.Empty;
    public Brush Fill { get; init; } = Brushes.Transparent;
    public Brush? Stroke { get; init; }
    public double Thickness { get; init; } = 1.7;

    public override string ToString() => Title;
}

public partial class MainWindow : Window
{
    private readonly AppServices _app;
    private readonly List<IPage> _pages;
    private readonly DispatcherTimer _clock;
    private readonly TrayService _tray;
    private int _lastPage = -1;
    private bool _balloonShown;

    public MainWindow(AppServices app)
    {
        _app = app;
        InitializeComponent();

        Topmost = app.Settings.TopMost;

        _pages = new List<IPage>
        {
            new ClickerPage(app),
            new RecorderPage(app),
            new QuickMacroPage(app),
            new ScriptPage(app),
            new SettingsPage(app)
        };

        var accent = (Brush)FindResource("B.Accent");
        NavList.ItemsSource = new List<NavItem>
        {
            new() { Title = "连点器", Icon = (Geometry)FindResource("Icon.Cursor"), Fill = accent },
            new() { Title = "键鼠录制", Icon = (Geometry)FindResource("Icon.Record"), Fill = accent },
            new() { Title = "键盘宏", Icon = (Geometry)FindResource("Icon.Keyboard"), Stroke = accent },
            new() { Title = "宏脚本", Icon = (Geometry)FindResource("Icon.Script"), Stroke = accent },
            new() { Title = "设置", Icon = (Geometry)FindResource("Icon.Settings"), Stroke = accent }
        };

        NavList.SelectedIndex = Math.Clamp(app.Settings.LastPageIndex, 0, _pages.Count - 1);

        _tray = new TrayService(app, this);
        _app.NavigateRequested += OnNavigateRequested;
        _app.StateChanged += OnAppStateChanged;
        _app.HotkeysApplied += UpdateHotkeyHint;

        SourceInitialized += OnSourceInitialized;
        StateChanged += OnWindowStateChanged;
        Closing += OnClosing;

        _clock = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Background,
            (_, _) => Tick(), Dispatcher);
        _clock.Start();

        UpdateChips();
        UpdateHotkeyHint();
        TrayHint.Text = app.Settings.MinimizeToTray
            ? "关闭窗口后会最小化到托盘，双击托盘图标即可恢复。"
            : "关闭窗口将直接退出程序。";
    }

    // ------------------------------------------------------------------
    // 窗口外观
    // ------------------------------------------------------------------
    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int round = Native.DWMWCP_ROUND;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
            int dark = 1;
            Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        }
        catch { /* 旧系统忽略 */ }
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        MaxIcon.Data = Geometry.Parse(WindowState == WindowState.Maximized
            ? "M2,0 H10 V8 H0 V2 M2,0 V2 H0" // 还原
            : "M0,0 H10 V10 H0 Z");
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        try
        {
            DragMove();
        }
        catch { /* ignore */ }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void StopAll_Click(object sender, RoutedEventArgs e) => _app.StopAll(true);

    // ------------------------------------------------------------------
    // 导航
    // ------------------------------------------------------------------
    private void OnNavigateRequested(int index)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (index >= 0 && index < _pages.Count) NavList.SelectedIndex = index;
        }));
    }

    private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int index = NavList.SelectedIndex;
        if (index < 0 || index >= _pages.Count) return;

        if (_lastPage >= 0 && _lastPage < _pages.Count) _pages[_lastPage].OnLeave();

        PageHost.Content = _pages[index];
        _pages[index].OnEnter();
        _lastPage = index;

        _app.Settings.LastPageIndex = index;
        _app.SaveSettings();
    }

    // ------------------------------------------------------------------
    // 状态
    // ------------------------------------------------------------------
    private void OnAppStateChanged()
    {
        Dispatcher.BeginInvoke(new Action(UpdateChips));
    }

    private void UpdateChips()
    {
        ChipClicker.Visibility = _app.Clicker.IsRunning ? Visibility.Visible : Visibility.Collapsed;
        ChipRecord.Visibility = _app.Recorder.IsRecording ? Visibility.Visible : Visibility.Collapsed;
        ChipPlay.Visibility = _app.Player.IsRunning ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateHotkeyHint()
    {
        var s = _app.Settings;
        string cli = KeyNames.Display(s.HotkeyClicker);
        string rec = KeyNames.Display(s.HotkeyRecord);
        string play = KeyNames.Display(s.HotkeyPlayback);
        string stop = KeyNames.Display(s.HotkeyStopAll);
        HotkeyHintText.Text = $"{cli} 连点 · {rec} 录制 · {play} 回放 · {stop} 停止";
        SideStopBtn.Content = KeyNames.IsNone(s.HotkeyStopAll) ? "全部停止" : $"全部停止 ({stop})";
    }

    private void Tick()
    {
        if (!IsVisible) return;

        InputSender.GetCursor(out int x, out int y);
        CursorText.Text = $"X {x}  Y {y}";
        UpdateChips();
    }

    public void SetStatus(string message)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action<string>(SetStatus), message);
            return;
        }
        StatusText.Text = message;
    }

    // ------------------------------------------------------------------
    // 托盘
    // ------------------------------------------------------------------
    public void HideToTray()
    {
        Hide();
        if (_balloonShown) return;
        _balloonShown = true;
        _tray.ShowBalloon("MacroForge 仍在后台运行", "双击托盘图标可重新打开窗口，全局热键依然有效。");
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (App.Current.Exiting)
        {
            _tray.Dispose();
            return;
        }

        if (_app.Settings.MinimizeToTray)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        _tray.Dispose();
        Dispatcher.BeginInvoke(new Action(() => App.Current.ExitApp()));
    }
}
