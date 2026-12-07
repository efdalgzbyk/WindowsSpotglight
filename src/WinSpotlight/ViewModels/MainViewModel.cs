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
    private readonly Dispatcher _dispatcher;

    private string _searchQuery = string.Empty;
    private int _selectedIndex = -1;
    private CancellationTokenSource? _iconLoadCts;

    public MainViewModel(
        SearchOrchestratorService searchOrchestrator,
        IconExtractorService iconExtractor)
    {
        _searchOrchestrator = searchOrchestrator;
        _iconExtractor = iconExtractor;
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

        Results = new ObservableCollection<SearchResultItem>();
        ClearQueryCommand = new RelayCommand(ClearQuery);
    }

    public event EventHandler? RequestHide;

    public ObservableCollection<SearchResultItem> Results { get; }

    public RelayCommand ClearQueryCommand { get; }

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
                OnPropertyChanged(nameof(SelectedItem));
                OnPropertyChanged(nameof(CanRevealSelected));
                OnPropertyChanged(nameof(PrimaryActionLabel));
            }
        }
    }

    public SearchResultItem? SelectedItem =>
        _selectedIndex >= 0 && _selectedIndex < Results.Count ? Results[_selectedIndex] : null;

    public bool HasResults => Results.Count > 0;

    public bool CanRevealSelected => SelectedItem?.CanRevealInExplorer ?? false;

    public string PrimaryActionLabel => SelectedItem?.PrimaryActionHint ?? "Open";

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
        RequestHide?.Invoke(this, EventArgs.Empty);
        _searchOrchestrator.ExecuteItem(item);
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

    public void ClearQuery()
    {
        SearchQuery = string.Empty;
    }

    public void Reset()
    {
        CancelIconHydration();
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
