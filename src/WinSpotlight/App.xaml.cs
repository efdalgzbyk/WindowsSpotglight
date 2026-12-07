using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using WinSpotlight.Services;
using WinSpotlight.ViewModels;
using WinSpotlight.Views;

namespace WinSpotlight;

public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\WinSpotlight_SingleInstance_Mutex";

    private Mutex? _instanceMutex;
    private GlobalHotkeyService? _hotkeyService;
    private TrayIconService? _trayIconService;
    private IconExtractorService? _iconExtractor;
    private AppIndexerService? _appIndexer;
    private FileIndexerService? _fileIndexer;
    private MainViewModel? _mainViewModel;
    private MainWindow? _mainWindow;
    private CancellationTokenSource? _lifecycleCts;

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

        // Initialize core services
        _iconExtractor = new IconExtractorService();
        var usageTracker = new UsageTrackerService();
        _appIndexer = new AppIndexerService(_iconExtractor);
        _fileIndexer = new FileIndexerService();
        var calculator = new CalculatorService();
        var systemCommands = new SystemCommandService();
        var webSearch = new WebSearchService();

        var orchestrator = new SearchOrchestratorService(
            _appIndexer,
            _fileIndexer,
            calculator,
            systemCommands,
            webSearch,
            usageTracker,
            _iconExtractor);

        _mainViewModel = new MainViewModel(orchestrator, _iconExtractor);
        _mainWindow = new MainWindow(_mainViewModel);
        MainWindow = _mainWindow;

        // Pre-create HWND while hidden so global hotkey works immediately and first open is < 50ms
        IntPtr hwnd = new WindowInteropHelper(_mainWindow).EnsureHandle();

        _hotkeyService = new GlobalHotkeyService();
        _hotkeyService.HotkeyPressed += (_, _) => _mainWindow.ToggleSpotlight();
        bool registered = _hotkeyService.Register(hwnd);

        _trayIconService = new TrayIconService();
        _trayIconService.OpenRequested += (_, _) => _mainWindow.ShowSpotlight();
        _trayIconService.ReindexRequested += (_, _) => _ = ReindexAllAsync(showNotification: true);
        _trayIconService.ExitRequested += (_, _) => ExitApplication();

        if (!registered)
        {
            _trayIconService.ShowBalloonTip(
                "WinSpotlight",
                "Alt + Space is already registered by another app. Click the tray icon to open WinSpotlight.");
        }

        // Kick off non-blocking background indexing of apps and user folders
        _ = ReindexAllAsync(showNotification: false);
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
            // Application is shutting down
        }
    }

    private void ExitApplication()
    {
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
            // Ignore shutdown cleanup errors
        }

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
                // Mutex may not have been owned if second instance
            }

            _instanceMutex.Dispose();
        }

        base.OnExit(e);
    }
}
