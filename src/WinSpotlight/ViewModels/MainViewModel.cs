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
    private readonly SettingsService _settingsService;
    private readonly ThemeImageLoaderService _themeImageLoader;
    private readonly Dispatcher _dispatcher;

    private string _searchQuery = string.Empty;
    private int _selectedIndex = -1;
    private string _transientStatus = string.Empty;
    private ImageSource? _activeBackgroundImage;
    private CancellationTokenSource? _iconLoadCts;
    private CancellationTokenSource? _statusCts;

    public MainViewModel(
        SearchOrchestratorService searchOrchestrator,
        IconExtractorService iconExtractor,
        SettingsService settingsService,
        ThemeImageLoaderService themeImageLoader)
    {
        _searchOrchestrator = searchOrchestrator;
        _iconExtractor = iconExtractor;
        _settingsService = settingsService;
        _themeImageLoader = themeImageLoader;
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

        Results = new ObservableCollection<SearchResultItem>();
        ClearQueryCommand = new RelayCommand(ClearQuery);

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

    public ObservableCollection<SearchResultItem> Results { get; }
    public RelayCommand ClearQueryCommand { get; }

    public AppSettings Settings => _settingsService.Current;
    public SpotlightTheme Theme => Settings.ActiveTheme;

    // Layout & Shape bindings
    public bool IsDetachedLayout => Theme.Layout.Mode.Equals("detached", StringComparison.OrdinalIgnoreCase);
    public bool IsUnifiedLayout => !IsDetachedLayout;
    public double CardWidth => Theme.Layout.Width;
    public double WindowWidth => EnableAcrylicBlur ? Theme.Layout.Width : Theme.Layout.Width + 72.0;
    public Thickness OuterShadowMargin => EnableAcrylicBlur ? new Thickness(0) : new Thickness(36, 24, 36, 40);
    public double SearchBarHeight => Theme.Layout.SearchBarHeight;
    public double ItemHeight => Theme.Layout.ItemHeight;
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
    public double MaxResultsHeight => (Math.Clamp(Settings.MaxVisibleResults, 4, 12) * (Theme.Layout.ItemHeight + 4.0)) + 12.0;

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
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(IsDetachedLayout));
        OnPropertyChanged(nameof(IsUnifiedLayout));
        OnPropertyChanged(nameof(CardWidth));
        OnPropertyChanged(nameof(WindowWidth));
        OnPropertyChanged(nameof(OuterShadowMargin));
        OnPropertyChanged(nameof(SearchBarHeight));
        OnPropertyChanged(nameof(ItemHeight));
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
