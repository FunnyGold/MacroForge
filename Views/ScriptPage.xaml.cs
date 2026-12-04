using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MacroForge.Core;
using Microsoft.Win32;

namespace MacroForge.Views;

public partial class ScriptPage : UserControl, IPage
{
    private readonly AppServices _app;
    private readonly DispatcherTimer _tick;
    private bool _loading;

    public ScriptPage(AppServices app)
    {
        _app = app;
        InitializeComponent();

        RefreshMacroList();

        _tick = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background,
            (_, _) => UpdateRunState(), Dispatcher);
        _tick.Start();

        _app.Player.StateChanged += () => Dispatcher.BeginInvoke(new Action(UpdateRunState));
        UpdateRunState();
    }

    private Macro? Selected => MacroList.SelectedItem as Macro;

    // ------------------------------------------------------------------
    // 列表
    // ------------------------------------------------------------------
    private void RefreshMacroList(string? selectId = null)
    {
        string filter = (SearchBox.Text ?? "").Trim();
        var list = _app.Macros
            .Where(m => filter.Length == 0
                        || m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
                        || (m.Description ?? "").Contains(filter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        string? selId = selectId ?? Selected?.Id;
        MacroList.ItemsSource = null;
        MacroList.ItemsSource = list;
        if (list.Count > 0)
        {
            int idx = selId is null ? 0 : list.FindIndex(m => m.Id == selId);
            MacroList.SelectedIndex = idx < 0 ? 0 : idx;
        }

        LoadEditor();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        RefreshMacroList();
    }

    private void MacroList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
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
        LoopBox.Value = m.LoopCount;
        LoopDelayBox.Value = m.LoopDelayMs;
        SpeedBox.Value = Math.Clamp(m.SpeedPercent, 10, 500);
        _loading = false;

        RefreshSteps();
    }

    private void RefreshSteps()
    {
        var m = Selected;
        StepList.ItemsSource = null;
        if (m is not null) StepList.ItemsSource = m.Steps;
        StepsEmptyHint.Visibility = m is null || m.Steps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateMeta();
    }

    private void UpdateMeta()
    {
        var m = Selected;
        if (m is null) return;
        string loop = m.LoopCount <= 0 ? "无限循环" : $"循环 {m.LoopCount} 次";
        MetaText.Text = $"{m.Steps.Count} 个步骤 · {loop} · {m.SpeedPercent}% 速度 · 更新于 {m.Updated:MM-dd HH:mm}";
    }

    private void Touch(Macro m, bool refreshList = false)
    {
        m.Updated = DateTime.Now;
        _app.SaveMacros();
        UpdateMeta();
        if (refreshList)
        {
            string id = m.Id;
            RefreshMacroList(id);
        }
    }

    // ------------------------------------------------------------------
    // 宏增删改
    // ------------------------------------------------------------------
    private void AddMacro_Click(object sender, RoutedEventArgs e)
    {
        var macro = new Macro
        {
            Name = $"新宏 {_app.Macros.Count + 1}",
            LoopCount = 1,
            SpeedPercent = 100,
            Steps = new List<MacroStep>
            {
                new() { Kind = StepKind.Delay, DelayMs = 300 },
                new() { Kind = StepKind.Key, Keys = "A", HoldMs = 40 }
            }
        };
        _app.Macros.Insert(0, macro);
        _app.SaveMacros();
        SearchBox.Text = "";
        RefreshMacroList(macro.Id);
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private void DeleteMacro_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not Macro m) return;
        var r = MessageBox.Show($"确定删除宏「{m.Name}」？", "MacroForge",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        _app.Macros.Remove(m);
        _app.SaveMacros();
        RefreshMacroList();
    }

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
        if (_loading || Selected is not Macro m) return;
        string text = NameBox.Text.Trim();
        if (text.Length == 0) { NameBox.Text = m.Name; return; }
        if (text == m.Name) return;

        m.Name = text;
        _app.SaveMacros();
        string id = m.Id;
        RefreshMacroList(id);
    }

    private void MacroSetting_Changed(object sender, EventArgs e)
    {
        if (_loading || Selected is not Macro m) return;
        m.LoopCount = (int)Math.Round(LoopBox.Value);
        m.LoopDelayMs = (int)Math.Round(LoopDelayBox.Value);
        m.SpeedPercent = (int)Math.Round(SpeedBox.Value);
        m.Updated = DateTime.Now;
        _app.SaveMacros();
        UpdateMeta();
    }

    // ------------------------------------------------------------------
    // 步骤
    // ------------------------------------------------------------------
    private void AddStep_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not Macro m) return;
        var dlg = new StepDialog(_app, null, "添加步骤") { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() != true) return;

        m.Steps.Add(dlg.Result);
        Touch(m);
        RefreshSteps();
        EditorScroll.ScrollToEnd();
    }

    private void StepEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is MacroStep step) EditStep(step);
    }

    private void StepRow_Click(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && sender is FrameworkElement fe && fe.DataContext is MacroStep step)
        {
            EditStep(step);
            e.Handled = true;
        }
    }

    private void EditStep(MacroStep step)
    {
        if (Selected is not Macro m) return;
        int index = m.Steps.IndexOf(step);
        if (index < 0) return;

        var dlg = new StepDialog(_app, step, "编辑步骤") { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() != true) return;

        m.Steps[index] = dlg.Result;
        Touch(m);
        RefreshSteps();
    }

    private void StepUp_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not Macro m) return;
        if (sender is not FrameworkElement fe || fe.Tag is not MacroStep step) return;
        int i = m.Steps.IndexOf(step);
        if (i <= 0) return;

        (m.Steps[i - 1], m.Steps[i]) = (m.Steps[i], m.Steps[i - 1]);
        Touch(m);
        RefreshSteps();
        MacroList.Focus();
    }

    private void StepDown_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not Macro m) return;
        if (sender is not FrameworkElement fe || fe.Tag is not MacroStep step) return;
        int i = m.Steps.IndexOf(step);
        if (i < 0 || i >= m.Steps.Count - 1) return;

        (m.Steps[i + 1], m.Steps[i]) = (m.Steps[i], m.Steps[i + 1]);
        Touch(m);
        RefreshSteps();
        MacroList.Focus();
    }

    private void StepDelete_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not Macro m) return;
        if (sender is not FrameworkElement fe || fe.Tag is not MacroStep step) return;

        m.Steps.Remove(step);
        Touch(m);
        RefreshSteps();
    }

    // ------------------------------------------------------------------
    // 运行
    // ------------------------------------------------------------------
    private void RunBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Player.IsRunning)
        {
            _app.Player.Stop();
            UpdateRunState();
            return;
        }

        if (Selected is not Macro m) return;
        if (m.Steps.Count == 0)
        {
            _app.SetStatus("这个宏还没有步骤");
            return;
        }

        if (_app.Player.PlayMacro(m, m.LoopCount, m.SpeedPercent))
        {
            _app.SetStatus($"开始运行宏：{m.Name}");
        }
        UpdateRunState();
    }

    private void StopBtn_Click(object sender, RoutedEventArgs e)
    {
        _app.Player.Stop();
        UpdateRunState();
    }

    private void UpdateRunState()
    {
        bool running = _app.Player.IsRunning;
        RunBtn.Content = running ? "■ 停止运行" : "▶ 运行宏";
        RunBtn.Background = (Brush)FindResource(running ? "B.DangerGrad" : "B.AccentGrad");
        RunBtn.BorderBrush = (Brush)FindResource(running ? "B.Danger" : "B.Accent");
        RunProgress.Value = running ? _app.Player.Progress : 0;
        RunStatus.Text = running
            ? _app.Player.Status
            : string.IsNullOrEmpty(_app.Player.Status) ? "就绪" : _app.Player.Status;
    }

    // ------------------------------------------------------------------
    // 导入导出
    // ------------------------------------------------------------------
    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "导入宏",
            Filter = "宏文件 (*.json)|*.json|所有文件 (*.*)|*.*"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            string json = File.ReadAllText(dlg.FileName);
            var imported = new List<Macro>();
            if (json.TrimStart().StartsWith("["))
            {
                var list = Storage.Import<List<Macro>>(dlg.FileName);
                if (list is not null) imported.AddRange(list);
            }
            else
            {
                var one = Storage.Import<Macro>(dlg.FileName);
                if (one is not null) imported.Add(one);
            }

            if (imported.Count == 0)
            {
                MessageBox.Show("没有找到可导入的宏。", "MacroForge", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            foreach (var m in imported)
            {
                m.Id = Guid.NewGuid().ToString("N");
                m.Updated = DateTime.Now;
                _app.Macros.Insert(0, m);
            }
            _app.SaveMacros();
            RefreshMacroList(imported[0].Id);
            _app.SetStatus($"已导入 {imported.Count} 个宏");
        }
        catch (Exception ex)
        {
            MessageBox.Show("导入失败：" + ex.Message, "MacroForge", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not Macro m) return;
        var dlg = new SaveFileDialog
        {
            Title = "导出宏",
            Filter = "宏文件 (*.json)|*.json",
            FileName = Sanitize(m.Name) + ".json"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            Storage.Export(dlg.FileName, m);
            _app.SetStatus("已导出：" + dlg.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show("导出失败：" + ex.Message, "MacroForge", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    // ------------------------------------------------------------------
    // IPage
    // ------------------------------------------------------------------
    public void OnEnter()
    {
        string? pending = _app.PendingMacroId;
        _app.PendingMacroId = null;
        RefreshMacroList(pending);
        UpdateRunState();
    }

    public void OnLeave()
    {
    }

    public void RefreshState()
    {
        UpdateRunState();
    }
}
