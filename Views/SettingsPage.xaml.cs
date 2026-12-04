using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MacroForge.Core;

namespace MacroForge.Views;

public partial class SettingsPage : UserControl, IPage
{
    private readonly AppServices _app;
    private bool _loading;

    public SettingsPage(AppServices app)
    {
        _app = app;
        InitializeComponent();
        LoadValues();
        // 热键被占用自动降级后，把框里的显示同步成实际生效的键
        _app.HotkeysApplied += SyncHotkeyBoxes;
    }

    private void SyncHotkeyBoxes()
    {
        if (_loading) return;
        _loading = true;
        try
        {
            HkClicker.Hotkey = _app.Settings.HotkeyClicker;
            HkRecord.Hotkey = _app.Settings.HotkeyRecord;
            HkPlayback.Hotkey = _app.Settings.HotkeyPlayback;
            HkStop.Hotkey = _app.Settings.HotkeyStopAll;
        }
        finally
        {
            _loading = false;
        }
        UpdateHotkeyTip();
    }

    private void LoadValues()
    {
        _loading = true;
        var s = _app.Settings;

        HkClicker.Hotkey = s.HotkeyClicker;
        HkRecord.Hotkey = s.HotkeyRecord;
        HkPlayback.Hotkey = s.HotkeyPlayback;
        HkStop.Hotkey = s.HotkeyStopAll;

        TraySwitch.IsChecked = s.MinimizeToTray;
        StartMinSwitch.IsChecked = s.StartMinimized;
        TopmostSwitch.IsChecked = s.TopMost;
        SoundSwitch.IsChecked = s.SoundFeedback;
        IgnoreSelfSwitch.IsChecked = s.QuickMacroIgnoreSelf;
        ScanCodeSwitch.IsChecked = s.ScanCodeMode;
        SimInputSwitch.IsChecked = s.AcceptSimulatedInput;
        AutoUpdateSwitch.IsChecked = s.AutoCheckUpdate;

        DataPathText.Text = _app.Storage.DataDir;
        VersionText.Text = $"当前版本 {UpdateService.CurrentVersionText} · 更新源 github.com/FunnyGold/MacroForge";
        UpdateHotkeyTip();

        var version = typeof(SettingsPage).Assembly.GetName().Version;
        AboutText.Text =
            $"MacroForge 键鼠宏工坊  v{version?.ToString(3)}\n" +
            "键鼠连点器 · 键鼠录制回放 · 键盘宏 · 宏脚本编排\n\n" +
            "所有数据保存在程序目录，复制整个文件夹即可迁移。";
        _loading = false;

        RefreshLog();
    }

    private void UpdateHotkeyTip()
    {
        var s = _app.Settings;
        HotkeyTipText.Text =
            $"当前：{KeyNames.Display(s.HotkeyClicker)} 连点 / {KeyNames.Display(s.HotkeyRecord)} 录制 / " +
            $"{KeyNames.Display(s.HotkeyPlayback)} 回放 / {KeyNames.Display(s.HotkeyStopAll)} 全部停止。" +
            "点「无」可关闭某个热键，其它功能不受影响。";
    }

    // ------------------------------------------------------------------
    // 快捷键
    // ------------------------------------------------------------------
    private void Hk_Clicker_Changed(object sender, EventArgs e)
    {
        if (_loading) return;
        _app.Settings.HotkeyClicker = HkClicker.Hotkey;
        _app.SaveSettings();
        UpdateHotkeyTip();
    }

    private void Hk_Record_Changed(object sender, EventArgs e)
    {
        if (_loading) return;
        _app.Settings.HotkeyRecord = HkRecord.Hotkey;
        _app.SaveSettings();
        UpdateHotkeyTip();
    }

    private void Hk_Playback_Changed(object sender, EventArgs e)
    {
        if (_loading) return;
        _app.Settings.HotkeyPlayback = HkPlayback.Hotkey;
        _app.SaveSettings();
        UpdateHotkeyTip();
    }

    private void Hk_Stop_Changed(object sender, EventArgs e)
    {
        if (_loading) return;
        _app.Settings.HotkeyStopAll = HkStop.Hotkey;
        _app.SaveSettings();
        UpdateHotkeyTip();
    }

    private void ResetHotkeys_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;
        HkClicker.Hotkey = "F6";
        HkRecord.Hotkey = "F8";
        HkPlayback.Hotkey = "F7";
        HkStop.Hotkey = "F12";

        _app.Settings.HotkeyClicker = "F6";
        _app.Settings.HotkeyRecord = "F8";
        _app.Settings.HotkeyPlayback = "F7";
        _app.Settings.HotkeyStopAll = "F12";
        _loading = false;

