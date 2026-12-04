using System;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MacroForge.Core;

namespace MacroForge.Views;

public partial class StepDialog : Window
{
    private static readonly string[] KindNames = { "按键", "文本", "鼠标移动", "鼠标点击", "滚轮", "等待", "备注" };
    private static readonly string[] ButtonNames = { "左键", "右键", "中键", "侧键1", "侧键2" };
    private static readonly string[] WheelDirs = { "向上滚动", "向下滚动" };

    private readonly AppServices _app;
    private readonly MacroStep _step;
    private bool _loading;

    public MacroStep Result => _step;

    public StepDialog(AppServices app, MacroStep? existing, string title)
    {
        _app = app;
        InitializeComponent();

        HeadText.Text = title;
        KindCombo.ItemsSource = KindNames;
        ClickButtonCombo.ItemsSource = ButtonNames;
        WheelDirCombo.ItemsSource = WheelDirs;

        _step = existing is null
            ? new MacroStep { Kind = StepKind.Key, Keys = "A" }
            : Clone(existing);

        LoadFields();
    }

    private static MacroStep Clone(MacroStep s)
    {
        string json = JsonSerializer.Serialize(s, Storage.Json);
        return JsonSerializer.Deserialize<MacroStep>(json, Storage.Json) ?? new MacroStep();
    }

    private void LoadFields()
    {
        _loading = true;
        KindCombo.SelectedIndex = (int)_step.Kind;

        KeyBox.Text = _step.Keys;
        KeyHoldBox.Value = _step.HoldMs;
        TextBody.Text = _step.Text;
        MoveXBox.Value = _step.X;
        MoveYBox.Value = _step.Y;
        RelativeSwitch.IsChecked = _step.Relative;
        MoveDurationBox.Value = _step.DurationMs;
        ClickButtonCombo.SelectedIndex = (int)_step.Button;
        ClickCountBox.Value = _step.Count;
        ClickHoldBox.Value = _step.HoldMs;
        WheelDirCombo.SelectedIndex = _step.WheelDelta < 0 ? 1 : 0;
        WheelCountBox.Value = Math.Max(1, _step.Count);
        DelayBox.Value = _step.DelayMs;
        NoteInput.Text = _step.Note;
        RepeatBox.Value = Math.Max(1, _step.Repeat);
        IntervalBox.Value = _step.IntervalMs;
        _loading = false;

        UpdatePanels((StepKind)Math.Max(0, KindCombo.SelectedIndex));
    }

    private void UpdatePanels(StepKind kind)
    {
        KeyPanel.Visibility = kind == StepKind.Key ? Visibility.Visible : Visibility.Collapsed;
        TextPanel.Visibility = kind == StepKind.Text ? Visibility.Visible : Visibility.Collapsed;
        MovePanel.Visibility = kind == StepKind.MouseMove ? Visibility.Visible : Visibility.Collapsed;
        ClickPanel.Visibility = kind == StepKind.MouseClick ? Visibility.Visible : Visibility.Collapsed;
        WheelPanel.Visibility = kind == StepKind.Wheel ? Visibility.Visible : Visibility.Collapsed;
        DelayPanel.Visibility = kind == StepKind.Delay ? Visibility.Visible : Visibility.Collapsed;
        NotePanel.Visibility = kind == StepKind.Note ? Visibility.Visible : Visibility.Collapsed;
        RepeatPanel.Visibility = kind is StepKind.Delay or StepKind.Note ? Visibility.Collapsed : Visibility.Visible;
    }

    private void KindCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || KindCombo.SelectedIndex < 0) return;
        UpdatePanels((StepKind)KindCombo.SelectedIndex);
    }

    private void CaptureKey_Click(object sender, RoutedEventArgs e)
    {
        _app.CaptureCallback = combo =>
        {
            if (combo is null) return;
            KeyBox.Text = combo;
            _app.SetStatus("已捕获按键：" + combo);
        };
        _app.SetStatus("请按下要使用的按键…（Esc 取消）");
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var kind = (StepKind)Math.Max(0, KindCombo.SelectedIndex);
        _step.Kind = kind;
        _step.Repeat = Math.Max(1, (int)Math.Round(RepeatBox.Value));
        _step.IntervalMs = (int)Math.Round(IntervalBox.Value);

        switch (kind)
        {
            case StepKind.Key:
                _step.Keys = KeyBox.Text.Trim();
                _step.HoldMs = (int)Math.Round(KeyHoldBox.Value);
                if (!KeyNames.TryParseCombo(_step.Keys, out _, out _))
                {
                    MessageBox.Show("按键写法无法识别，例如：A、F1、空格、Ctrl+C。", "MacroForge",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                break;
            case StepKind.Text:
                _step.Text = TextBody.Text;
                break;
            case StepKind.MouseMove:
                _step.X = (int)Math.Round(MoveXBox.Value);
                _step.Y = (int)Math.Round(MoveYBox.Value);
                _step.Relative = RelativeSwitch.IsChecked == true;
                _step.DurationMs = (int)Math.Round(MoveDurationBox.Value);
                break;
            case StepKind.MouseClick:
                _step.Button = (MouseButtonKind)Math.Max(0, ClickButtonCombo.SelectedIndex);
                _step.Count = Math.Max(1, (int)Math.Round(ClickCountBox.Value));
                _step.HoldMs = (int)Math.Round(ClickHoldBox.Value);
                break;
            case StepKind.Wheel:
                _step.WheelDelta = WheelDirCombo.SelectedIndex == 1 ? -120 : 120;
                _step.Count = Math.Max(1, (int)Math.Round(WheelCountBox.Value));
                break;
            case StepKind.Delay:
                _step.DelayMs = (int)Math.Round(DelayBox.Value);
                break;
            case StepKind.Note:
                _step.Note = NoteInput.Text;
                break;
        }

        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_app.CaptureCallback is not null) _app.CaptureCallback = null;
        base.OnClosed(e);
    }
}
