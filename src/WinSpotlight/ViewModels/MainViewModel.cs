using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using WinSpotlight.Helpers;
using WinSpotlight.Models;
using WinSpotlight.Services;

namespace WinSpotlight.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly SearchOrchestratorService _searchOrchestrator;
    private readonly IconExtractorService _iconExtractor;
    private readonly QuickPreviewService _quickPreview;
    private readonly SettingsService _settingsService;
    private readonly ThemeImageLoaderService _themeImageLoader;
    private readonly Dispatcher _dispatcher;

    private string _searchQuery = string.Empty;
    private int _selectedIndex = -1;
    private string _transientStatus = string.Empty;
    private bool _isPreviewPaneOpen;
    private QuickPreviewContent? _currentPreview;
    private double _maxAvailableCardWidth = double.PositiveInfinity;
    private double _maxAvailableResultsHeight = double.PositiveInfinity;
    private ImageSource? _activeBackgroundImage;
    private CancellationTokenSource? _iconLoadCts;
    private CancellationTokenSource? _statusCts;
    private CancellationTokenSource? _previewCts;
    private CancellationTokenSource? _contentSearchCts;

    public MainViewModel(
        SearchOrchestratorService searchOrchestrator,
        IconExtractorService iconExtractor,
        QuickPreviewService quickPreview,
        SettingsService settingsService,
        ThemeImageLoaderService themeImageLoader)
    {
        _searchOrchestrator = searchOrchestrator;
        _iconExtractor = iconExtractor;
        _quickPreview = quickPreview;
        _settingsService = settingsService;
        _themeImageLoader = themeImageLoader;
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

        Results = new ObservableCollection<SearchResultItem>();
        ClearQueryCommand = new RelayCommand(ClearQuery);
        _isPreviewPaneOpen = _settingsService.Current.ShowQuickPreviewByDefault;

        _activeBackgroundImage = _themeImageLoader.CurrentImage;
        _themeImageLoader.ActiveImageChanged += (_, img) =>
        {
            _dispatcher.BeginInvoke(() =>
            {
                ActiveBackgroundImage = img;
            });
        };

        _settingsService.SettingsChanged += (_, _) =>
        {
            _dispatcher.BeginInvoke(NotifyAppearancePropertiesChanged);
        };
    }

    public event EventHandler? RequestHide;
    public event EventHandler? RequestOpenSettings;
    public event EventHandler? RequestLayoutRefresh;

    public ObservableCollection<SearchResultItem> Results { get; }
    public RelayCommand ClearQueryCommand { get; }

    public AppSettings Settings => _settingsService.Current;
    public SpotlightTheme Theme => Settings.ActiveTheme;

    // Layout & Shape bindings
    public bool IsDetachedLayout => Theme.Layout.Mode.Equals("detached", StringComparison.OrdinalIgnoreCase);
    public bool IsUnifiedLayout => !IsDetachedLayout;
    public double CardWidth => Theme.Layout.Width;

    public double EffectiveCardWidth
    {
        get
        {
            double desired = IsPreviewPaneVisible
                ? Math.Max(Theme.Layout.Width, 860.0)
                : Theme.Layout.Width;
            return Math.Max(360.0, Math.Min(desired, _maxAvailableCardWidth));
        }
    }

    public double PreviewPaneWidth => Math.Clamp(Math.Round(EffectiveCardWidth * 0.41), 230.0, 360.0);

    public Thickness OuterShadowMargin => EnableAcrylicBlur ? new Thickness(0) : new Thickness(36, 24, 36, 40);
    public double WindowWidth => EffectiveCardWidth + OuterShadowMargin.Left + OuterShadowMargin.Right;
    public double SearchBarHeight => Theme.Layout.SearchBarHeight;
    public double ItemHeight => Theme.Layout.ItemHeight;
    public Thickness SearchBarMargin => new(
        Math.Max(18.0, Math.Round(Theme.Layout.CornerRadius * 0.72)),
        0,
        Math.Max(16.0, Math.Round(Theme.Layout.CornerRadius * 0.68)),
        0);
    public Thickness FooterPadding
    {
        get
        {
            double r = IsDetachedLayout ? Theme.Layout.ResultsCornerRadius : Theme.Layout.CornerRadius;
            double side = Math.Max(16.0, Math.Round(r * 0.72));
            return new Thickness(side, 7, side, 7);
        }
    }
    public Thickness CardBorderThickness => new(Theme.Layout.BorderThickness);
    public CornerRadius CardCornerRadius => new(Theme.Layout.CornerRadius);
    public CornerRadius InnerCardCornerRadius => new(Math.Max(0, Theme.Layout.CornerRadius - Theme.Layout.BorderThickness));
    public CornerRadius ResultsCornerRadius => new(Theme.Layout.ResultsCornerRadius);
    public CornerRadius InnerResultsCornerRadius => new(Math.Max(0, Theme.Layout.ResultsCornerRadius - Theme.Layout.BorderThickness));
    public CornerRadius FooterCornerRadius
    {
        get
        {
            double r = IsDetachedLayout ? Theme.Layout.ResultsCornerRadius : Theme.Layout.CornerRadius;
            double inner = Math.Max(0, r - Theme.Layout.BorderThickness);
            return new CornerRadius(0, 0, inner, inner);
        }
    }
    public Thickness DetachedGapMargin => IsDetachedLayout ? new Thickness(0, Theme.Layout.DetachedGap, 0, 0) : new Thickness(0);

    // Surface, Image & Shadow bindings
    public bool EnableAcrylicBlur => Theme.Surface.EnableAcrylicBlur && !IsDetachedLayout;
    public ImageSource? ActiveBackgroundImage
    {
        get => _activeBackgroundImage;
        private set
        {
            if (SetProperty(ref _activeBackgroundImage, value))
            {
                OnPropertyChanged(nameof(HasBackgroundImage));
                OnPropertyChanged(nameof(ShowUnifiedImageLayer));
                OnPropertyChanged(nameof(ShowDetachedImageLayer));
            }
        }
    }

    public bool HasBackgroundImage => _activeBackgroundImage is not null;
    public bool ShowUnifiedImageLayer => HasBackgroundImage && IsUnifiedLayout;
    public bool ShowDetachedImageLayer => HasBackgroundImage && IsDetachedLayout;
    public double BackgroundImageOpacity => Theme.Surface.BackgroundImageOpacity;

    public Stretch BackgroundImageStretch => Theme.Surface.BackgroundImageStretch.ToLowerInvariant() switch
    {
        "uniform" => Stretch.Uniform,
        "fill" => Stretch.Fill,
        _ => Stretch.UniformToFill
    };

    public Effect? BackgroundImageBlurEffect
    {
        get
        {
            if (!HasBackgroundImage || Theme.Surface.BackgroundImageBlur <= 0.1)
            {
                return null;
            }

            var blur = new BlurEffect { Radius = Theme.Surface.BackgroundImageBlur, RenderingBias = RenderingBias.Performance };
            blur.Freeze();
            return blur;
        }
    }

    public Effect? CardShadowEffect
    {
        get
        {
            if (EnableAcrylicBlur || Theme.Surface.ShadowBlur <= 0.1 || Theme.Surface.ShadowOpacity <= 0.01)
            {
                return null;
            }

            Color col = ThemeService.ParseColor(Theme.Surface.ShadowColor, Colors.Black);
            bool isDarkShadow = col.R < 24 && col.G < 24 && col.B < 24;
            var effect = new DropShadowEffect
            {
                Color = col,
                BlurRadius = Theme.Surface.ShadowBlur,
                ShadowDepth = isDarkShadow ? 10 : 0,
                Direction = 270,
                Opacity = Theme.Surface.ShadowOpacity
            };
            effect.Freeze();
            return effect;
        }
    }

    // Typography & Components bindings
    public FontFamily ThemeFontFamily => new($"{Theme.Typography.FontFamily}, Segoe UI Variable Text, Segoe UI");
    public double SearchFontSize => Theme.Typography.SearchFontSize;
    public double TitleFontSize => Theme.Typography.TitleFontSize;
    public double SubtitleFontSize => Theme.Typography.SubtitleFontSize;
    public string SearchPlaceholder => Theme.Typography.Placeholder;

    public string SearchIconPathData => ThemeService.GetSearchIconPathData(Theme.Components.SearchIcon);
    public bool HasSearchIcon => !string.IsNullOrEmpty(SearchIconPathData);
    public string SelectionStyle => Theme.Components.SelectionStyle;
    public string BadgeStyle => Theme.Components.BadgeStyle;
    public bool HighlightMatches => Theme.Components.HighlightMatches;
    public bool ShowFooterHints => Theme.Components.ShowFooter;
    public string HotkeyDisplay => Settings.HotkeyDisplay;
    public double MaxResultsHeight => Math.Max(
        180.0,
        Math.Min((Math.Clamp(Settings.MaxVisibleResults, 4, 12) * (Theme.Layout.ItemHeight + 4.0)) + 12.0, _maxAvailableResultsHeight));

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
                NotifySelectedItemDerivedProperties();
                RefreshPreviewForSelection();
            }
        }
    }

    public SearchResultItem? SelectedItem =>
        _selectedIndex >= 0 && _selectedIndex < Results.Count ? Results[_selectedIndex] : null;

    public bool HasResults => Results.Count > 0;
    public bool IsShowingHomeSuggestions => string.IsNullOrWhiteSpace(_searchQuery) && HasResults;
    public bool CanRevealSelected => SelectedItem?.CanRevealInExplorer ?? false;
    public bool CanRunAsAdminSelected => SelectedItem?.CanRunAsAdmin ?? false;
    public bool CanPinSelected => SelectedItem?.CanPin ?? false;
    public string PinActionLabel => SelectedItem?.IsPinned == true ? "Unpin" : "Pin";
    public string PrimaryActionLabel => SelectedItem?.PrimaryActionHint ?? "Open";

    public bool IsPreviewPaneOpen
    {
        get => _isPreviewPaneOpen;
        set
        {
            if (SetProperty(ref _isPreviewPaneOpen, value))
            {
                NotifyPreviewLayoutChanged();
                RefreshPreviewForSelection();
            }
        }
    }

    public bool IsPreviewPaneVisible => _isPreviewPaneOpen && HasResults && SelectedItem is not null;

    public QuickPreviewContent? CurrentPreview
    {
        get => _currentPreview;
        private set => SetProperty(ref _currentPreview, value);
    }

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

    public void TogglePreviewPane()
    {
        if (!HasResults)
        {
            return;
        }

        IsPreviewPaneOpen = !IsPreviewPaneOpen;
    }

    public bool TogglePinSelected()
    {
        SearchResultItem? item = SelectedItem;
        if (item is null || !item.CanPin)
        {
            return false;
        }

        bool pinned = _searchOrchestrator.TogglePin(item);
        OnPropertyChanged(nameof(PinActionLabel));
        ShowTransientStatus(pinned ? "Pinned to Quick Access" : "Removed pin");

        if (string.IsNullOrWhiteSpace(_searchQuery))
        {
            RefreshCurrentQuery();
        }

        return true;
    }

    public void MoveSelectionDown()
    {
        if (Results.Count == 0) return;
        SelectedIndex = (_selectedIndex + 1) % Results.Count;
    }

    public void MoveSelectionUp()
    {
        if (Results.Count == 0) return;
        SelectedIndex = _selectedIndex <= 0 ? Results.Count - 1 : _selectedIndex - 1;
    }

    public void ExecuteSelected()
    {
        if (SelectedItem is not null)
        {
            ExecuteItem(SelectedItem);
        }
    }

    public void ExecuteItem(SearchResultItem item)
    {
        if (item.Id == "cmd:/clip" && !string.IsNullOrEmpty(item.Payload))
        {
            SearchQuery = item.Payload;
            return;
        }

        if (item.ExecuteAction is null)
        {
            return;
        }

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
        if (SelectedItem is null || !SelectedItem.CanRunAsAdmin) return;
        RequestHide?.Invoke(this, EventArgs.Empty);
        _searchOrchestrator.RunAsAdmin(SelectedItem);
    }

    public void RevealSelectedInExplorer()
    {
        if (SelectedItem is null || !SelectedItem.CanRevealInExplorer) return;
        RequestHide?.Invoke(this, EventArgs.Empty);
        _searchOrchestrator.RevealInExplorer(SelectedItem);
    }

    public bool CopySelectedToClipboard()
    {
        string? text = SelectedItem?.CopyableText;
        if (string.IsNullOrWhiteSpace(text)) return false;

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

    public void ClearQuery() => SearchQuery = string.Empty;

    public void Reset(bool loadHomeSuggestions = false)
    {
        CancelIconHydration();
        CancelPreviewLoad();
        CancelContentSearch();
        DisarmAllConfirmations();
        TransientStatus = string.Empty;
        CurrentPreview = null;

        _searchQuery = string.Empty;
        OnPropertyChanged(nameof(SearchQuery));

        bool wasPreviewVisible = IsPreviewPaneVisible;
        _isPreviewPaneOpen = Settings.ShowQuickPreviewByDefault;
        OnPropertyChanged(nameof(IsPreviewPaneOpen));

        Results.Clear();
        _selectedIndex = -1;

        if (loadHomeSuggestions)
        {
            List<SearchResultItem> home = _searchOrchestrator.GetHomeSuggestions();
            foreach (SearchResultItem item in home)
            {
                Results.Add(item);
            }

            _selectedIndex = Results.Count > 0 ? 0 : -1;
            HydrateMissingIconsAsync(home);
        }

        NotifySelectionStateChanged();

        if (wasPreviewVisible != IsPreviewPaneVisible)
        {
            NotifyPreviewLayoutChanged();
        }

        if (loadHomeSuggestions)
        {
            RefreshPreviewForSelection();
        }
    }

    public void RefreshCurrentQuery()
    {
        ExecuteSearch(_searchQuery);
    }

    public void UpdateWorkAreaConstraints(double workAreaWidth, double workAreaHeight)
    {
        Thickness margin = OuterShadowMargin;
        double maxCardWidth = workAreaWidth > 0
            ? Math.Max(360.0, Math.Floor(workAreaWidth - margin.Left - margin.Right - 24.0))
            : double.PositiveInfinity;

        double topOffset = workAreaHeight > 0 ? Math.Max(40.0, workAreaHeight * 0.18) : 0;
        double detachedExtra = IsDetachedLayout ? Theme.Layout.DetachedGap : 0;
        double reservedChrome = SearchBarHeight + margin.Top + margin.Bottom + detachedExtra + (ShowFooterHints ? 46.0 : 8.0) + 52.0;
        double maxResultsHeight = workAreaHeight > 0
            ? Math.Max(180.0, Math.Floor(workAreaHeight - topOffset - reservedChrome))
            : double.PositiveInfinity;

        bool widthChanged = Math.Abs(_maxAvailableCardWidth - maxCardWidth) > 0.5;
        bool heightChanged = Math.Abs(_maxAvailableResultsHeight - maxResultsHeight) > 0.5;

        _maxAvailableCardWidth = maxCardWidth;
        _maxAvailableResultsHeight = maxResultsHeight;

        if (widthChanged)
        {
            OnPropertyChanged(nameof(EffectiveCardWidth));
            OnPropertyChanged(nameof(PreviewPaneWidth));
            OnPropertyChanged(nameof(WindowWidth));
        }

        if (heightChanged)
        {
            OnPropertyChanged(nameof(MaxResultsHeight));
        }
    }

    public void NotifyAppearancePropertiesChanged()
    {
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(IsDetachedLayout));
        OnPropertyChanged(nameof(IsUnifiedLayout));
        OnPropertyChanged(nameof(CardWidth));
        OnPropertyChanged(nameof(EffectiveCardWidth));
        OnPropertyChanged(nameof(PreviewPaneWidth));
        OnPropertyChanged(nameof(WindowWidth));
        OnPropertyChanged(nameof(OuterShadowMargin));
        OnPropertyChanged(nameof(SearchBarHeight));
        OnPropertyChanged(nameof(ItemHeight));
        OnPropertyChanged(nameof(SearchBarMargin));
        OnPropertyChanged(nameof(FooterPadding));
        OnPropertyChanged(nameof(CardBorderThickness));
        OnPropertyChanged(nameof(CardCornerRadius));
        OnPropertyChanged(nameof(InnerCardCornerRadius));
        OnPropertyChanged(nameof(ResultsCornerRadius));
        OnPropertyChanged(nameof(InnerResultsCornerRadius));
        OnPropertyChanged(nameof(FooterCornerRadius));
        OnPropertyChanged(nameof(DetachedGapMargin));
        OnPropertyChanged(nameof(EnableAcrylicBlur));
        OnPropertyChanged(nameof(HasBackgroundImage));
        OnPropertyChanged(nameof(ShowUnifiedImageLayer));
        OnPropertyChanged(nameof(ShowDetachedImageLayer));
        OnPropertyChanged(nameof(BackgroundImageOpacity));
        OnPropertyChanged(nameof(BackgroundImageStretch));
        OnPropertyChanged(nameof(BackgroundImageBlurEffect));
        OnPropertyChanged(nameof(CardShadowEffect));
        OnPropertyChanged(nameof(ThemeFontFamily));
        OnPropertyChanged(nameof(SearchFontSize));
        OnPropertyChanged(nameof(TitleFontSize));
        OnPropertyChanged(nameof(SubtitleFontSize));
        OnPropertyChanged(nameof(SearchPlaceholder));
        OnPropertyChanged(nameof(SearchIconPathData));
        OnPropertyChanged(nameof(HasSearchIcon));
        OnPropertyChanged(nameof(SelectionStyle));
        OnPropertyChanged(nameof(BadgeStyle));
        OnPropertyChanged(nameof(HighlightMatches));
        OnPropertyChanged(nameof(ShowFooterHints));
        OnPropertyChanged(nameof(HotkeyDisplay));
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
        CancelContentSearch();

        bool wasPreviewVisible = IsPreviewPaneVisible;

        if (string.IsNullOrWhiteSpace(query))
        {
            List<SearchResultItem> home = _searchOrchestrator.GetHomeSuggestions();
            ApplySearchResults(home, wasPreviewVisible);
            return;
        }

        if (_searchOrchestrator.TryParseContentSearch(query, out FileQueryFilter contentFilter))
        {
            RunAsyncContentSearch(contentFilter, wasPreviewVisible);
            return;
        }

        List<SearchResultItem> matches = _searchOrchestrator.Search(query);
        ApplySearchResults(matches, wasPreviewVisible);
    }

    private void RunAsyncContentSearch(FileQueryFilter filter, bool wasPreviewVisible)
    {
        var cts = new CancellationTokenSource();
        _contentSearchCts = cts;
        CancellationToken token = cts.Token;

        TransientStatus = "Searching file contents...";

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(80, token).ConfigureAwait(false);
                List<SearchResultItem> matches = await _searchOrchestrator
                    .SearchFilesByContentAsync(filter, token)
                    .ConfigureAwait(false);

                if (token.IsCancellationRequested)
                {
                    return;
                }

                await _dispatcher.InvokeAsync(() =>
                {
                    if (_contentSearchCts != cts || token.IsCancellationRequested)
                    {
                        return;
                    }

                    TransientStatus = string.Empty;
                    ApplySearchResults(matches, wasPreviewVisible);
                });
            }
            catch (OperationCanceledException)
            {
                // Superseded by newer keystroke
            }
        }, token);
    }

    private void ApplySearchResults(List<SearchResultItem> matches, bool wasPreviewVisible)
    {
        Results.Clear();
        foreach (SearchResultItem match in matches)
        {
            Results.Add(match);
        }

        _selectedIndex = Results.Count > 0 ? 0 : -1;
        NotifySelectionStateChanged();

        if (wasPreviewVisible != IsPreviewPaneVisible)
        {
            NotifyPreviewLayoutChanged();
        }

        HydrateMissingIconsAsync(matches);
        RefreshPreviewForSelection();
    }

    private void NotifySelectionStateChanged()
    {
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(IsShowingHomeSuggestions));
        OnPropertyChanged(nameof(SelectedIndex));
        NotifySelectedItemDerivedProperties();
    }

    private void NotifySelectedItemDerivedProperties()
    {
        OnPropertyChanged(nameof(SelectedItem));
        OnPropertyChanged(nameof(CanRevealSelected));
        OnPropertyChanged(nameof(CanRunAsAdminSelected));
        OnPropertyChanged(nameof(CanPinSelected));
        OnPropertyChanged(nameof(PinActionLabel));
        OnPropertyChanged(nameof(PrimaryActionLabel));
        OnPropertyChanged(nameof(IsPreviewPaneVisible));
    }

    private void NotifyPreviewLayoutChanged()
    {
        OnPropertyChanged(nameof(IsPreviewPaneVisible));
        OnPropertyChanged(nameof(EffectiveCardWidth));
        OnPropertyChanged(nameof(PreviewPaneWidth));
        OnPropertyChanged(nameof(WindowWidth));
        RequestLayoutRefresh?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshPreviewForSelection()
    {
        CancelPreviewLoad();

        SearchResultItem? selected = SelectedItem;
        if (!IsPreviewPaneVisible || selected is null)
        {
            CurrentPreview = null;
            return;
        }

        var cts = new CancellationTokenSource();
        _previewCts = cts;
        CancellationToken token = cts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(35, token).ConfigureAwait(false);
                QuickPreviewContent preview = await _quickPreview
                    .BuildPreviewAsync(selected, token)
                    .ConfigureAwait(false);

                if (token.IsCancellationRequested)
                {
                    return;
                }

                await _dispatcher.InvokeAsync(() =>
                {
                    if (_previewCts == cts && !token.IsCancellationRequested)
                    {
                        CurrentPreview = preview;
                    }
                });
            }
            catch (OperationCanceledException)
            {
                // Selection changed before preview finished
            }
        }, token);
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

        if (pending.Count == 0) return;

        var cts = new CancellationTokenSource();
        _iconLoadCts = cts;
        CancellationToken token = cts.Token;

        _ = Task.Run(() =>
        {
            foreach (SearchResultItem item in pending)
            {
                if (token.IsCancellationRequested) return;

                ImageSource? icon = _iconExtractor.GetIcon(item.IconPath!, item.IsDirectory);
                if (icon is not null && !token.IsCancellationRequested)
                {
                    _dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                    {
                        if (!token.IsCancellationRequested)
                        {
                            item.Icon = icon;
                            if (IsPreviewPaneVisible && SelectedItem == item && CurrentPreview is not null && !CurrentPreview.HasImageIcon)
                            {
                                RefreshPreviewForSelection();
                            }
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

    private void CancelPreviewLoad()
    {
        if (_previewCts is not null)
        {
            _previewCts.Cancel();
            _previewCts.Dispose();
            _previewCts = null;
        }
    }

    private void CancelContentSearch()
    {
        if (_contentSearchCts is not null)
        {
            _contentSearchCts.Cancel();
            _contentSearchCts.Dispose();
            _contentSearchCts = null;
        }
    }
}
