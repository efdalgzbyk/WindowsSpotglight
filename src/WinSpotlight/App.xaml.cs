using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using WinSpotlight.Helpers;
using WinSpotlight.Models;
using WinSpotlight.Services;
using WinSpotlight.ViewModels;
using WinSpotlight.Views;

namespace WinSpotlight;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\WinSpotlight_SingleInstance_Mutex";

    private Mutex? _instanceMutex;
    private SettingsService? _settingsService;
    private GlobalHotkeyService? _hotkeyService;
    private TrayIconService? _trayIconService;
    private IconExtractorService? _iconExtractor;
    private AppIndexerService? _appIndexer;
    private FileIndexerService? _fileIndexer;
    private ClipboardHistoryService? _clipboardHistory;
    private WindowSwitcherService? _windowSwitcher;
    private CurrencyService? _currencyService;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private SettingsWindow? _settingsWindow;
    private CancellationTokenSource? _lifecycleCts;
    private IntPtr _mainWindowHandle;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instanceMutex = new Mutex(initiallyOwned: true, name: SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _lifecycleCts = new CancellationTokenSource();

        // 1. Settings & Theme
        _settingsService = new SettingsService();
        ThemeService.ApplyToResources(Resources, _settingsService.Current);

        // 2. Core v2 Services
        _iconExtractor = new IconExtractorService();
        var usageTracker = new UsageTrackerService();
        _currencyService = new CurrencyService(_settingsService);
        _clipboardHistory = new ClipboardHistoryService(_settingsService);
        _windowSwitcher = new WindowSwitcherService(_iconExtractor, _settingsService);
        var terminalService = new TerminalService();

        _appIndexer = new AppIndexerService(_iconExtractor, _settingsService);
        _fileIndexer = new FileIndexerService(_settingsService);
        var calculator = new CalculatorService(_currencyService);
        var systemCommands = new SystemCommandService(OpenSettingsWindow);
        var webSearch = new WebSearchService(_settingsService);

        var orchestrator = new SearchOrchestratorService(
            _appIndexer,
            _fileIndexer,
            calculator,
            systemCommands,
            webSearch,
            _clipboardHistory,
            _windowSwitcher,
            terminalService,
            usageTracker,
            _iconExtractor,
            _settingsService);

        _mainViewModel = new MainViewModel(orchestrator, _iconExtractor, _settingsService);
        _mainViewModel.RequestOpenSettings += (_, _) => OpenSettingsWindow();

        _mainWindow = new MainWindow(_mainViewModel);
        MainWindow = _mainWindow;

        // 3. Pre-create hidden HWND so global hotkey & clipboard listener work immediately
        _mainWindowHandle = new WindowInteropHelper(_mainWindow).EnsureHandle();
        _windowSwitcher.SetSelfWindowHandle(_mainWindowHandle);
        _clipboardHistory.Attach(_mainWindowHandle);

        _hotkeyService = new GlobalHotkeyService();
        _hotkeyService.HotkeyPressed += (_, _) => _mainWindow.ToggleSpotlight();
        bool registered = RegisterConfiguredHotkey(_settingsService.Current);

        _trayIconService = new TrayIconService(_settingsService.Current.HotkeyDisplay);
        _trayIconService.OpenRequested += (_, _) => _mainWindow.ShowSpotlight();
        _trayIconService.SettingsRequested += (_, _) => OpenSettingsWindow();
        _trayIconService.ReindexRequested += (_, _) => _ = ReindexAllAsync(showNotification: true);
        _trayIconService.ExitRequested += (_, _) => ExitApplication();

        if (!registered)
        {
            _trayIconService.ShowBalloonTip(
                "WinSpotlight",
                $"{_settingsService.Current.HotkeyDisplay} is in use by another app. Open Settings from the tray icon to choose another shortcut.");
        }

        // 4. Kick off non-blocking background indexing & currency rate check
        _ = ReindexAllAsync(showNotification: false);
        _ = _currencyService.RefreshRatesAsync(_lifecycleCts.Token);
    }

    private bool RegisterConfiguredHotkey(AppSettings settings)
    {
        if (_hotkeyService is null || _mainWindowHandle == IntPtr.Zero)
        {
            return false;
        }

        return _hotkeyService.Register(
            _mainWindowHandle,
            settings.HotkeyModifiers | NativeMethods.MOD_NOREPEAT,
            settings.HotkeyVirtualKey);
    }

    private void OpenSettingsWindow()
    {
        if (_settingsService is null || _clipboardHistory is null)
        {
            return;
        }

        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        var vm = new SettingsViewModel(
            _settingsService,
            _clipboardHistory,
            () => _ = ReindexAllAsync(showNotification: true));

        _settingsWindow = new SettingsWindow(vm, ApplyUpdatedSettings);
        // Release SettingsWindow completely when closed so it consumes 0 RAM while idle
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ApplyUpdatedSettings(AppSettings updated)
    {
        if (_settingsService is null)
        {
            return;
        }

        AppSettings previous = _settingsService.Current;
        bool needReindex = previous.IndexUwpApps != updated.IndexUwpApps ||
                           !previous.CustomFolders.SequenceEqual(updated.CustomFolders, StringComparer.OrdinalIgnoreCase);
        bool hotkeyChanged = previous.HotkeyModifiers != updated.HotkeyModifiers ||
                             previous.HotkeyVirtualKey != updated.HotkeyVirtualKey;

        _settingsService.Update(updated);
        ThemeService.ApplyToResources(Resources, updated);
        _mainViewModel?.NotifyAppearancePropertiesChanged();
        _mainWindow?.ApplyBackdropAndShape();
        _trayIconService?.UpdateHotkeyLabel(updated.HotkeyDisplay);

        if (hotkeyChanged)
        {
            bool ok = RegisterConfiguredHotkey(updated);
            if (!ok)
            {
                _trayIconService?.ShowBalloonTip(
                    "WinSpotlight",
                    $"Could not register {updated.HotkeyDisplay}. Try another shortcut in Settings.");
            }
        }

        if (needReindex)
        {
            _ = ReindexAllAsync(showNotification: false);
        }
    }

    private async Task ReindexAllAsync(bool showNotification)
    {
        if (_appIndexer is null || _fileIndexer is null || _lifecycleCts is null)
        {
            return;
        }

        CancellationToken token = _lifecycleCts.Token;
        try
        {
            await Task.WhenAll(
                _appIndexer.IndexAsync(token),
                _fileIndexer.StartAsync(token));

            await Dispatcher.InvokeAsync(() => _mainViewModel?.RefreshCurrentQuery());

            if (showNotification)
            {
                _trayIconService?.ShowBalloonTip(
                    "WinSpotlight",
                    $"Indexed {_appIndexer.IndexedCount} apps and {_fileIndexer.IndexedCount:N0} files.");
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down
        }
    }

    private void ExitApplication()
    {
        _settingsWindow?.Close();
        _mainWindow?.AllowExit();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _lifecycleCts?.Cancel();
            _lifecycleCts?.Dispose();
        }
        catch
        {
            // Ignore
        }

        _clipboardHistory?.Dispose();
        _hotkeyService?.Dispose();
        _trayIconService?.Dispose();
        _fileIndexer?.Dispose();

        if (_instanceMutex is not null)
        {
            try
            {
                _instanceMutex.ReleaseMutex();
            }
            catch
            {
                // Ignore
            }

            _instanceMutex.Dispose();
        }

        base.OnExit(e);
    }
}