        _app.SaveSettings();
        _app.ApplyHotkeys();
        UpdateHotkeyTip();
        _app.SetStatus("已恢复默认快捷键");
    }

    // ------------------------------------------------------------------
    // 开关
    // ------------------------------------------------------------------
    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not ToggleButton tb) return;
        bool on = tb.IsChecked == true;
        var s = _app.Settings;

        switch (tb.Tag as string)
        {
            case "tray":
                s.MinimizeToTray = on;
                break;
            case "startmin":
                s.StartMinimized = on;
                break;
            case "topmost":
                s.TopMost = on;
                var w = Window.GetWindow(this);
                if (w is not null) w.Topmost = on;
                break;
            case "sound":
                s.SoundFeedback = on;
                break;
            case "ignoreself":
                s.QuickMacroIgnoreSelf = on;
                break;
            case "scancode":
                s.ScanCodeMode = on;
                InputSender.UseScanCode = on;
                break;
            case "siminput":
                s.AcceptSimulatedInput = on;
                break;
            case "autoupdate":
                s.AutoCheckUpdate = on;
                break;
        }

        _app.SaveSettings();
    }

    // ------------------------------------------------------------------
    // 更新
    // ------------------------------------------------------------------
    private bool _checkingUpdate;

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_checkingUpdate) return;
        _checkingUpdate = true;
        CheckUpdateBtn.IsEnabled = false;

        try
        {
            UpdateText.Text = "正在检查…";
            var info = await UpdateService.CheckAsync();
            if (info is null)
            {
                UpdateText.Text = $"已是最新版本（{UpdateService.CurrentVersionText}）";
                _app.SetStatus("已是最新版本");
                return;
            }

            UpdateText.Text = $"发现新版本 {info.Version}";
            string notes = string.IsNullOrWhiteSpace(info.Notes) ? "" : "\n\n" + info.Notes;
            var ask = MessageBox.Show(
                $"发现新版本 {info.Version}（当前 {UpdateService.CurrentVersionText}）。{notes}\n\n要现在下载并更新吗？\n下载完成后程序会自动重启，设置和宏不受影响。",
                "检查更新", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (ask != MessageBoxResult.Yes)
            {
                UpdateText.Text = $"有新版本 {info.Version}（已取消）";
                return;
            }

            var progress = new Progress<double>(p =>
            {
                UpdateText.Text = $"正在下载… {p * 100:0}%";
            });
            string path = await UpdateService.DownloadAsync(info, progress);

            UpdateText.Text = "下载完成，正在替换并重启…";
            if (UpdateService.ApplyAndRestart(path, out string err))
            {
                _app.SetStatus($"已更新到 {info.Version}，正在重启");
                (Application.Current as App)?.ExitApp();
                return;
            }

            UpdateText.Text = "更新失败：" + err;
            MessageBox.Show("更新失败：" + err + "\n\n可以直接到 GitHub 下载新版：\n" + UpdateService.RepoUrl,
                "检查更新", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception ex)
        {
            UpdateText.Text = "检查失败：" + ex.Message;
            _app.SetStatus("检查更新失败：" + ex.Message);
        }
        finally
        {
            _checkingUpdate = false;
            CheckUpdateBtn.IsEnabled = true;
        }
    }

    // ------------------------------------------------------------------
    // 数据
    // ------------------------------------------------------------------
    private void OpenData_Click(object sender, RoutedEventArgs e)
    {
        OpenFolder(_app.Storage.DataDir);
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (System.IO.File.Exists(_app.Storage.LogPath))
            {
                Process.Start(new ProcessStartInfo(_app.Storage.LogPath) { UseShellExecute = true });
            }
            else
            {
                OpenFolder(_app.Storage.DataDir);
            }
        }
        catch (Exception ex)
        {
            _app.SetStatus("打开日志失败：" + ex.Message);
        }
    }

    private void OpenFolder(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _app.SetStatus("打开目录失败：" + ex.Message);
        }
    }

    private void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        var r = MessageBox.Show("将恢复所有默认设置（不会删除宏与录制）。是否继续？", "MacroForge",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (r != MessageBoxResult.Yes) return;

        _app.ResetSettings();
        var w = Window.GetWindow(this);
        if (w is not null) w.Topmost = _app.Settings.TopMost;
        LoadValues();
        _app.SetStatus("已恢复默认设置");
    }

    // ------------------------------------------------------------------
    // 日志
    // ------------------------------------------------------------------
    private void RefreshLog_Click(object sender, RoutedEventArgs e) => RefreshLog();

    private void RefreshLog()
    {
        var lines = Log.Snapshot().Reverse().Take(300).ToList();
        LogList.ItemsSource = lines;
    }

    public void OnEnter()
    {
        LoadValues();
    }

    public void OnLeave()
    {
    }

    public void RefreshState()
    {
    }
}
