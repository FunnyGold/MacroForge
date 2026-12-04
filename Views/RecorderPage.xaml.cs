using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MacroForge.Core;
using Microsoft.Win32;

namespace MacroForge.Views;

public partial class RecorderPage : UserControl, IPage
{
    private readonly AppServices _app;
    private readonly DispatcherTimer _tick;
    private bool _refreshing;
    private bool _loading;

    public RecorderPage(AppServices app)
    {
        _app = app;
        InitializeComponent();

        _loading = true;
        MovesCheck.IsChecked = _app.Settings.RecordMoves;
        KeysCheck.IsChecked = _app.Settings.RecordKeys;
        SampleBox.Value = _app.Settings.MoveSampleMs;
        SpeedBox.Value = _app.Settings.PlaybackSpeed;
        LoopBox.Value = _app.Settings.PlaybackLoops;
        SmoothSwitch.IsChecked = _app.Settings.PlaybackSmooth;
        _loading = false;

        RefreshList();
        UpdateStatus();
        UpdatePlayback();

        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background,
            (_, _) => UpdateStatus(), Dispatcher);
        _tick.Start();

        _app.Player.StateChanged += () => Dispatcher.BeginInvoke(new Action(UpdatePlayback));
        _app.StateChanged += () => Dispatcher.BeginInvoke(new Action(() =>
        {
            UpdatePlayback();
            UpdateStatus();
        }));

