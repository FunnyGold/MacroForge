using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MacroForge.Core;

namespace MacroForge.Views;

public partial class QuickMacroPage : UserControl, IPage
{
    private readonly AppServices _app;
    private bool _loading;
    private bool _capturing;

    public QuickMacroPage(AppServices app)
    {
        _app = app;
        InitializeComponent();
        LoadAll();
    }

    private QuickMacro? Selected => MacroList.SelectedItem as QuickMacro;

    private void LoadAll()
    {
        _loading = true;
        EnableSwitch.IsChecked = _app.Settings.QuickMacroEnabled;
        SchemeCombo.ItemsSource = _app.Schemes;
        SchemeCombo.SelectedItem = _app.ActiveScheme;
        _loading = false;

        UpdateEnableLabel();
        RefreshList();
    }

    private void UpdateEnableLabel()
    {
        bool on = _app.Settings.QuickMacroEnabled && _app.Quick.Enabled;
        EnableLabel.Text = on ? "键盘宏已启用" : "键盘宏已停用";
        EnableLabel.Foreground = (Brush)FindResource(on ? "B.Ok" : "B.TextMuted");
    }

    private void RefreshList(string? selectId = null)
    {
        var scheme = _app.ActiveScheme;
        var list = scheme?.Macros ?? new List<QuickMacro>();
        string? selId = selectId ?? Selected?.Id;

        MacroList.ItemsSource = null;
        MacroList.ItemsSource = list;
        if (list.Count > 0)
        {
            int idx = selId is null ? 0 : list.FindIndex(m => m.Id == selId);
            MacroList.SelectedIndex = idx < 0 ? 0 : idx;
        }

        EmptyHint.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        LoadEditor();
    }

    private void LoadEditor()
    {
        var m = Selected;
        bool has = m is not null;
        EditorPanel.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        EditorHint.Visibility = has ? Visibility.Collapsed : Visibility.Visible;

        if (m is null) return;

        _loading = true;
        NameBox.Text = m.Name;
        TriggerBox.Hotkey = m.Trigger;
        KeysBox.Text = m.Keys;
        IntervalBox.Value = m.IntervalMs;
        HoldBox.Value = m.HoldMs;
        RepeatSwitch.IsChecked = m.RepeatWhileHeld;
        SuppressSwitch.IsChecked = m.SuppressTrigger;
        _loading = false;
    }

