using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MacroForge.Core;

namespace MacroForge.Views;

public partial class ClickerPage : UserControl, IPage
{
    private readonly AppServices _app;
    private readonly DispatcherTimer _live;
    private DispatcherTimer? _pick;
    private int _pickSeconds;
    private bool _loading;
    private bool _syncFreq;

    public ClickerPage(AppServices app)
    {
        _app = app;
        InitializeComponent();

        LoadSettings();
        UpdateLive();

        _live = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background,
            (_, _) => UpdateLive(), Dispatcher);
        _live.Start();

        _app.Clicker.StateChanged += OnEngineState;
        _app.HotkeysApplied += SyncHotkeyBox;
    }

    /// <summary>热键被占用自动降级后，把框里的显示同步成实际生效的键。</summary>
    private void SyncHotkeyBox()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            HotkeyBox.Hotkey = _app.Settings.HotkeyClicker;
        }
        finally
        {
            _loading = false;
        }
        UpdateLive();
    }

    private ClickerSettings C => _app.Settings.Clicker;

    private void OnEngineState()
    {
        Dispatcher.BeginInvoke(new Action(UpdateLive));
    }

    // ------------------------------------------------------------------
    // 载入设置
    // ------------------------------------------------------------------
    private void LoadSettings()
    {
        _loading = true;
        var c = C;
        ButtonList.SelectedIndex = (int)c.Button;
        TypeList.SelectedIndex = c.DoubleClick ? 1 : 0;
        IntervalBox.Value = c.IntervalMs;
        CpsBox.Value = Math.Round(1000.0 / Math.Max(1, c.IntervalMs), 1);
        PressBox.Value = c.PressMs;
        JitterSwitch.IsChecked = c.RandomizeInterval;
        JitterBox.Value = c.JitterMs;
        PositionList.SelectedIndex = c.UseFixedPosition ? 1 : 0;
        XBox.Value = c.X;
        YBox.Value = c.Y;
        RandomPosSwitch.IsChecked = c.RandomizePosition;
        RadiusBox.Value = c.PositionRadius;
        LimitBox.Value = c.ClickLimit;
        HotkeyBox.Hotkey = _app.Settings.HotkeyClicker;
        _loading = false;

        UpdateEnabledStates();
    }

    private void UpdateEnabledStates()
    {
        XBox.IsEnabled = C.UseFixedPosition;
        YBox.IsEnabled = C.UseFixedPosition;
        PickBtn.IsEnabled = C.UseFixedPosition && _pick is null;
        JitterBox.IsEnabled = C.RandomizeInterval;
        RadiusBox.IsEnabled = C.RandomizePosition;
    }

    // ------------------------------------------------------------------
    // 交互
    // ------------------------------------------------------------------
    private void ButtonList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || ButtonList.SelectedIndex < 0) return;
        C.Button = (MouseButtonKind)ButtonList.SelectedIndex;
        _app.SaveSettings();
    }

    private void TypeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || TypeList.SelectedIndex < 0) return;
        C.DoubleClick = TypeList.SelectedIndex == 1;
        _app.SaveSettings();
    }

    private void PressBox_ValueChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        C.PressMs = (int)Math.Round(PressBox.Value);
        _app.SaveSettings();
    }

    private void IntervalBox_ValueChanged(object sender, EventArgs e)
    {
        if (_loading || _syncFreq) return;
        int ms = Math.Max(1, (int)Math.Round(IntervalBox.Value));
        C.IntervalMs = ms;
        _syncFreq = true;
        CpsBox.Value = Math.Round(1000.0 / ms, 1);
        _syncFreq = false;
        _app.SaveSettings();
    }

    private void CpsBox_ValueChanged(object sender, EventArgs e)
    {
        if (_loading || _syncFreq) return;
        double cps = Math.Max(0.1, CpsBox.Value);
        int ms = Math.Max(1, (int)Math.Round(1000.0 / cps));
        C.IntervalMs = ms;
        _syncFreq = true;
        IntervalBox.Value = ms;
        _syncFreq = false;
        _app.SaveSettings();
    }

    private void JitterSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        C.RandomizeInterval = JitterSwitch.IsChecked == true;
        UpdateEnabledStates();
        _app.SaveSettings();
    }

    private void JitterBox_ValueChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        C.JitterMs = (int)Math.Round(JitterBox.Value);
        _app.SaveSettings();
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && int.TryParse(b.Tag?.ToString(), out int ms))
        {
            IntervalBox.Value = ms;
        }
    }

    private void PositionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || PositionList.SelectedIndex < 0) return;
        C.UseFixedPosition = PositionList.SelectedIndex == 1;
        UpdateEnabledStates();
        _app.SaveSettings();
    }

    private void XBox_ValueChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        C.X = (int)Math.Round(XBox.Value);
        _app.SaveSettings();
    }

    private void YBox_ValueChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        C.Y = (int)Math.Round(YBox.Value);
        _app.SaveSettings();
    }

    private void RandomPosSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        C.RandomizePosition = RandomPosSwitch.IsChecked == true;
        UpdateEnabledStates();
        _app.SaveSettings();
    }

    private void RadiusBox_ValueChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        C.PositionRadius = (int)Math.Round(RadiusBox.Value);
        _app.SaveSettings();
    }

    private void LimitBox_ValueChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        C.ClickLimit = (int)Math.Round(LimitBox.Value);
        _app.SaveSettings();
    }

    private void HotkeyBox_HotkeyChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        _app.Settings.HotkeyClicker = HotkeyBox.Hotkey;
        _app.SaveSettings();
        UpdateLive();
    }

    private void PickBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_pick is not null) return;
        _pickSeconds = 3;
        PickBtn.IsEnabled = false;
        PickBtn.Content = $"{_pickSeconds} 秒后拾取";
        _pick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _pick.Tick += Pick_Tick;
        _pick.Start();
    }

    private void Pick_Tick(object? sender, EventArgs e)
    {
        _pickSeconds--;
        if (_pickSeconds > 0)
        {
            PickBtn.Content = $"{_pickSeconds} 秒后拾取";
            return;
        }

        _pick?.Stop();
        _pick = null;

        InputSender.GetCursor(out int x, out int y);
        PositionList.SelectedIndex = 1;
        XBox.Value = x;
        YBox.Value = y;

        C.UseFixedPosition = true;
        C.X = x;
        C.Y = y;
        _app.SaveSettings();

        PickBtn.Content = "拾取坐标";
        UpdateEnabledStates();
        _app.SetStatus($"已拾取坐标 ({x}, {y})");
    }

    private void ToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        _app.ToggleClicker();
    }

    private void StopAllBtn_Click(object sender, RoutedEventArgs e)
    {
        _app.StopAll();
    }

    // ------------------------------------------------------------------
    // 实时状态
    // ------------------------------------------------------------------
    private void UpdateLive()
    {
        var engine = _app.Clicker;
        string hk = _app.Settings.HotkeyClicker;
        bool hkOn = !KeyNames.IsNone(hk);
        string stopHk = KeyNames.Display(_app.Settings.HotkeyStopAll);

        ClicksText.Text = engine.ClickCount.ToString();
        StopAllBtn.Content = KeyNames.IsNone(_app.Settings.HotkeyStopAll) ? "停止全部" : $"停止全部 ({stopHk})";

        if (engine.IsRunning)
        {
            StateText.Text = "运行中";
            StateText.Foreground = (Brush)FindResource("B.Ok");
            StateDot.Background = (Brush)FindResource("B.Ok");
            StateSub.Text = (C.ClickLimit > 0 ? $"目标 {C.ClickLimit} 次" : "连点中")
                            + (hkOn ? $"，按 {hk} 停止" : "，点下方按钮停止");
            ToggleBtn.Content = hkOn ? $"停止 ({hk})" : "停止连点";
            ToggleBtn.Background = (Brush)FindResource("B.DangerGrad");
            ToggleBtn.BorderBrush = (Brush)FindResource("B.Danger");

            double seconds = engine.ElapsedMs / 1000.0;
            CpsText.Text = seconds > 0.25 ? (engine.ClickCount / seconds).ToString("0.0") : "—";
        }
        else
        {
            StateText.Text = "待机";
            StateText.Foreground = (Brush)FindResource("B.Text");
            StateDot.Background = (Brush)FindResource("B.TextMuted");
            StateSub.Text = hkOn ? $"按 {hk} 开始连点" : "热键已关闭，点下方按钮开始";
            ToggleBtn.Content = hkOn ? $"开始连点 ({hk})" : "开始连点";
            ToggleBtn.Background = (Brush)FindResource("B.AccentGrad");
            ToggleBtn.BorderBrush = (Brush)FindResource("B.Accent");
            CpsText.Text = "—";
        }
    }

    // ------------------------------------------------------------------
    // IPage
    // ------------------------------------------------------------------
    public void OnEnter()
    {
        LoadSettings();
        UpdateLive();
    }

    public void OnLeave()
    {
    }

    public void RefreshState()
    {
        UpdateLive();
    }
}
