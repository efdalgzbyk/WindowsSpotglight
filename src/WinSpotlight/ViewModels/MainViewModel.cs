using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WinSpotlight.Helpers;
using WinSpotlight.Models;
using WinSpotlight.Services;

namespace WinSpotlight.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly SearchOrchestratorService _searchOrchestrator;
    private readonly IconExtractorService _iconExtractor;
    private readonly SettingsService _settingsService;
    private readonly Dispatcher _dispatcher;

    private string _searchQuery = string.Empty;
    private int _selectedIndex = -1;
    private string _transientStatus = string.Empty;
    private CancellationTokenSource? _iconLoadCts;
    private CancellationTokenSource? _statusCts;

    public MainViewModel(
        SearchOrchestratorService searchOrchestrator,
        IconExtractorService iconExtractor,
        SettingsService settingsService)
    {
        _searchOrchestrator = searchOrchestrator;
        _iconExtractor = iconExtractor;
        _settingsService = settingsService;
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

        Results = new ObservableCollection<SearchResultItem>();
        ClearQueryCommand = new RelayCommand(ClearQuery);

        _settingsService.SettingsChanged += (_, _) =>
        {
            _dispatcher.BeginInvoke(NotifyAppearancePropertiesChanged);
        };
    }

    public event EventHandler? RequestHide;
    public event EventHandler? RequestOpenSettings;

    public ObservableCollection<SearchResultItem> Results { get; }

    public RelayCommand ClearQueryCommand { get; }

    // Dynamic customizable appearance & layout properties
    public AppSettings Settings => _settingsService.Current;
    public double CardWidth => Settings.CardWidth;
    public double WindowWidth => Settings.EnableAcrylicBlur ? Settings.CardWidth : Settings.CardWidth + 56.0;
    public Thickness OuterShadowMargin => Settings.EnableAcrylicBlur ? new Thickness(0) : new Thickness(28, 18, 28, 34);
    public double SearchBarHeight => Settings.SearchBarHeight;
    public CornerRadius CardCornerRadius => new(Settings.CornerRadius);
    public CornerRadius FooterCornerRadius => new(0, 0, Math.Max(0, Settings.CornerRadius - 1.0), Math.Max(0, Settings.CornerRadius - 1.0));
    public string HotkeyDisplay => Settings.HotkeyDisplay;
    public bool HighlightMatches => Settings.HighlightMatches;
    public bool ShowFooterHints => Settings.ShowFooterHints;
    public bool EnableAcrylicBlur => Settings.EnableAcrylicBlur;
    public double MaxResultsHeight => (Math.Clamp(Settings.MaxVisibleResults, 4, 12) * 58.0) + 12.0;

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                ExecuteSearch(value);
            }
        }
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            int clamped = Results.Count == 0
                ? -1
                : Math.Clamp(value, 0, Results.Count - 1);

            if (SetProperty(ref _selectedIndex, clamped))
            {
                DisarmAllConfirmations();
                OnPropertyChanged(nameof(SelectedItem));
                OnPropertyChanged(nameof(CanRevealSelected));
                OnPropertyChanged(nameof(CanRunAsAdminSelected));
                OnPropertyChanged(nameof(PrimaryActionLabel));
            }
        }
    }

    public SearchResultItem? SelectedItem =>
        _selectedIndex >= 0 && _selectedIndex < Results.Count ? Results[_selectedIndex] : null;

    public bool HasResults => Results.Count > 0;

    public bool CanRevealSelected => SelectedItem?.CanRevealInExplorer ?? false;

    public bool CanRunAsAdminSelected => SelectedItem?.CanRunAsAdmin ?? false;

    public string PrimaryActionLabel => SelectedItem?.PrimaryActionHint ?? "Open";

    public string TransientStatus
    {
        get => _transientStatus;
        private set
        {
            if (SetProperty(ref _transientStatus, value))
            {
                OnPropertyChanged(nameof(HasTransientStatus));
            }
        }
    }

    public bool HasTransientStatus => !string.IsNullOrEmpty(_transientStatus);

    public void MoveSelectionDown()
    {
        if (Results.Count == 0)
        {
            return;
        }

        SelectedIndex = (_selectedIndex + 1) % Results.Count;
    }

    public void MoveSelectionUp()
    {
        if (Results.Count == 0)
        {
            return;
        }

        SelectedIndex = _selectedIndex <= 0 ? Results.Count - 1 : _selectedIndex - 1;
    }

    public void ExecuteSelected()
    {
        SearchResultItem? item = SelectedItem;
        if (item is null)
        {
            return;
        }

        ExecuteItem(item);
    }

    public void ExecuteItem(SearchResultItem item)
    {
        // Built-in interactive navigation helper for '/clip' listed under '/'
        if (item.Id == "cmd:/clip" && !string.IsNullOrEmpty(item.Payload))
        {
            SearchQuery = item.Payload;
            return;
        }

        if (item.ExecuteAction is null)
        {
            return;
        }

        // Double-Enter confirmation safety gate for destructive commands (/restart, /shutdown, /trash)
        if (item.RequiresConfirmation && !item.IsArmedForConfirmation)
        {
            DisarmAllConfirmations();
            item.IsArmedForConfirmation = true;
            OnPropertyChanged(nameof(PrimaryActionLabel));
            return;
        }

        item.IsArmedForConfirmation = false;
        RequestHide?.Invoke(this, EventArgs.Empty);
        _searchOrchestrator.ExecuteItem(item);
    }

    public void RunSelectedAsAdmin()
    {
        SearchResultItem? item = SelectedItem;
        if (item is null || !item.CanRunAsAdmin)
        {
            return;
        }

        RequestHide?.Invoke(this, EventArgs.Empty);
        _searchOrchestrator.RunAsAdmin(item);
    }

    public void RevealSelectedInExplorer()
    {
        SearchResultItem? item = SelectedItem;
        if (item is null || !item.CanRevealInExplorer)
        {
            return;
        }

        RequestHide?.Invoke(this, EventArgs.Empty);
        _searchOrchestrator.RevealInExplorer(item);
    }

    public bool CopySelectedToClipboard()
    {
        SearchResultItem? item = SelectedItem;
        string? text = item?.CopyableText;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            Clipboard.SetDataObject(text, true);
            ShowTransientStatus("Copied to clipboard");
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void OpenSettings()
    {
        RequestHide?.Invoke(this, EventArgs.Empty);
        RequestOpenSettings?.Invoke(this, EventArgs.Empty);
    }

    public void ClearQuery()
    {
        SearchQuery = string.Empty;
    }

    public void Reset()
    {
        CancelIconHydration();
        DisarmAllConfirmations();
        TransientStatus = string.Empty;

        _searchQuery = string.Empty;
        OnPropertyChanged(nameof(SearchQuery));

        Results.Clear();
        _selectedIndex = -1;
        NotifySelectionStateChanged();
    }

    public void RefreshCurrentQuery()
    {
        if (!string.IsNullOrWhiteSpace(_searchQuery))
        {
            ExecuteSearch(_searchQuery);
        }
    }

    public void NotifyAppearancePropertiesChanged()
    {
        OnPropertyChanged(nameof(CardWidth));
        OnPropertyChanged(nameof(WindowWidth));
        OnPropertyChanged(nameof(OuterShadowMargin));
        OnPropertyChanged(nameof(SearchBarHeight));
        OnPropertyChanged(nameof(CardCornerRadius));
        OnPropertyChanged(nameof(FooterCornerRadius));
        OnPropertyChanged(nameof(HotkeyDisplay));
        OnPropertyChanged(nameof(HighlightMatches));
        OnPropertyChanged(nameof(ShowFooterHints));
        OnPropertyChanged(nameof(EnableAcrylicBlur));
        OnPropertyChanged(nameof(MaxResultsHeight));
    }

    private void DisarmAllConfirmations()
    {
        foreach (SearchResultItem item in Results)
        {
            if (item.IsArmedForConfirmation)
            {
                item.IsArmedForConfirmation = false;
            }
        }
    }

    private void ShowTransientStatus(string message)
    {
        _statusCts?.Cancel();
        _statusCts?.Dispose();
        var cts = new CancellationTokenSource();
        _statusCts = cts;

        TransientStatus = message;

        _ = Task.Delay(1500, cts.Token).ContinueWith(t =>
        {
            if (!t.IsCanceled)
            {
                _dispatcher.BeginInvoke(() =>
                {
                    if (_statusCts == cts)
                    {
                        TransientStatus = string.Empty;
                    }
                });
            }
        }, TaskScheduler.Default);
    }

    private void ExecuteSearch(string query)
    {
        CancelIconHydration();

        if (string.IsNullOrWhiteSpace(query))
        {
            if (Results.Count > 0)
            {
                Results.Clear();
                _selectedIndex = -1;
                NotifySelectionStateChanged();
            }

            return;
        }

        List<SearchResultItem> matches = _searchOrchestrator.Search(query);

        Results.Clear();
        foreach (SearchResultItem match in matches)
        {
            Results.Add(match);
        }

        _selectedIndex = Results.Count > 0 ? 0 : -1;
        NotifySelectionStateChanged();

        HydrateMissingIconsAsync(matches);
    }

    private void NotifySelectionStateChanged()
    {
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(SelectedIndex));
        OnPropertyChanged(nameof(SelectedItem));
        OnPropertyChanged(nameof(CanRevealSelected));
        OnPropertyChanged(nameof(CanRunAsAdminSelected));
        OnPropertyChanged(nameof(PrimaryActionLabel));
    }

    private void HydrateMissingIconsAsync(List<SearchResultItem> items)
    {
        var pending = new List<SearchResultItem>();
        foreach (SearchResultItem item in items)
        {
            if (item.Icon is null && !string.IsNullOrWhiteSpace(item.IconPath))
            {
                pending.Add(item);
            }
        }

        if (pending.Count == 0)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _iconLoadCts = cts;
        CancellationToken token = cts.Token;

        _ = Task.Run(() =>
        {
            foreach (SearchResultItem item in pending)
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                ImageSource? icon = _iconExtractor.GetIcon(item.IconPath!, item.IsDirectory);
                if (icon is not null && !token.IsCancellationRequested)
                {
                    _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                    {
                        if (!token.IsCancellationRequested)
                        {
                            item.Icon = icon;
                        }
                    });
                }
            }
        }, token);
    }

    private void CancelIconHydration()
    {
        if (_iconLoadCts is not null)
        {
            _iconLoadCts.Cancel();
            _iconLoadCts.Dispose();
            _iconLoadCts = null;
        }
    }
}
