using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Muvy.App.Services;
using Muvy.App.ViewModels;
using Muvy.Core.Models;

namespace Muvy.App;

public partial class App : Application
{
    public static bool IsExiting { get; private set; }

    public static void RequestExit()
    {
        IsExiting = true;
        Current?.Shutdown();
    }

    private Mutex? _mutex;
    private AppServices? _services;
    private MainViewModel? _viewModel;
    private bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _mutex = new Mutex(true, "Muvy-SingleInstance-9E2B4C", out _ownsMutex);
        if (!_ownsMutex)
        {
            ActivateExisting();
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherException;
        AnimationService.RegisterToggleAnimations();
        AppDomain.CurrentDomain.UnhandledException += OnUnhandled;
        TaskScheduler.UnobservedTaskException += (_, args) => args.SetObserved();

        try
        {
            _services = AppServices.Create();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Muvy could not start.\n\n" + ex.Message, "Muvy", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        _viewModel = new MainViewModel(_services);
        var window = new MainWindow(_services, _viewModel);
        MainWindow = window;
        _services.Dialogs.Owner = window;
        window.Show();

        if (e.Args.Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase)))
            window.HideToTray();

        window.AttachIntegration();
        _services.ApplySettingsToShell();

        _ = InitializeLibraryAsync(_services, _viewModel);
    }

    private static async Task InitializeLibraryAsync(AppServices services, MainViewModel viewModel)
    {
        try
        {
            await services.Library.LoadAsync();
            viewModel.RefreshSidebarPlaylists();
            viewModel.CurrentPage?.Refresh();
            if (services.Settings.RescanOnStartup && services.Library.MusicFolders.Count > 0)
                await services.Library.ScanFoldersAsync();
            if (services.Settings.GlobalHotkeysEnabled)
                services.Hotkeys.RegisterAll();
        }
        catch (Exception ex)
        {
            viewModel.Dialogs.Message("Library could not load", ex.Message);
        }
    }

    private void OnDispatcherException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            var log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Muvy", "muvy-error.log");
            Directory.CreateDirectory(Path.GetDirectoryName(log)!);
            File.AppendAllText(log, $"[{DateTime.Now:u}] {e.Exception}\n\n");
        }
        catch { }
        MessageBox.Show("Muvy hit an unexpected problem.\n\n" + e.Exception.Message, "Muvy", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }

    private void OnUnhandled(object sender, UnhandledExceptionEventArgs e)
    {
        try
        {
            var log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Muvy", "muvy-error.log");
            Directory.CreateDirectory(Path.GetDirectoryName(log)!);
            File.AppendAllText(log, $"[{DateTime.Now:u}] {e.ExceptionObject}\n\n");
        }
        catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        IsExiting = true;
        try { _viewModel?.Shutdown(); } catch { }
        try { _services?.Dispose(); } catch { }
        try { if (_ownsMutex) _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string windowName);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    private static void ActivateExisting()
    {
        var handle = FindWindow(null, "Muvy");
        if (handle == IntPtr.Zero) return;
        ShowWindow(handle, 9);
        SetForegroundWindow(handle);
    }
}

public static class WindowExtensions
{
    public static void ShowFromTray(this Window window)
    {
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
        window.Topmost = true;
        window.Topmost = false;
        window.Focus();
    }

    public static void HideToTray(this Window window) => window.Hide();
}
