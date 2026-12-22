using System;
using System.IO;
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
    private ThemeManagerService? _themeManager;
    private ThemeImageLoaderService? _themeImageLoader;
    private ProtocolHandlerService? _protocolHandler;
    private MemoryOptimizerService? _memoryOptimizer;
    private GlobalHotkeyService? _hotkeyService;
    private TrayIconService? _trayIconService;
    private IconExtractorService? _iconExtractor;
    private AppIndexerService? _appIndexer;
    private FileIndexerService? _fileIndexer;
    private BookmarkIndexerService? _bookmarkIndexer;
    private PinnedItemsService? _pinnedItems;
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

        string? startupArg = e.Args.Length > 0 ? e.Args[0] : null;
        bool isAutoStart = e.Args.Any(a => a.Equals(StartupService.StartupArgument, StringComparison.OrdinalIgnoreCase));
        bool isUninstallRequest = string.Equals(startupArg, UninstallerService.UninstallArg, StringComparison.OrdinalIgnoreCase);

        _instanceMutex = new Mutex(initiallyOwned: true, name: SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            // Forward --uninstall, winspotlight:// URI, or .wstheme file path to the running primary instance
            if (!string.IsNullOrWhiteSpace(startupArg) && !isAutoStart)
            {
                ProtocolHandlerService.TryForwardToRunningInstance(startupArg);
            }

            Shutdown();
            return;
        }

        // Cold-start uninstall directly from Windows Settings -> Apps -> Installed Apps -> Uninstall
        if (isUninstallRequest)
        {
            RunStandaloneUninstallAndExit();
            return;
        }

        _lifecycleCts = new CancellationTokenSource();

        // 1. Settings, Theme Engine, Protocol & Windows Installed Apps Registration
        _settingsService = new SettingsService();
        _themeManager = new ThemeManagerService();
        _themeImageLoader = new ThemeImageLoaderService();

        ThemeService.ApplyToResources(Resources, _settingsService.Current.ActiveTheme);
        ProtocolHandlerService.EnsureProtocolRegistered();
        UninstallerService.EnsureWindowsAppsEntryRegistered();

        // 2. Core Services + v3.0 Memory Optimizer
        _iconExtractor = new IconExtractorService();
        _memoryOptimizer = new MemoryOptimizerService(_iconExtractor);
        var usageTracker = new UsageTrackerService();
        _currencyService = new CurrencyService(_settingsService);
        _clipboardHistory = new ClipboardHistoryService(_settingsService);
        _windowSwitcher = new WindowSwitcherService(_iconExtractor, _settingsService);
        var terminalService = new TerminalService();

        _appIndexer = new AppIndexerService(_iconExtractor, _settingsService);
        _fileIndexer = new FileIndexerService(_settingsService);
        _bookmarkIndexer = new BookmarkIndexerService(_settingsService);
        _pinnedItems = new PinnedItemsService();
        var quickPreview = new QuickPreviewService();
        var calculator = new CalculatorService(_currencyService);
        var systemCommands = new SystemCommandService(OpenSettingsWindow, StartUninstallFlow);
        var webSearch = new WebSearchService(_settingsService);

        var orchestrator = new SearchOrchestratorService(
            _appIndexer,
            _fileIndexer,
            _bookmarkIndexer,
            _pinnedItems,
            calculator,
            systemCommands,
            webSearch,
            _clipboardHistory,
            _windowSwitcher,
            terminalService,
            usageTracker,
            _iconExtractor,
            _settingsService);

        _mainViewModel = new MainViewModel(orchestrator, _iconExtractor, quickPreview, _settingsService, _themeImageLoader);
        _mainViewModel.RequestOpenSettings += (_, _) => OpenSettingsWindow();

        _mainWindow = new MainWindow(_mainViewModel);
        _mainWindow.SpotlightOpened += (_, _) => _memoryOptimizer.CancelPendingTrim();
        _mainWindow.SpotlightClosed += (_, _) => _memoryOptimizer.ScheduleIdleTrim();
        MainWindow = _mainWindow;

        // 3. Pre-create hidden HWND for instant hotkey & clipboard listener
        _mainWindowHandle = new WindowInteropHelper(_mainWindow).EnsureHandle();
        _windowSwitcher.SetSelfWindowHandle(_mainWindowHandle);
        _clipboardHistory.Attach(_mainWindowHandle);

        _hotkeyService = new GlobalHotkeyService();
        _hotkeyService.HotkeyPressed += (_, _) => _mainWindow.ToggleSpotlight();
        bool registered = RegisterConfiguredHotkey(_settingsService.Current);

        _trayIconService = new TrayIconService(
            _settingsService.Current.HotkeyDisplay,
            _settingsService.Current.StartWithWindows);
        _trayIconService.OpenRequested += (_, _) => _mainWindow.ShowSpotlight();
        _trayIconService.SettingsRequested += (_, _) => OpenSettingsWindow();
        _trayIconService.StartWithWindowsToggled += (_, enabled) => ToggleStartWithWindowsFromTray(enabled);
        _trayIconService.ReindexRequested += (_, _) => _ = ReindexAllAsync(showNotification: true);
        _trayIconService.ExitRequested += (_, _) => ExitApplication();

        if (!registered)
        {
            if (isAutoStart)
            {
                _ = RetryHotkeyRegistrationOnBootAsync(_lifecycleCts.Token);
            }
            else
            {
                _trayIconService.ShowBalloonTip(
                    "WinSpotlight",
                    $"{_settingsService.Current.HotkeyDisplay} is in use by another app. Open Settings from the tray icon to choose another shortcut.");
            }
        }

        // 4. Start Named Pipe IPC server for winspotlight:// installs & --uninstall requests
        _protocolHandler = new ProtocolHandlerService();
        _protocolHandler.IncomingPayloadReceived += (_, payload) =>
        {
            Dispatcher.BeginInvoke(() => HandleIncomingPayload(payload));
        };
        _protocolHandler.StartListening();

        // 5. Load active theme background image, background indexes, and currency rates
        _ = _themeImageLoader.LoadActiveImageAsync(_settingsService.Current.ActiveTheme.Surface.BackgroundImage);
        _ = ReindexAllAsync(showNotification: false);
        _ = _currencyService.RefreshRatesAsync(_lifecycleCts.Token);

        // 6. Process cold-start winspotlight:// URI or double-clicked .wstheme file
        if (!string.IsNullOrWhiteSpace(startupArg) && !isAutoStart)
        {
            Dispatcher.BeginInvoke(() => HandleIncomingPayload(startupArg));
        }
    }

    private async Task RetryHotkeyRegistrationOnBootAsync(CancellationToken cancellationToken)
    {
        int[] delaysMs = [2_000, 4_000];
        foreach (int delayMs in delaysMs)
        {
            try
            {
                await Task.Delay(delayMs, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            bool ok = await Dispatcher.InvokeAsync(() =>
                _settingsService is not null && RegisterConfiguredHotkey(_settingsService.Current));

            if (ok)
            {
                return;
            }
        }

        await Dispatcher.InvokeAsync(() =>
        {
            if (_settingsService is not null)
            {
                _trayIconService?.ShowBalloonTip(
                    "WinSpotlight",
                    $"{_settingsService.Current.HotkeyDisplay} is in use by another app. Open Settings from the tray icon to choose another shortcut.");
            }
        });
    }

    private void ToggleStartWithWindowsFromTray(bool enabled)
    {
        if (_settingsService is null)
        {
            return;
        }

        _settingsService.SetStartWithWindows(enabled);
        _trayIconService?.UpdateStartWithWindows(_settingsService.Current.StartWithWindows);
    }

    private void RunStandaloneUninstallAndExit()
    {
        var dialog = new UninstallDialog();
        if (dialog.ShowDialog() == true)
        {
            UninstallerService.PerformUninstall(dialog.RemoveUserData, dialog.RemoveExecutable);
        }

        Shutdown();
    }

    private void StartUninstallFlow()
    {
        _mainWindow?.HideSpotlight();
        _settingsWindow?.Close();

        var dialog = new UninstallDialog();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        bool removeData = dialog.RemoveUserData;
        bool removeExe = dialog.RemoveExecutable;

        // Release OS hooks, tray icon, and file watchers cleanly before deleting files/executable
        _lifecycleCts?.Cancel();
        _protocolHandler?.Dispose();
        _clipboardHistory?.Dispose();
        _hotkeyService?.Dispose();
        _trayIconService?.Dispose();
        _fileIndexer?.Dispose();
        _memoryOptimizer?.Dispose();

        UninstallerService.PerformUninstall(removeData, removeExe);

        _mainWindow?.AllowExit();
        Shutdown();
    }

    private void HandleIncomingPayload(string payload)
    {
        if (string.Equals(payload, UninstallerService.UninstallArg, StringComparison.OrdinalIgnoreCase))
        {
            StartUninstallFlow();
            return;
        }

        if (_themeManager is null || _settingsService is null)
        {
            return;
        }

        SpotlightTheme? incoming = null;
        string sourceDesc;

        if (payload.StartsWith("winspotlight://", StringComparison.OrdinalIgnoreCase))
        {
            incoming = _themeManager.TryParseProtocolUri(payload);
            sourceDesc = "Received via winspotlight:// Web Theme Studio link";
        }
        else if (File.Exists(payload) &&
                 (payload.EndsWith(".wstheme", StringComparison.OrdinalIgnoreCase) ||
                  payload.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
        {
            incoming = _themeManager.TryLoadFromFile(payload);
            sourceDesc = $"Importing local file: {Path.GetFileName(payload)}";
        }
        else
        {
            return;
        }

        if (incoming is null)
        {
            _trayIconService?.ShowBalloonTip("WinSpotlight", "Invalid or unsupported .wstheme payload.");
            return;
        }

        var dialog = new ThemeInstallDialog(incoming, sourceDesc);
        bool? confirmed = dialog.ShowDialog();
        if (confirmed == true)
        {
            SpotlightTheme saved = _themeManager.SaveUserTheme(incoming);
            AppSettings updated = _settingsService.Current.Clone();
            updated.ActiveThemeId = saved.Id;
            updated.ActiveTheme = saved;
            ApplyUpdatedSettings(updated);

            _trayIconService?.ShowBalloonTip("WinSpotlight Theme Installed", $"Applied '{saved.Name}'!");
            _mainWindow?.ShowSpotlight();
        }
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
        if (_settingsService is null || _themeManager is null || _themeImageLoader is null ||
            _clipboardHistory is null || _pinnedItems is null || _memoryOptimizer is null)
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
            _themeManager,
            _themeImageLoader,
            _clipboardHistory,
            _pinnedItems,
            _memoryOptimizer,
            () => _ = ReindexAllAsync(showNotification: true),
            StartUninstallFlow);

        _settingsWindow = new SettingsWindow(vm, ApplyUpdatedSettings);
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            // Reclaim Settings visual tree memory promptly after close
            _memoryOptimizer?.ScheduleIdleTrim();
        };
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
                           previous.IndexBrowserBookmarks != updated.IndexBrowserBookmarks ||
                           !previous.CustomFolders.SequenceEqual(updated.CustomFolders, StringComparer.OrdinalIgnoreCase);
        bool hotkeyChanged = previous.HotkeyModifiers != updated.HotkeyModifiers ||
                             previous.HotkeyVirtualKey != updated.HotkeyVirtualKey;

        _settingsService.Update(updated);
        ThemeService.ApplyToResources(Resources, updated.ActiveTheme);
        _ = _themeImageLoader?.LoadActiveImageAsync(updated.ActiveTheme.Surface.BackgroundImage);
        _mainViewModel?.NotifyAppearancePropertiesChanged();
        _mainWindow?.ApplyAppearanceUpdate();
        _trayIconService?.UpdateHotkeyLabel(updated.HotkeyDisplay);
        _trayIconService?.UpdateStartWithWindows(updated.StartWithWindows);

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
        if (_appIndexer is null || _fileIndexer is null || _bookmarkIndexer is null || _lifecycleCts is null)
        {
            return;
        }

        CancellationToken token = _lifecycleCts.Token;
        try
        {
            await Task.WhenAll(
                _appIndexer.IndexAsync(token),
                _fileIndexer.StartAsync(token),
                _bookmarkIndexer.IndexAsync(token));

            await Dispatcher.InvokeAsync(() => _mainViewModel?.RefreshCurrentQuery());

            // Trim cold-indexing temporary allocations once indexing completes
            _memoryOptimizer?.ScheduleIdleTrim();

            if (showNotification)
            {
                _trayIconService?.ShowBalloonTip(
                    "WinSpotlight",
                    $"Indexed {_appIndexer.IndexedCount} apps, {_fileIndexer.IndexedCount:N0} files, and {_bookmarkIndexer.IndexedCount:N0} bookmarks.");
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

        _memoryOptimizer?.Dispose();
        _protocolHandler?.Dispose();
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