        _app.PlaybackHandler = () =>
        {
            if (RecList.SelectedItem is not Recording rec) return false;
            Play(rec);
            return true;
        };
    }

    private Recording? Selected => RecList.SelectedItem as Recording;

    // ------------------------------------------------------------------
    // 列表
    // ------------------------------------------------------------------
    private void RefreshList(int? selectIndex = null)
    {
        _refreshing = true;
        int idx = selectIndex ?? RecList.SelectedIndex;
        RecList.ItemsSource = null;
        RecList.ItemsSource = _app.Recordings;
        if (_app.Recordings.Count > 0)
        {
            RecList.SelectedIndex = Math.Clamp(idx < 0 ? 0 : idx, 0, _app.Recordings.Count - 1);
        }
        _refreshing = false;

        EmptyHint.Visibility = _app.Recordings.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateDetail();
    }

    private void UpdateDetail()
    {
        var rec = Selected;
        bool has = rec is not null;
        NameBox.IsEnabled = has;
        ConvertBtn.IsEnabled = has;
        ExportBtn.IsEnabled = has;
        DeleteBtn.IsEnabled = has;

        if (!has)
        {
            NameBox.Text = "";
            DetailText.Text = "未选择录制内容";
            return;
        }

        NameBox.Text = rec!.Name;
        string keyboard = rec.HasKeyboard ? "含键盘事件" : "仅鼠标事件";
        DetailText.Text = $"{rec.Events.Count} 个事件 · 时长 {rec.DurationText} · {keyboard}\n创建于 {rec.Created:yyyy-MM-dd HH:mm:ss}";
    }

    private void RecList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing) return;
        UpdateDetail();
    }

    private void RecList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Selected is not null) Play(Selected);
    }

    // ------------------------------------------------------------------
    // 录制
    // ------------------------------------------------------------------
    private void RecordBtn_Click(object sender, RoutedEventArgs e)
    {
        bool wasRecording = _app.Recorder.IsRecording;
        _app.ToggleRecording();
        if (wasRecording) RefreshList(0);
        UpdateStatus();
    }

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _app.Settings.RecordMoves = MovesCheck.IsChecked == true;
        _app.Settings.RecordKeys = KeysCheck.IsChecked == true;
        _app.SaveSettings();
    }

    private void SampleBox_ValueChanged(object sender, EventArgs e)
    {
        if (_loading) return;
        _app.Settings.MoveSampleMs = (int)Math.Round(SampleBox.Value);
        _app.SaveSettings();
    }

    private void UpdateStatus()
    {
        bool rec = _app.Recorder.IsRecording;
        string hk = _app.Settings.HotkeyRecord;
        bool hkOn = !KeyNames.IsNone(hk);

        RecordBtn.Content = rec
            ? (hkOn ? $"停止录制 ({hk})" : "停止录制")
            : (hkOn ? $"开始录制 ({hk})" : "开始录制");
        RecDot.Background = (Brush)FindResource(rec ? "B.Danger" : "B.TextMuted");
        RecStatus.Text = rec
            ? $"录制中 · {_app.Recorder.ElapsedMs / 1000.0:0.0} 秒 · {_app.Recorder.EventCount} 个事件"
            : "未开始录制";
        RecStatus.Foreground = (Brush)FindResource(rec ? "B.Danger" : "B.TextMuted");
    }

    // ------------------------------------------------------------------
    // 回放
    // ------------------------------------------------------------------
    private void PlaybackSetting_Changed(object sender, EventArgs e)
    {
        if (_loading) return;
        _app.Settings.PlaybackSpeed = SpeedBox.Value;
        _app.Settings.PlaybackLoops = (int)Math.Round(LoopBox.Value);
        _app.Settings.PlaybackSmooth = SmoothSwitch.IsChecked == true;
        _app.SaveSettings();

        SpeedHint.Text = SpeedBox.Value > 1.001
            ? $"{SpeedBox.Value:0.00}x 加速"
            : SpeedBox.Value < 0.999
                ? $"{SpeedBox.Value:0.00}x 慢放"
                : "1.00x 原速";
    }

    private void Play(Recording rec)
    {
        if (_app.Player.IsRunning)
        {
            _app.SetStatus("正在回放中，请先停止");
            return;
        }

        double speed = SpeedBox.Value <= 0 ? 1 : SpeedBox.Value;
        int loops = (int)Math.Round(LoopBox.Value);
        bool smooth = SmoothSwitch.IsChecked == true;

        if (_app.Player.PlayRecording(rec, speed, loops, smooth))
        {
            _app.SetStatus($"开始回放「{rec.Name}」×{speed:0.00}，{(loops <= 0 ? "无限循环" : loops + " 次")}");
        }
    }

    private void PlayBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is Recording rec) Play(rec);
        else _app.SetStatus("请先在列表中选择一条录制");
    }

    private void StopPlayBtn_Click(object sender, RoutedEventArgs e)
    {
        _app.Player.Stop();
        UpdatePlayback();
    }

    private void UpdatePlayback()
    {
        bool playing = _app.Player.IsRunning;
        string hk = _app.Settings.HotkeyPlayback;
        PlayBtn.Content = playing
            ? "回放中…"
            : (KeyNames.IsNone(hk) ? "播放选中录制" : $"播放选中录制 ({hk})");
        StopPlayBtn.IsEnabled = playing;
    }

    // ------------------------------------------------------------------
    // 编辑 / 导入导出
    // ------------------------------------------------------------------
    private void NameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        CommitRename();
    }

    private void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitRename();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void CommitRename()
    {
        if (_refreshing) return;
        if (Selected is not Recording rec) return;
        string text = NameBox.Text.Trim();
        if (text.Length == 0 || text == rec.Name) return;

        rec.Name = text;
        _app.SaveRecordings();
        int idx = RecList.SelectedIndex;
        RefreshList(idx);
    }

    private void ConvertBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not Recording rec) return;

        var macro = MacroConverter.FromRecording(rec);
        _app.Macros.Insert(0, macro);
        _app.SaveMacros();
        _app.PendingMacroId = macro.Id;
        _app.SetStatus($"已把「{rec.Name}」转换成宏脚本：{macro.Name}");
        _app.NavigateTo(3);
    }

    private void ExportBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not Recording rec) return;
        var dlg = new SaveFileDialog
        {
            Title = "导出录制",
            Filter = "录制文件 (*.json)|*.json",
            FileName = Sanitize(rec.Name) + ".json"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            Storage.Export(dlg.FileName, rec);
            _app.SetStatus("已导出：" + dlg.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show("导出失败：" + ex.Message, "MacroForge", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "导入录制",
            Filter = "录制文件 (*.json)|*.json|所有文件 (*.*)|*.*"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var rec = Storage.Import<Recording>(dlg.FileName);
            if (rec is null || rec.Events is null)
            {
                MessageBox.Show("文件格式不正确。", "MacroForge", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            rec.Id = Guid.NewGuid().ToString("N");
            if (string.IsNullOrWhiteSpace(rec.Name)) rec.Name = Path.GetFileNameWithoutExtension(dlg.FileName);
            _app.Recordings.Insert(0, rec);
            _app.SaveRecordings();
            RefreshList(0);
            _app.SetStatus("已导入录制：" + rec.Name);
        }
        catch (Exception ex)
        {
            MessageBox.Show("导入失败：" + ex.Message, "MacroForge", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not Recording rec) return;
        var result = MessageBox.Show($"确定删除录制「{rec.Name}」？", "MacroForge",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        _app.Recordings.Remove(rec);
        _app.SaveRecordings();
        RefreshList(0);
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Recordings.Count == 0) return;
        var result = MessageBox.Show("确定清空全部录制内容？此操作不可撤销。", "MacroForge",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        _app.Recordings.Clear();
        _app.SaveRecordings();
        RefreshList();
    }

    private static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }
        return name;
    }

    // ------------------------------------------------------------------
    // IPage
    // ------------------------------------------------------------------
    public void OnEnter()
    {
        _loading = true;
        SpeedBox.Value = _app.Settings.PlaybackSpeed;
        LoopBox.Value = _app.Settings.PlaybackLoops;
        _loading = false;
        RefreshList();
        UpdateStatus();
        UpdatePlayback();
    }

    public void OnLeave()
    {
    }

    public void RefreshState()
    {
        UpdateStatus();
        UpdatePlayback();
    }
}
