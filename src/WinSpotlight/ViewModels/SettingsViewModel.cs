using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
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

public sealed record HotkeyOption(string Label, uint VirtualKey);

public sealed class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settingsService;
    private readonly ThemeManagerService _themeManager;
    private readonly ThemeImageLoaderService _imageLoader;
    private readonly ClipboardHistoryService _clipboardHistory;
    private readonly PinnedItemsService _pinnedItems;
    private readonly MemoryOptimizerService _memoryOptimizer;
    private readonly Action _reindexCallback;
    private readonly Action _uninstallCallback;
    private readonly Dispatcher _dispatcher;

    private string _activeTab = "Themes";
    private SpotlightTheme _editingTheme;
    private SpotlightTheme? _selectedGalleryTheme;
    private ImageSource? _previewBackgroundImage;
    private CancellationTokenSource? _previewImageCts;

    // Hotkey & General
    private bool _modAlt;
    private bool _modCtrl;
    private bool _modShift;
    private bool _modWin;
    private HotkeyOption _selectedHotkeyKey;
    private bool _startWithWindows;
    private bool _openOnActiveMonitor;
    private int _maxVisibleResults;
    private bool _indexUwpApps;
    private bool _indexBrowserBookmarks;
    private bool _showEmptyQuerySuggestions;
    private bool _showQuickPreviewByDefault;
    private bool _enableDirectChromeSearch;
    private bool _enableClipboardHistory;
    private bool _enableWindowSwitcher;
    private bool _enableLiveCurrency;

    // Folders & Web Shortcuts
    private string? _selectedCustomFolder;
    private WebShortcutEntry? _selectedWebShortcut;
    private string _newPrefix = string.Empty;
    private string _newSiteName = string.Empty;
    private string _newUrlTemplate = string.Empty;
    private string _statusMessage = string.Empty;

    public SettingsViewModel(
        SettingsService settingsService,
        ThemeManagerService themeManager,
        ThemeImageLoaderService imageLoader,
        ClipboardHistoryService clipboardHistory,
        PinnedItemsService pinnedItems,
        MemoryOptimizerService memoryOptimizer,
        Action reindexCallback,
        Action? uninstallCallback = null)
    {
        _settingsService = settingsService;
        _themeManager = themeManager;
        _imageLoader = imageLoader;
        _clipboardHistory = clipboardHistory;
        _pinnedItems = pinnedItems;
        _memoryOptimizer = memoryOptimizer;
        _reindexCallback = reindexCallback;
        _uninstallCallback = uninstallCallback ?? (() => { });
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;

        HotkeyKeys =
        [
            new HotkeyOption("Space", 0x20),
            new HotkeyOption("K", 0x4B),
            new HotkeyOption("P", 0x50),
            new HotkeyOption("Q", 0x51),
            new HotkeyOption("S", 0x53),
            new HotkeyOption("F", 0x46),
            new HotkeyOption("D", 0x44),
            new HotkeyOption("L", 0x4C),
            new HotkeyOption("T", 0x54),
            new HotkeyOption("O", 0x4F)
        ];

        FontOptions = ["Segoe UI Variable Text", "Inter", "Cascadia Code", "JetBrains Mono", "Consolas"];
        SearchIconOptions = ["search", "sparkle", "terminal", "bolt", "command", "none"];
        SelectionStyleOptions = ["leftBar", "filledPill", "glowOutline", "minimal"];
        BadgeStyleOptions = ["pill", "outline", "dot", "hidden"];
        AnimationOptions = ["slideDown", "scalePop", "fade", "none"];
        StretchOptions = ["uniformToFill", "uniform", "fill"];

        AvailableThemes = new ObservableCollection<SpotlightTheme>();
        CustomFolders = new ObservableCollection<string>();
        WebShortcuts = new ObservableCollection<WebShortcutEntry>();

        _selectedHotkeyKey = HotkeyKeys[0];
        _editingTheme = BuiltInThemes.CreateMacOsMidnightGlass();

        ReloadThemeGallery();
        LoadFrom(_settingsService.Current);

        SelectTabCommand = new RelayCommand(p => { if (p is string tab) ActiveTab = tab; });
        SelectGalleryThemeCommand = new RelayCommand(p => { if (p is SpotlightTheme t) ApplyGalleryTheme(t); });
        ApplyShapePresetCommand = new RelayCommand(p => { if (p is string preset) ApplyShapePreset(preset); });
        SelectAccentCommand = new RelayCommand(p => { if (p is string hex) AccentHex = hex; });
        ApplyBorderGradientCommand = new RelayCommand(p => { if (p is string spec) ApplyBorderGradient(spec); });
        ClearBackgroundImageCommand = new RelayCommand(() =>
        {
            BackgroundImage = string.Empty;
            StatusMessage = "Background image removed.";
        });
        OpenWebStudioCommand = new RelayCommand(OpenWebThemeStudio);
        SaveAsCustomThemeCommand = new RelayCommand(SaveCurrentAsCustomTheme);
        DeleteSelectedThemeCommand = new RelayCommand(DeleteSelectedUserTheme);
        ClearClipboardCommand = new RelayCommand(() =>
        {
            _clipboardHistory.Clear();
            StatusMessage = "Clipboard history cleared.";
        });
        ClearPinnedItemsCommand = new RelayCommand(() =>
        {
            _pinnedItems.Clear();
            StatusMessage = "Pinned Quick Access items cleared.";
        });
        OptimizeMemoryCommand = new RelayCommand(() =>
        {
            _memoryOptimizer.TrimNow(aggressive: true);
            OnPropertyChanged(nameof(MemoryUsageLabel));
            StatusMessage = $"Memory trimmed — {MemoryUsageLabel}";
        });
        UninstallAppCommand = new RelayCommand(() => _uninstallCallback());
        ReindexNowCommand = new RelayCommand(() =>
        {
            _reindexCallback();
            StatusMessage = "Background re-indexing started...";
        });
        RemoveCustomFolderCommand = new RelayCommand(() =>
        {
            if (!string.IsNullOrEmpty(SelectedCustomFolder))
            {
                CustomFolders.Remove(SelectedCustomFolder);
            }
        });
        AddWebShortcutCommand = new RelayCommand(AddWebShortcut);
        RemoveWebShortcutCommand = new RelayCommand(() =>
        {
            if (SelectedWebShortcut is not null)
            {
                WebShortcuts.Remove(SelectedWebShortcut);
            }
        });
        RestoreDefaultShortcutsCommand = new RelayCommand(() =>
        {
            WebShortcuts.Clear();
            foreach (WebShortcutEntry entry in AppSettings.CreateDefaultWebShortcuts())
            {
                WebShortcuts.Add(entry);
            }
            StatusMessage = "Default web shortcuts restored.";
        });
        ResetDefaultsCommand = new RelayCommand(() =>
        {
            LoadFrom(new AppSettings());
            StatusMessage = "Reset to defaults (click Save & Apply to persist).";
        });
    }

    public IReadOnlyList<HotkeyOption> HotkeyKeys { get; }
    public IReadOnlyList<string> FontOptions { get; }
    public IReadOnlyList<string> SearchIconOptions { get; }
    public IReadOnlyList<string> SelectionStyleOptions { get; }
    public IReadOnlyList<string> BadgeStyleOptions { get; }
    public IReadOnlyList<string> AnimationOptions { get; }
    public IReadOnlyList<string> StretchOptions { get; }

    public ObservableCollection<SpotlightTheme> AvailableThemes { get; }
    public ObservableCollection<string> CustomFolders { get; }
    public ObservableCollection<WebShortcutEntry> WebShortcuts { get; }

    public RelayCommand SelectTabCommand { get; }
    public RelayCommand SelectGalleryThemeCommand { get; }
    public RelayCommand ApplyShapePresetCommand { get; }
    public RelayCommand SelectAccentCommand { get; }
    public RelayCommand ApplyBorderGradientCommand { get; }
    public RelayCommand ClearBackgroundImageCommand { get; }
    public RelayCommand OpenWebStudioCommand { get; }
    public RelayCommand SaveAsCustomThemeCommand { get; }
    public RelayCommand DeleteSelectedThemeCommand { get; }
    public RelayCommand ClearClipboardCommand { get; }
    public RelayCommand ClearPinnedItemsCommand { get; }
    public RelayCommand OptimizeMemoryCommand { get; }
    public RelayCommand UninstallAppCommand { get; }
    public RelayCommand ReindexNowCommand { get; }
    public RelayCommand RemoveCustomFolderCommand { get; }
    public RelayCommand AddWebShortcutCommand { get; }
    public RelayCommand RemoveWebShortcutCommand { get; }
    public RelayCommand RestoreDefaultShortcutsCommand { get; }
    public RelayCommand ResetDefaultsCommand { get; }

    public string ActiveTab
    {
        get => _activeTab;
        set
        {
            if (SetProperty(ref _activeTab, value))
            {
                OnPropertyChanged(nameof(IsThemesTab));
                OnPropertyChanged(nameof(IsCustomizeTab));
                OnPropertyChanged(nameof(IsGeneralTab));
                OnPropertyChanged(nameof(IsFoldersTab));
                OnPropertyChanged(nameof(IsWebTab));
            }
        }
    }

    public bool IsThemesTab => ActiveTab == "Themes";
    public bool IsCustomizeTab => ActiveTab == "Customize";
    public bool IsGeneralTab => ActiveTab == "General";
    public bool IsFoldersTab => ActiveTab == "Folders";
    public bool IsWebTab => ActiveTab == "Web";

    public SpotlightTheme EditingTheme => _editingTheme;

    public SpotlightTheme? SelectedGalleryTheme
    {
        get => _selectedGalleryTheme;
        set
        {
            if (SetProperty(ref _selectedGalleryTheme, value) && value is not null)
            {
                ApplyGalleryTheme(value);
            }
        }
    }

    // Active Theme Editable Properties
    public string ThemeName
    {
        get => _editingTheme.Name;
        set { _editingTheme.Name = value; OnPropertyChanged(); }
    }

    public string ThemeCategory
    {
        get => _editingTheme.Category;
        set { _editingTheme.Category = value; OnPropertyChanged(); }
    }

    public bool IsDetachedMode
    {
        get => _editingTheme.Layout.Mode.Equals("detached", StringComparison.OrdinalIgnoreCase);
        set
        {
            _editingTheme.Layout.Mode = value ? "detached" : "unified";
            OnPropertyChanged();
            OnPropertyChanged(nameof(LayoutModeLabel));
            NotifyPreviewChanged();
        }
    }

    public string LayoutModeLabel => IsDetachedMode ? "Detached" : "Unified";

    public double CornerRadius
    {
        get => _editingTheme.Layout.CornerRadius;
        set
        {
            _editingTheme.Layout.CornerRadius = Math.Round(value);
            if (!IsDetachedMode)
            {
                _editingTheme.Layout.ResultsCornerRadius = Math.Round(value);
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(CornerRadiusLabel));
            NotifyPreviewChanged();
        }
    }

    public double CardWidth
    {
        get => _editingTheme.Layout.Width;
        set { _editingTheme.Layout.Width = Math.Round(value); OnPropertyChanged(); OnPropertyChanged(nameof(CardWidthLabel)); }
    }

    public double SearchBarHeight
    {
        get => _editingTheme.Layout.SearchBarHeight;
        set { _editingTheme.Layout.SearchBarHeight = Math.Round(value); OnPropertyChanged(); OnPropertyChanged(nameof(SearchBarHeightLabel)); NotifyPreviewChanged(); }
    }

    public double BorderThickness
    {
        get => _editingTheme.Layout.BorderThickness;
        set { _editingTheme.Layout.BorderThickness = Math.Round(value, 1); OnPropertyChanged(); OnPropertyChanged(nameof(BorderThicknessLabel)); NotifyPreviewChanged(); }
    }

    public double BackgroundOpacity
    {
        get => _editingTheme.Surface.Opacity;
        set { _editingTheme.Surface.Opacity = Math.Round(value, 2); OnPropertyChanged(); OnPropertyChanged(nameof(OpacityLabel)); NotifyPreviewChanged(); }
    }

    public string BackgroundImage
    {
        get => _editingTheme.Surface.BackgroundImage;
        set
        {
            _editingTheme.Surface.BackgroundImage = value ?? string.Empty;
            OnPropertyChanged();
            LoadPreviewImageAsync(_editingTheme.Surface.BackgroundImage);
        }
    }

    public double BackgroundImageOpacity
    {
        get => _editingTheme.Surface.BackgroundImageOpacity;
        set { _editingTheme.Surface.BackgroundImageOpacity = Math.Round(value, 2); OnPropertyChanged(); OnPropertyChanged(nameof(ImageOpacityLabel)); NotifyPreviewChanged(); }
    }

    public double BackgroundImageBlur
    {
        get => _editingTheme.Surface.BackgroundImageBlur;
        set { _editingTheme.Surface.BackgroundImageBlur = Math.Round(value, 1); OnPropertyChanged(); OnPropertyChanged(nameof(ImageBlurLabel)); NotifyPreviewChanged(); }
    }

    public double BackgroundImageOverlayOpacity
    {
        get => _editingTheme.Surface.BackgroundImageOverlayOpacity;
        set { _editingTheme.Surface.BackgroundImageOverlayOpacity = Math.Round(value, 2); OnPropertyChanged(); OnPropertyChanged(nameof(ScrimOpacityLabel)); NotifyPreviewChanged(); }
    }

    public string BackgroundImageStretch
    {
        get => _editingTheme.Surface.BackgroundImageStretch;
        set { _editingTheme.Surface.BackgroundImageStretch = value; OnPropertyChanged(); NotifyPreviewChanged(); }
    }

    public bool EnableAcrylicBlur
    {
        get => _editingTheme.Surface.EnableAcrylicBlur;
        set { _editingTheme.Surface.EnableAcrylicBlur = value; OnPropertyChanged(); NotifyPreviewChanged(); }
    }

    public double ShadowBlur
    {
        get => _editingTheme.Surface.ShadowBlur;
        set { _editingTheme.Surface.ShadowBlur = Math.Round(value); OnPropertyChanged(); OnPropertyChanged(nameof(ShadowBlurLabel)); NotifyPreviewChanged(); }
    }

    public string AccentHex
    {
        get => _editingTheme.Colors.Accent;
        set { _editingTheme.Colors.Accent = value; OnPropertyChanged(); NotifyPreviewChanged(); }
    }

    public string FontFamilyName
    {
        get => _editingTheme.Typography.FontFamily;
        set { _editingTheme.Typography.FontFamily = value; OnPropertyChanged(); NotifyPreviewChanged(); }
    }

    public string PlaceholderText
    {
        get => _editingTheme.Typography.Placeholder;
        set { _editingTheme.Typography.Placeholder = value; OnPropertyChanged(); }
    }

    public string SearchIconName
    {
        get => _editingTheme.Components.SearchIcon;
        set { _editingTheme.Components.SearchIcon = value; OnPropertyChanged(); NotifyPreviewChanged(); }
    }

    public string SelectionStyleName
    {
        get => _editingTheme.Components.SelectionStyle;
        set { _editingTheme.Components.SelectionStyle = value; OnPropertyChanged(); NotifyPreviewChanged(); }
    }

    public string BadgeStyleName
    {
        get => _editingTheme.Components.BadgeStyle;
        set { _editingTheme.Components.BadgeStyle = value; OnPropertyChanged(); NotifyPreviewChanged(); }
    }

    public bool HighlightMatches
    {
        get => _editingTheme.Components.HighlightMatches;
        set { _editingTheme.Components.HighlightMatches = value; OnPropertyChanged(); }
    }

    public bool ShowFooterHints
    {
        get => _editingTheme.Components.ShowFooter;
        set { _editingTheme.Components.ShowFooter = value; OnPropertyChanged(); }
    }

    public string OpenAnimationName
    {
        get => _editingTheme.Motion.OpenAnimation;
        set { _editingTheme.Motion.OpenAnimation = value; OnPropertyChanged(); }
    }

    // Labels
    public string CornerRadiusLabel => $"{(int)CornerRadius} px";
    public string CardWidthLabel => $"{(int)CardWidth} px";
    public string SearchBarHeightLabel => $"{(int)SearchBarHeight} px";
    public string BorderThicknessLabel => $"{BorderThickness:0.0} px";
    public string OpacityLabel => $"{(int)Math.Round(BackgroundOpacity * 100)}%";
    public string ImageOpacityLabel => $"{(int)Math.Round(BackgroundImageOpacity * 100)}%";
    public string ImageBlurLabel => $"{BackgroundImageBlur:0.0} px";
    public string ScrimOpacityLabel => $"{(int)Math.Round(BackgroundImageOverlayOpacity * 100)}%";
    public string ShadowBlurLabel => $"{(int)ShadowBlur} px";

    // Live Mini Preview Bindings
    public ImageSource? PreviewBackgroundImage
    {
        get => _previewBackgroundImage;
        private set
        {
            if (SetProperty(ref _previewBackgroundImage, value))
            {
                OnPropertyChanged(nameof(HasPreviewImage));
                OnPropertyChanged(nameof(PreviewImageBlurEffect));
            }
        }
    }

    public bool HasPreviewImage => _previewBackgroundImage is not null;
    public CornerRadius PreviewCornerRadius => new(CornerRadius);
    public CornerRadius PreviewInnerCornerRadius => new(Math.Max(0, CornerRadius - BorderThickness));
    public Thickness PreviewBorderThickness => new(BorderThickness);
    public Brush PreviewCardBackground => ThemeService.CreateCardBackgroundBrush(_editingTheme);
    public Brush PreviewCardBorder => ThemeService.CreateCardBorderBrush(_editingTheme);
    public Brush PreviewPrimaryText => new SolidColorBrush(ThemeService.ParseColor(_editingTheme.Colors.PrimaryText, Colors.White));
    public Brush PreviewSecondaryText => new SolidColorBrush(ThemeService.ParseColor(_editingTheme.Colors.SecondaryText, Colors.Gray));
    public Brush PreviewSelectedRow => new SolidColorBrush(ThemeService.ParseColor(_editingTheme.Colors.ItemSelected, Color.FromRgb(45, 45, 58)));
    public Brush PreviewAccentBrush => new SolidColorBrush(ThemeService.ParseColor(_editingTheme.Colors.Accent, Color.FromRgb(99, 102, 241)));
    public FontFamily PreviewFontFamily => new($"{_editingTheme.Typography.FontFamily}, Segoe UI Variable Text, Segoe UI");
    public string PreviewSearchIconData => ThemeService.GetSearchIconPathData(_editingTheme.Components.SearchIcon);
    public bool PreviewHasSearchIcon => !string.IsNullOrEmpty(PreviewSearchIconData);

    public Brush PreviewImageScrimBrush
    {
        get
        {
            Color c = ThemeService.ParseColor(_editingTheme.Surface.BackgroundImageOverlayColor, Color.FromRgb(13, 14, 20));
            byte a = (byte)Math.Clamp((int)Math.Round(_editingTheme.Surface.BackgroundImageOverlayOpacity * 255), 0, 245);
            return new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
        }
    }

    public Effect? PreviewImageBlurEffect =>
        HasPreviewImage && _editingTheme.Surface.BackgroundImageBlur > 0.1
            ? new BlurEffect { Radius = _editingTheme.Surface.BackgroundImageBlur }
            : null;

    // Hotkey & General properties
    public bool ModAlt { get => _modAlt; set { if (SetProperty(ref _modAlt, value)) OnPropertyChanged(nameof(HotkeyPreviewText)); } }
    public bool ModCtrl { get => _modCtrl; set { if (SetProperty(ref _modCtrl, value)) OnPropertyChanged(nameof(HotkeyPreviewText)); } }
    public bool ModShift { get => _modShift; set { if (SetProperty(ref _modShift, value)) OnPropertyChanged(nameof(HotkeyPreviewText)); } }
    public bool ModWin { get => _modWin; set { if (SetProperty(ref _modWin, value)) OnPropertyChanged(nameof(HotkeyPreviewText)); } }

    public HotkeyOption SelectedHotkeyKey
    {
        get => _selectedHotkeyKey;
        set { if (SetProperty(ref _selectedHotkeyKey, value)) OnPropertyChanged(nameof(HotkeyPreviewText)); }
    }

    public string HotkeyPreviewText => BuildHotkeyDisplay();
    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (SetProperty(ref _startWithWindows, value))
            {
                OnPropertyChanged(nameof(StartupStatusHint));
            }
        }
    }

    public string StartupStatusHint
    {
        get
        {
            if (StartWithWindows && StartupService.IsDisabledByWindowsStartupApps())
            {
                return "Currently blocked by Windows Task Manager Startup Apps — click Save & Apply to re-enable.";
            }

            return StartWithWindows
                ? "Enabled — WinSpotlight starts silently in the System Tray whenever you sign in to Windows."
                : "Disabled — WinSpotlight will only run when launched manually.";
        }
    }

    public bool OpenOnActiveMonitor { get => _openOnActiveMonitor; set => SetProperty(ref _openOnActiveMonitor, value); }
    public int MaxVisibleResults { get => _maxVisibleResults; set => SetProperty(ref _maxVisibleResults, value); }
    public bool IndexUwpApps { get => _indexUwpApps; set => SetProperty(ref _indexUwpApps, value); }
    public bool IndexBrowserBookmarks { get => _indexBrowserBookmarks; set => SetProperty(ref _indexBrowserBookmarks, value); }
    public bool ShowEmptyQuerySuggestions { get => _showEmptyQuerySuggestions; set => SetProperty(ref _showEmptyQuerySuggestions, value); }
    public bool ShowQuickPreviewByDefault { get => _showQuickPreviewByDefault; set => SetProperty(ref _showQuickPreviewByDefault, value); }
    public bool EnableDirectChromeSearch { get => _enableDirectChromeSearch; set => SetProperty(ref _enableDirectChromeSearch, value); }
    public bool EnableClipboardHistory { get => _enableClipboardHistory; set => SetProperty(ref _enableClipboardHistory, value); }
    public bool EnableWindowSwitcher { get => _enableWindowSwitcher; set => SetProperty(ref _enableWindowSwitcher, value); }
    public bool EnableLiveCurrency { get => _enableLiveCurrency; set => SetProperty(ref _enableLiveCurrency, value); }

    // Folders & Web Shortcuts
    public string? SelectedCustomFolder { get => _selectedCustomFolder; set => SetProperty(ref _selectedCustomFolder, value); }
    public WebShortcutEntry? SelectedWebShortcut { get => _selectedWebShortcut; set => SetProperty(ref _selectedWebShortcut, value); }
    public string NewPrefix { get => _newPrefix; set => SetProperty(ref _newPrefix, value); }
    public string NewSiteName { get => _newSiteName; set => SetProperty(ref _newSiteName, value); }
    public string NewUrlTemplate { get => _newUrlTemplate; set => SetProperty(ref _newUrlTemplate, value); }
    public string MemoryUsageLabel => $"Working Set: ~{MemoryOptimizerService.GetCurrentWorkingSetMb():0.0} MB";
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }

    public bool TryImportThemeFile(string filePath)
    {
        SpotlightTheme? imported = _themeManager.TryLoadFromFile(filePath);
        if (imported is null)
        {
            StatusMessage = "Could not parse .wstheme file.";
            return false;
        }

        SpotlightTheme saved = _themeManager.SaveUserTheme(imported);
        ReloadThemeGallery();
        ApplyGalleryTheme(saved);
        StatusMessage = $"Imported theme '{saved.Name}'!";
        return true;
    }

    public void ExportActiveThemeToFile(string filePath)
    {
        _themeManager.ExportToFile(_editingTheme, filePath);
        StatusMessage = $"Exported '{_editingTheme.Name}' to {Path.GetFileName(filePath)}";
    }

    public void AddCustomFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
        if (!CustomFolders.Any(f => f.Equals(path, StringComparison.OrdinalIgnoreCase)))
        {
            CustomFolders.Add(path);
            StatusMessage = $"Added folder: {path}";
        }
    }

    public AppSettings BuildSettings()
    {
        uint modifiers = 0;
        if (ModAlt) modifiers |= NativeMethods.MOD_ALT;
        if (ModCtrl) modifiers |= NativeMethods.MOD_CONTROL;
        if (ModShift) modifiers |= NativeMethods.MOD_SHIFT;
        if (ModWin) modifiers |= NativeMethods.MOD_WIN;
        if (modifiers == 0)
        {
            modifiers = NativeMethods.MOD_ALT;
            ModAlt = true;
        }

        uint vk = SelectedHotkeyKey?.VirtualKey ?? NativeMethods.VK_SPACE;
        SpotlightTheme activeTheme = _editingTheme.Clone();
        activeTheme.Sanitize();

        return new AppSettings
        {
            HotkeyModifiers = modifiers,
            HotkeyVirtualKey = vk,
            HotkeyDisplay = BuildHotkeyDisplay(),
            StartWithWindows = StartWithWindows,
            OpenOnActiveMonitor = OpenOnActiveMonitor,
            MaxVisibleResults = MaxVisibleResults,
            IndexUwpApps = IndexUwpApps,
            IndexBrowserBookmarks = IndexBrowserBookmarks,
            ShowEmptyQuerySuggestions = ShowEmptyQuerySuggestions,
            ShowQuickPreviewByDefault = ShowQuickPreviewByDefault,
            EnableDirectChromeSearch = EnableDirectChromeSearch,
            EnableClipboardHistory = EnableClipboardHistory,
            EnableWindowSwitcher = EnableWindowSwitcher,
            EnableLiveCurrency = EnableLiveCurrency,
            ActiveThemeId = activeTheme.Id,
            ActiveTheme = activeTheme,
            CustomFolders = [.. CustomFolders],
            WebShortcuts = WebShortcuts.Select(w => new WebShortcutEntry
            {
                Prefix = w.Prefix.Trim(),
                Name = w.Name.Trim(),
                UrlTemplate = w.UrlTemplate.Trim()
            }).ToList()
        };
    }

    private void ReloadThemeGallery()
    {
        AvailableThemes.Clear();
        foreach (SpotlightTheme t in _themeManager.GetAllThemes())
        {
            AvailableThemes.Add(t);
        }
    }

    private void ApplyGalleryTheme(SpotlightTheme theme)
    {
        _editingTheme = theme.Clone();
        _editingTheme.Sanitize();
        NotifyAllThemePropertiesChanged();
        LoadPreviewImageAsync(_editingTheme.Surface.BackgroundImage);
        StatusMessage = $"Selected theme: {_editingTheme.Name}";
    }

    private void ApplyShapePreset(string preset)
    {
        switch (preset)
        {
            case "Pill":
                _editingTheme.Layout.Mode = "detached";
                _editingTheme.Layout.CornerRadius = 28;
                _editingTheme.Layout.ResultsCornerRadius = 18;
                _editingTheme.Layout.Width = 660;
                _editingTheme.Layout.SearchBarHeight = 56;
                break;
            case "Sharp":
                _editingTheme.Layout.Mode = "unified";
                _editingTheme.Layout.CornerRadius = 4;
                _editingTheme.Layout.ResultsCornerRadius = 4;
                _editingTheme.Layout.Width = 644;
                _editingTheme.Layout.SearchBarHeight = 56;
                break;
            case "Compact":
                _editingTheme.Layout.Mode = "unified";
                _editingTheme.Layout.CornerRadius = 12;
                _editingTheme.Layout.ResultsCornerRadius = 12;
                _editingTheme.Layout.Width = 560;
                _editingTheme.Layout.SearchBarHeight = 50;
                break;
            case "Wide":
                _editingTheme.Layout.Mode = "unified";
                _editingTheme.Layout.CornerRadius = 16;
                _editingTheme.Layout.ResultsCornerRadius = 16;
                _editingTheme.Layout.Width = 780;
                _editingTheme.Layout.SearchBarHeight = 62;
                break;
            default: // Spotlight
                _editingTheme.Layout.Mode = "unified";
                _editingTheme.Layout.CornerRadius = 16;
                _editingTheme.Layout.ResultsCornerRadius = 16;
                _editingTheme.Layout.Width = 648;
                _editingTheme.Layout.SearchBarHeight = 60;
                break;
        }

        NotifyAllThemePropertiesChanged();
    }

    private void ApplyBorderGradient(string spec)
    {
        string[] parts = spec.Split('|');
        if (parts.Length >= 3)
        {
            _editingTheme.Surface.BorderStart = parts[0];
            _editingTheme.Surface.BorderEnd = parts[1];
            _editingTheme.Surface.ShadowColor = parts[2];
            _editingTheme.Layout.BorderThickness = parts[0] == parts[1] ? 1.0 : 1.5;
            NotifyAllThemePropertiesChanged();
        }
    }

    private void SaveCurrentAsCustomTheme()
    {
        SpotlightTheme copy = _editingTheme.Clone();
        if (copy.IsBuiltIn)
        {
            copy.Name = $"{copy.Name} (Custom)";
            copy.Id = SpotlightTheme.Slugify(copy.Name);
        }

        copy.Author = Environment.UserName;
        SpotlightTheme saved = _themeManager.SaveUserTheme(copy);
        ReloadThemeGallery();
        _editingTheme = saved.Clone();
        NotifyAllThemePropertiesChanged();
        StatusMessage = $"Saved custom theme '{saved.Name}'!";
    }

    private void DeleteSelectedUserTheme()
    {
        if (_selectedGalleryTheme is null || _selectedGalleryTheme.IsBuiltIn)
        {
            StatusMessage = "Built-in themes cannot be deleted.";
            return;
        }

        string name = _selectedGalleryTheme.Name;
        if (_themeManager.DeleteUserTheme(_selectedGalleryTheme.Id))
        {
            ReloadThemeGallery();
            StatusMessage = $"Deleted custom theme '{name}'.";
        }
    }

    private static void OpenWebThemeStudio()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = ThemeManagerService.WebStudioUrl,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore browser launch errors
        }
    }

    private void LoadFrom(AppSettings s)
    {
        _editingTheme = (s.ActiveTheme ?? BuiltInThemes.CreateMacOsMidnightGlass()).Clone();
        _editingTheme.Sanitize();
        _selectedGalleryTheme = AvailableThemes.FirstOrDefault(t => t.Id.Equals(_editingTheme.Id, StringComparison.OrdinalIgnoreCase));
        OnPropertyChanged(nameof(SelectedGalleryTheme));

        ModAlt = (s.HotkeyModifiers & NativeMethods.MOD_ALT) != 0;
        ModCtrl = (s.HotkeyModifiers & NativeMethods.MOD_CONTROL) != 0;
        ModShift = (s.HotkeyModifiers & NativeMethods.MOD_SHIFT) != 0;
        ModWin = (s.HotkeyModifiers & NativeMethods.MOD_WIN) != 0;
        SelectedHotkeyKey = HotkeyKeys.FirstOrDefault(k => k.VirtualKey == s.HotkeyVirtualKey) ?? HotkeyKeys[0];

        StartWithWindows = s.StartWithWindows;
        OpenOnActiveMonitor = s.OpenOnActiveMonitor;
        MaxVisibleResults = s.MaxVisibleResults;
        IndexUwpApps = s.IndexUwpApps;
        IndexBrowserBookmarks = s.IndexBrowserBookmarks;
        ShowEmptyQuerySuggestions = s.ShowEmptyQuerySuggestions;
        ShowQuickPreviewByDefault = s.ShowQuickPreviewByDefault;
        EnableDirectChromeSearch = s.EnableDirectChromeSearch;
        EnableClipboardHistory = s.EnableClipboardHistory;
        EnableWindowSwitcher = s.EnableWindowSwitcher;
        EnableLiveCurrency = s.EnableLiveCurrency;

        CustomFolders.Clear();
        foreach (string folder in s.CustomFolders)
        {
            CustomFolders.Add(folder);
        }

        WebShortcuts.Clear();
        foreach (WebShortcutEntry entry in s.WebShortcuts)
        {
            WebShortcuts.Add(new WebShortcutEntry
            {
                Prefix = entry.Prefix,
                Name = entry.Name,
                UrlTemplate = entry.UrlTemplate
            });
        }

        NotifyAllThemePropertiesChanged();
        LoadPreviewImageAsync(_editingTheme.Surface.BackgroundImage);
    }

    private void LoadPreviewImageAsync(string source)
    {
        _previewImageCts?.Cancel();
        _previewImageCts?.Dispose();
        var cts = new CancellationTokenSource();
        _previewImageCts = cts;

        if (string.IsNullOrWhiteSpace(source))
        {
            PreviewBackgroundImage = null;
            return;
        }

        _ = Task.Run(async () =>
        {
            ImageSource? img = await _imageLoader.LoadPreviewImageAsync(source, cts.Token).ConfigureAwait(false);
            if (!cts.Token.IsCancellationRequested)
            {
                await _dispatcher.InvokeAsync(() =>
                {
                    if (!cts.Token.IsCancellationRequested)
                    {
                        PreviewBackgroundImage = img;
                    }
                });
            }
        }, cts.Token);
    }

    private void AddWebShortcut()
    {
        string prefix = NewPrefix.Trim().ToLowerInvariant();
        string name = NewSiteName.Trim();
        string url = NewUrlTemplate.Trim();

        if (string.IsNullOrWhiteSpace(prefix) || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
        {
            StatusMessage = "Please fill in prefix, name, and URL template.";
            return;
        }

        if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            url = "https://" + url;
        }

        WebShortcutEntry? existing = WebShortcuts.FirstOrDefault(w => w.Prefix.Equals(prefix, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            WebShortcuts.Remove(existing);
        }

        WebShortcuts.Add(new WebShortcutEntry { Prefix = prefix, Name = name, UrlTemplate = url });
        NewPrefix = string.Empty;
        NewSiteName = string.Empty;
        NewUrlTemplate = string.Empty;
        StatusMessage = $"Added shortcut '{prefix} <query>' for {name}.";
    }

    private string BuildHotkeyDisplay()
    {
        var parts = new List<string>(4);
        if (ModCtrl) parts.Add("Ctrl");
        if (ModAlt) parts.Add("Alt");
        if (ModShift) parts.Add("Shift");
        if (ModWin) parts.Add("Win");
        if (parts.Count == 0) parts.Add("Alt");
        parts.Add(SelectedHotkeyKey?.Label ?? "Space");
        return string.Join(" + ", parts);
    }

    private void NotifyAllThemePropertiesChanged()
    {
        OnPropertyChanged(nameof(ThemeName));
        OnPropertyChanged(nameof(ThemeCategory));
        OnPropertyChanged(nameof(IsDetachedMode));
        OnPropertyChanged(nameof(LayoutModeLabel));
        OnPropertyChanged(nameof(CornerRadius));
        OnPropertyChanged(nameof(CornerRadiusLabel));
        OnPropertyChanged(nameof(CardWidth));
        OnPropertyChanged(nameof(CardWidthLabel));
        OnPropertyChanged(nameof(SearchBarHeight));
        OnPropertyChanged(nameof(SearchBarHeightLabel));
        OnPropertyChanged(nameof(BorderThickness));
        OnPropertyChanged(nameof(BorderThicknessLabel));
        OnPropertyChanged(nameof(BackgroundOpacity));
        OnPropertyChanged(nameof(OpacityLabel));
        OnPropertyChanged(nameof(BackgroundImage));
        OnPropertyChanged(nameof(BackgroundImageOpacity));
        OnPropertyChanged(nameof(ImageOpacityLabel));
        OnPropertyChanged(nameof(BackgroundImageBlur));
        OnPropertyChanged(nameof(ImageBlurLabel));
        OnPropertyChanged(nameof(BackgroundImageOverlayOpacity));
        OnPropertyChanged(nameof(ScrimOpacityLabel));
        OnPropertyChanged(nameof(BackgroundImageStretch));
        OnPropertyChanged(nameof(EnableAcrylicBlur));
        OnPropertyChanged(nameof(ShadowBlur));
        OnPropertyChanged(nameof(ShadowBlurLabel));
        OnPropertyChanged(nameof(AccentHex));
        OnPropertyChanged(nameof(FontFamilyName));
        OnPropertyChanged(nameof(PlaceholderText));
        OnPropertyChanged(nameof(SearchIconName));
        OnPropertyChanged(nameof(SelectionStyleName));
        OnPropertyChanged(nameof(BadgeStyleName));
        OnPropertyChanged(nameof(HighlightMatches));
        OnPropertyChanged(nameof(ShowFooterHints));
        OnPropertyChanged(nameof(OpenAnimationName));
        NotifyPreviewChanged();
    }

    private void NotifyPreviewChanged()
    {
        OnPropertyChanged(nameof(PreviewCornerRadius));
        OnPropertyChanged(nameof(PreviewInnerCornerRadius));
        OnPropertyChanged(nameof(PreviewBorderThickness));
        OnPropertyChanged(nameof(PreviewCardBackground));
        OnPropertyChanged(nameof(PreviewCardBorder));
        OnPropertyChanged(nameof(PreviewPrimaryText));
        OnPropertyChanged(nameof(PreviewSecondaryText));
        OnPropertyChanged(nameof(PreviewSelectedRow));
        OnPropertyChanged(nameof(PreviewAccentBrush));
        OnPropertyChanged(nameof(PreviewFontFamily));
        OnPropertyChanged(nameof(PreviewSearchIconData));
        OnPropertyChanged(nameof(PreviewHasSearchIcon));
        OnPropertyChanged(nameof(PreviewImageScrimBrush));
        OnPropertyChanged(nameof(PreviewImageBlurEffect));
    }
}