    // ------------------------------------------------------------------
    // 全局开关 / 方案
    // ------------------------------------------------------------------
    private void EnableSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        bool on = EnableSwitch.IsChecked == true;
        _app.Settings.QuickMacroEnabled = on;
        _app.Quick.Enabled = on;
        _app.Quick.Scheme = _app.ActiveScheme;
        _app.SaveSettings();
        UpdateEnableLabel();
        _app.SetStatus(on ? "键盘宏已启用" : "键盘宏已停用");
    }

    private void SchemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        if (SchemeCombo.SelectedItem is QuickScheme scheme)
        {
            _app.SetActiveScheme(scheme.Id);
            RefreshList();
        }
    }

    private void NewScheme_Click(object sender, RoutedEventArgs e)
    {
        string? name = InputDialog.Ask(Window.GetWindow(this), "新建方案", "给这个方案起个名字：",
            $"方案 {_app.Schemes.Count + 1}");
        if (string.IsNullOrWhiteSpace(name)) return;

        var scheme = new QuickScheme { Name = name };
        _app.Schemes.Add(scheme);
        _app.SetActiveScheme(scheme.Id);
        _app.SaveSchemes();

        _loading = true;
        SchemeCombo.ItemsSource = null;
        SchemeCombo.ItemsSource = _app.Schemes;
        SchemeCombo.SelectedItem = scheme;
        _loading = false;
        RefreshList();
    }

    private void RenameScheme_Click(object sender, RoutedEventArgs e)
    {
        if (_app.ActiveScheme is not QuickScheme scheme) return;
        string? name = InputDialog.Ask(Window.GetWindow(this), "重命名方案", "新的方案名称：", scheme.Name);
        if (string.IsNullOrWhiteSpace(name)) return;

        scheme.Name = name;
        _app.SaveSchemes();
        _loading = true;
        SchemeCombo.ItemsSource = null;
        SchemeCombo.ItemsSource = _app.Schemes;
        SchemeCombo.SelectedItem = scheme;
        _loading = false;
    }

    private void DeleteScheme_Click(object sender, RoutedEventArgs e)
    {
        if (_app.ActiveScheme is not QuickScheme scheme) return;
        if (_app.Schemes.Count <= 1)
        {
            MessageBox.Show("至少保留一个方案。", "MacroForge", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var r = MessageBox.Show($"确定删除方案「{scheme.Name}」及其中的 {scheme.Macros.Count} 个宏？",
            "MacroForge", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        _app.Schemes.Remove(scheme);
        _app.Settings.ActiveSchemeId = _app.Schemes[0].Id;
        _app.Quick.Scheme = _app.ActiveScheme;
        _app.SaveSchemes();

        _loading = true;
        SchemeCombo.ItemsSource = null;
        SchemeCombo.ItemsSource = _app.Schemes;
        SchemeCombo.SelectedItem = _app.ActiveScheme;
        _loading = false;
        RefreshList();
    }

    // ------------------------------------------------------------------
    // 宏列表
    // ------------------------------------------------------------------
    private void MacroList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        LoadEditor();
    }

    private void AddMacro_Click(object sender, RoutedEventArgs e)
    {
        var scheme = _app.ActiveScheme;
        if (scheme is null) return;

        var macro = new QuickMacro
        {
            Name = $"宏 {scheme.Macros.Count + 1}",
            Trigger = NextFreeTrigger(scheme),
            Keys = "q a d a d",
            IntervalMs = 80,
            HoldMs = 35
        };
        scheme.Macros.Add(macro);
        _app.SaveSchemes();
        RefreshList(macro.Id);
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private static string NextFreeTrigger(QuickScheme scheme)
    {
        var used = new HashSet<string>(scheme.Macros.Select(m => m.Trigger), StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i <= 12; i++)
        {
            string key = "F" + i;
            if (!used.Contains(key)) return key;
        }
        return "";
    }

    private void ItemEnabled_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is QuickMacro m)
        {
            m.Enabled = (fe as System.Windows.Controls.Primitives.ToggleButton)?.IsChecked == true;
            _app.SaveSchemes();
        }
    }

    private void DeleteMacro_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not QuickMacro m) return;
        var scheme = _app.ActiveScheme;
        if (scheme is null) return;

        var r = MessageBox.Show($"确定删除宏「{m.Name}」？", "MacroForge", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        scheme.Macros.Remove(m);
        _app.SaveSchemes();
        RefreshList();
    }

    // ------------------------------------------------------------------
    // 编辑器
    // ------------------------------------------------------------------
    private void NameBox_LostFocus(object sender, RoutedEventArgs e) => CommitName();

    private void NameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitName();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void CommitName()
    {
        if (_loading || Selected is not QuickMacro m) return;
        string text = NameBox.Text.Trim();
        if (text.Length == 0) { NameBox.Text = m.Name; return; }
        if (text == m.Name) return;

        m.Name = text;
        _app.SaveSchemes();
        RefreshList(m.Id);
    }

    private void TriggerBox_HotkeyChanged(object sender, EventArgs e)
    {
        if (_loading || Selected is not QuickMacro m) return;
        m.Trigger = TriggerBox.Hotkey;
        _app.SaveSchemes();
        RefreshList(m.Id);
    }

    private void KeysBox_LostFocus(object sender, RoutedEventArgs e) => CommitKeys();

    private void KeysBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            CommitKeys();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void CommitKeys()
    {
        if (_loading || Selected is not QuickMacro m) return;
        string text = KeysBox.Text.Trim();
        if (text == m.Keys) return;
        m.Keys = text;
        _app.SaveSchemes();
        RefreshList(m.Id);
    }

    private void Number_Changed(object sender, EventArgs e)
    {
        if (_loading || Selected is not QuickMacro m) return;
        m.IntervalMs = (int)Math.Round(IntervalBox.Value);
        m.HoldMs = (int)Math.Round(HoldBox.Value);
        _app.SaveSchemes();
    }

    private void Flag_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || Selected is not QuickMacro m) return;
        m.RepeatWhileHeld = RepeatSwitch.IsChecked == true;
        m.SuppressTrigger = SuppressSwitch.IsChecked == true;
        _app.SaveSchemes();
    }

    // ------------------------------------------------------------------
    // 按键录入
    // ------------------------------------------------------------------
    private void CaptureKeys_Click(object sender, RoutedEventArgs e)
    {
        if (_capturing)
        {
            StopCapture();
            return;
        }
        if (Selected is null) return;

        _capturing = true;
        CaptureBtn.Content = "结束录入 (Esc)";
        CaptureBtn.Style = (Style)FindResource("Btn.Primary");
        _app.SetStatus("按键录入中：依次按下要加入序列的按键，Esc 结束");
        ArmCapture();
    }

    private void ArmCapture()
    {
        _app.CaptureCallback = combo =>
        {
            if (combo is null)
            {
                StopCapture();
                return;
            }
            AppendKey(combo);
            if (_capturing) ArmCapture();
        };
    }

    private void AppendKey(string combo)
    {
        string text = KeysBox.Text.Trim();
        KeysBox.Text = string.IsNullOrEmpty(text) ? combo : text + " " + combo;
        KeysBox.CaretIndex = KeysBox.Text.Length;
        if (Selected is QuickMacro m) m.Keys = KeysBox.Text;
        _app.SaveSchemes();
    }

    private void StopCapture()
    {
        _capturing = false;
        if (_app.CaptureCallback is not null) _app.CaptureCallback = null;
        CaptureBtn.Content = "录入按键";
        CaptureBtn.Style = (Style)FindResource("Btn.Small");
        if (Selected is QuickMacro m) RefreshList(m.Id);
        _app.SetStatus("按键录入结束");
    }

    // ------------------------------------------------------------------
    // IPage
    // ------------------------------------------------------------------
    public void OnEnter()
    {
        _loading = true;
        EnableSwitch.IsChecked = _app.Settings.QuickMacroEnabled;
        SchemeCombo.ItemsSource = null;
        SchemeCombo.ItemsSource = _app.Schemes;
        SchemeCombo.SelectedItem = _app.ActiveScheme;
        _loading = false;
        UpdateEnableLabel();
        RefreshList();
    }

    public void OnLeave()
    {
        if (_capturing) StopCapture();
    }

    public void RefreshState()
    {
        UpdateEnableLabel();
    }
}
