using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class App : Application
{
    private readonly WindowsStartupService _startupService = new();
    private SingleInstanceCoordinator? _singleInstance;
    private TrayIconService? _tray;
    private GlobalHotkeyService? _hotkey;
    private AppServices? _services;
    private MainWindow? _mainWindow;
    private QuickThoughtWindow? _quickWindow;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            base.OnFrameworkInitializationCompleted();
            return;
        }

        _singleInstance = SingleInstanceCoordinator.Acquire();
        if (!_singleInstance.IsPrimary)
        {
            _singleInstance.Dispose();
            Environment.Exit(0);
            return;
        }

        _services = new AppServices(new SettingsStore());
        _services.SettingsChanged += (_, settings) =>
        {
            _startupService.SetEnabled(settings.StartWithWindows);
            RegisterHotkey();
            _mainWindow?.RefreshSettings();
        };

        _mainWindow = new MainWindow(_services);
        desktop.MainWindow = _mainWindow;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        desktop.Exit += (_, _) =>
        {
            _quickWindow?.Close();
            _tray?.Dispose();
            _hotkey?.Dispose();
            _singleInstance?.Dispose();
        };

        _singleInstance.ActivationRequested += () =>
            Dispatcher.UIThread.Post(ShowMainWindow);
        _tray = new TrayIconService(
            ShowMainWindow,
            ShowQuickThought,
            () =>
            {
                _mainWindow?.AllowClose();
                desktop.Shutdown();
            });
        RegisterHotkey();

        var startupLaunch = Environment.GetCommandLineArgs()
            .Skip(1)
            .Contains("--startup", StringComparer.OrdinalIgnoreCase);
        var hideOnFirstOpen = startupLaunch;
        desktop.MainWindow.Opened += (_, _) =>
        {
            if (hideOnFirstOpen)
            {
                hideOnFirstOpen = false;
                _mainWindow.Hide();
            }
        };

        base.OnFrameworkInitializationCompleted();
    }

    internal void ShowMainWindow()
    {
        if (_mainWindow is null)
        {
            return;
        }
        if (!_mainWindow.IsVisible)
        {
            _mainWindow.Show();
        }
        if (_mainWindow.WindowState == Avalonia.Controls.WindowState.Minimized)
        {
            _mainWindow.WindowState = Avalonia.Controls.WindowState.Normal;
        }
        _mainWindow.Activate();
    }

    internal void ShowQuickThought()
    {
        Dispatcher.UIThread.Post(async () =>
        {
            if (_services is null)
            {
                return;
            }
            if (string.IsNullOrWhiteSpace(_services.Settings.VaultPath))
            {
                ShowMainWindow();
                _mainWindow?.ShowSetup();
                return;
            }
            if (_quickWindow is { IsVisible: true })
            {
                _quickWindow.Activate();
                await _quickWindow.FocusEditorAsync();
                return;
            }
            _quickWindow = new QuickThoughtWindow(_services);
            _quickWindow.Saved += (_, _) =>
                _ = _mainWindow?.RefreshTodayFromQuickCaptureAsync();
            _quickWindow.Closed += (_, _) => _quickWindow = null;
            _quickWindow.Show();
            await _quickWindow.FocusEditorAsync();
        });
    }

    internal async Task OpenSettingsAsync()
    {
        if (_services is null || _mainWindow is null)
        {
            return;
        }
        var window = new SettingsWindow(_services);
        await window.ShowDialog(_mainWindow);
        _mainWindow.RefreshSettings();
    }

    private void RegisterHotkey()
    {
        _hotkey?.Dispose();
        _hotkey = null;
        if (_services is null)
        {
            return;
        }
        try
        {
            var gesture = HotkeyGesture.Parse(_services.Settings.QuickCaptureHotkey);
            _hotkey = new GlobalHotkeyService(gesture, () =>
                Dispatcher.UIThread.Post(ShowQuickThought));
            var error = _hotkey.Start();
            if (!string.IsNullOrWhiteSpace(error))
            {
                _mainWindow?.ReportError(error);
            }
        }
        catch (Exception exception)
        {
            _mainWindow?.ReportError(exception.Message);
        }
    }
}
