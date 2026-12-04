using System;
using System.Windows;
using System.Windows.Threading;
using MacroForge.Core;

namespace MacroForge;

public partial class App : Application
{
    public static new App Current => (App)Application.Current;

    public AppServices Services { get; private set; } = null!;

    public bool Exiting { get; private set; }

    private System.Threading.Mutex? _single;
    private bool _ownsSingle;

    public void ExitApp()
    {
        Exiting = true;
        Shutdown();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 只允许一个实例：两个实例会各装一套键鼠钩子与热键，导致点一次变成点两次。
        // 自动更新时新进程会在旧进程还没退出的瞬间启动，所以这里最多等 3 秒。
        _single = new System.Threading.Mutex(false, @"Local\MacroForge.SingleInstance");
        bool owned = false;
        for (int i = 0; i < 30 && !owned; i++)
        {
            try
            {
                owned = _single.WaitOne(100);
            }
            catch (System.Threading.AbandonedMutexException)
            {
                owned = true;
            }
            if (!owned) System.Threading.Thread.Sleep(60);
        }

        if (!owned)
        {
            MessageBox.Show(
                "MacroForge 已经在运行了。\n\n请从任务栏或右下角托盘图标打开它。\n" +
                "（同时开两个实例会让键鼠钩子和热键互相冲突）",
                "MacroForge", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }
        _ownsSingle = true;

        DispatcherUnhandledException += OnUnhandled;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Write("未处理异常：" + args.ExceptionObject);
        };

        Native.TimeBeginPeriod(1);
        Services = AppServices.Create(AppContext.BaseDirectory, Dispatcher);

        var window = new MainWindow(Services);
        MainWindow = window;
        new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();

        Services.Status += msg =>
        {
            try
            {
                window.SetStatus(msg);
            }
            catch { /* ignore */ }
        };

        Services.Start();

        UpdateService.DataDir = Services.Storage.DataDir;
        UpdateService.CleanupLeftovers();

        if (!Services.Settings.StartMinimized)
        {
            window.Show();
        }
        else
        {
            window.HideToTray();
        }

        if (Services.Settings.AutoCheckUpdate)
        {
            _ = UpdateService.StartupCheckAsync(msg => Dispatcher.BeginInvoke(new Action(() =>
            {
                try { window.SetStatus(msg); } catch { }
            })));
        }
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Write("界面异常：" + e.Exception);
        MessageBox.Show("程序遇到一个错误：\n" + e.Exception.Message,
            "MacroForge", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            Services?.Dispose();
        }
        catch { /* ignore */ }
        Native.TimeEndPeriod(1);
        try
        {
            if (_ownsSingle) _single?.ReleaseMutex();
        }
        catch { /* ignore */ }
        _single?.Dispose();
        base.OnExit(e);
    }
}
