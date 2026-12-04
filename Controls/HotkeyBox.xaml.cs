using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MacroForge.Core;

namespace MacroForge.Controls;

public partial class HotkeyBox : UserControl
{
    private bool _armed;
    private Window? _host;

    public static readonly DependencyProperty HotkeyProperty = DependencyProperty.Register(
        nameof(Hotkey), typeof(string), typeof(HotkeyBox),
        new FrameworkPropertyMetadata("F6", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnHotkeyChanged));

    public string Hotkey
    {
        get => (string)GetValue(HotkeyProperty);
        set => SetValue(HotkeyProperty, value);
    }

    public event EventHandler? HotkeyChanged;

    public HotkeyBox()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private static void OnHotkeyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var box = (HotkeyBox)d;
        if (!box._armed)
        {
            box.ResetVisual();
        }
        box.HotkeyChanged?.Invoke(box, EventArgs.Empty);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _host = Window.GetWindow(this);
        if (_host is not null) _host.Deactivated += Host_Deactivated;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_host is not null)
        {
            _host.Deactivated -= Host_Deactivated;
            _host = null;
        }
        Cancel();
    }

    private void Host_Deactivated(object? sender, EventArgs e)
    {
        if (_armed) Cancel();
    }

    private void SetButton_Click(object sender, RoutedEventArgs e)
    {
        if (_armed) Cancel();
        else Arm();
        e.Handled = true;
    }

    private void NoneButton_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_armed) Cancel();
        if (KeyNames.IsNone(Hotkey)) return;

        Hotkey = "";
        var app = AppServices.Current;
        if (app is not null)
        {
            app.ApplyHotkeys();
            app.SetStatus("已关闭这个热键");
        }
    }

    private void Root_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_armed) Cancel();
        else Arm();
    }

    private void Arm()
    {
        var app = AppServices.Current;
        if (app is null) return;

        _armed = true;
        ValueText.Text = "请按下按键…（Esc 取消）";
        ValueText.Foreground = (Brush)FindResource("B.AccentHi");
        Root.BorderBrush = (Brush)FindResource("B.Accent");
        SetButton.Content = "取消";

        app.CaptureCallback = combo =>
        {
            if (combo is null)
            {
                Cancel();
                app.SetStatus("已取消热键设置");
            }
            else
            {
                _armed = false;
                Hotkey = combo;
                ResetVisual();
                app.ApplyHotkeys();
                if (!string.IsNullOrEmpty(app.LastHotkeyError))
                {
                    app.SetStatus("热键没有生效：" + combo);
                    MessageBox.Show(app.LastHotkeyError, "设置热键",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                else
                {
                    app.SetStatus("热键已设置为 " + combo);
                }
            }
        };
    }

    private void Cancel()
    {
        if (!_armed) return;
        _armed = false;
        var app = AppServices.Current;
        if (app is not null && app.CaptureCallback is not null)
        {
            app.CaptureCallback = null;
        }
        ResetVisual();
    }

    private void ResetVisual()
    {
        bool empty = KeyNames.IsNone(Hotkey);
        ValueText.Text = empty ? "无" : Hotkey.Trim();
        ValueText.Foreground = (Brush)FindResource(empty ? "B.TextMuted" : "B.Text");
        Root.BorderBrush = (Brush)FindResource("B.Border");
        SetButton.Content = "设置";
        NoneButton.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
    }
}
