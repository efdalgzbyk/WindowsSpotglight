using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Media;
using WinSpotlight.Helpers;
using WinSpotlight.Models;
using WinSpotlight.Services;

namespace WinSpotlight.ViewModels;

public sealed record HotkeyOption(string Label, uint VirtualKey);

public sealed class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settingsService;
    private readonly ClipboardHistoryService _clipboardHistory;
    private readonly Action _reindexCallback;

    private string _activeTab = "Appearance";

    // Appearance
    private string _themePreset;
    private string _shapePreset;
    private string _accentColorHex;
    private double _cornerRadius;
    private double _cardWidth;
    private double _searchBarHeight;
    private double _backgroundOpacity;
    private bool _enableAcrylicBlur;
    private bool _enableOpenAnimation;
    private bool _highlightMatches;
    private bool _showFooterHints;
    private bool _openOnActiveMonitor;

    // Hotkey & General
    private bool _modAlt;
    private bool _modCtrl;
    private bool _modShift;
    private bool _modWin;
    private HotkeyOption _selectedHotkeyKey;
    private bool _startWithWindows;
    private int _maxVisibleResults;
    private bool _indexUwpApps;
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
        ClipboardHistoryService clipboardHistory,
        Action reindexCallback)
    {
        _settingsService = settingsService;
        _clipboardHistory = clipboardHistory;
        _reindexCallback = reindexCallback;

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

        CustomFolders = new ObservableCollection<string>();
        WebShortcuts = new ObservableCollection<WebShortcutEntry>();

        _themePreset = "Midnight";
        _shapePreset = "Spotlight";
        _accentColorHex = "#6366F1";
        _selectedHotkeyKey = HotkeyKeys[0];

        LoadFrom(_settingsService.Current);

        SelectTabCommand = new RelayCommand(p => { if (p is string tab) ActiveTab = tab; });
        ApplyShapePresetCommand = new RelayCommand(p => { if (p is string preset) ApplyShapePreset(preset); });
        SelectThemeCommand = new RelayCommand(p => { if (p is string theme) ThemePreset = theme; });
        SelectAccentCommand = new RelayCommand(p => { if (p is string hex) AccentColorHex = hex; });
        ClearClipboardCommand = new RelayCommand(() =>
        {
            _clipboardHistory.Clear();
            StatusMessage = "Clipboard history cleared.";
        });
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
    public ObservableCollection<string> CustomFolders { get; }
    public ObservableCollection<WebShortcutEntry> WebShortcuts { get; }

    public RelayCommand SelectTabCommand { get; }
    public RelayCommand ApplyShapePresetCommand { get; }
    public RelayCommand SelectThemeCommand { get; }
    public RelayCommand SelectAccentCommand { get; }
    public RelayCommand ClearClipboardCommand { get; }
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
                OnPropertyChanged(nameof(IsAppearanceTab));
                OnPropertyChanged(nameof(IsGeneralTab));
                OnPropertyChanged(nameof(IsFoldersTab));
                OnPropertyChanged(nameof(IsWebTab));
            }
        }
    }

    public bool IsAppearanceTab => ActiveTab == "Appearance";
    public bool IsGeneralTab => ActiveTab == "General";
    public bool IsFoldersTab => ActiveTab == "Folders";
    public bool IsWebTab => ActiveTab == "Web";

    public string ThemePreset
    {
        get => _themePreset;
        set
        {
            if (SetProperty(ref _themePreset, value))
            {
                NotifyPreviewBrushesChanged();
            }
        }
    }

    public string ShapePreset
    {
        get => _shapePreset;
        set => SetProperty(ref _shapePreset, value);
    }

    public string AccentColorHex
    {
        get => _accentColorHex;
        set
        {
            if (SetProperty(ref _accentColorHex, value))
            {
                NotifyPreviewBrushesChanged();
            }
        }
    }

    public double CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (SetProperty(ref _cornerRadius, Math.Round(value)))
            {
                OnPropertyChanged(nameof(PreviewCornerRadius));
                OnPropertyChanged(nameof(CornerRadiusLabel));
            }
        }
    }

    public double CardWidth
    {
        get => _cardWidth;
        set
        {
            if (SetProperty(ref _cardWidth, Math.Round(value)))
            {
                OnPropertyChanged(nameof(CardWidthLabel));
            }
        }
    }

    public double SearchBarHeight
    {
        get => _searchBarHeight;
        set
        {
            if (SetProperty(ref _searchBarHeight, Math.Round(value)))
            {
                OnPropertyChanged(nameof(SearchBarHeightLabel));
            }
        }
    }

    public double BackgroundOpacity
    {
        get => _backgroundOpacity;
        set
        {
            if (SetProperty(ref _backgroundOpacity, Math.Round(value, 2)))
            {
                OnPropertyChanged(nameof(OpacityLabel));
                NotifyPreviewBrushesChanged();
            }
        }
    }

    public bool EnableAcrylicBlur
    {
        get => _enableAcrylicBlur;
        set
        {
            if (SetProperty(ref _enableAcrylicBlur, value))
            {
                NotifyPreviewBrushesChanged();
            }
        }
    }

    public bool EnableOpenAnimation { get => _enableOpenAnimation; set => SetProperty(ref _enableOpenAnimation, value); }
    public bool HighlightMatches { get => _highlightMatches; set => SetProperty(ref _highlightMatches, value); }
    public bool ShowFooterHints { get => _showFooterHints; set => SetProperty(ref _showFooterHints, value); }
    public bool OpenOnActiveMonitor { get => _openOnActiveMonitor; set => SetProperty(ref _openOnActiveMonitor, value); }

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

    public bool StartWithWindows { get => _startWithWindows; set => SetProperty(ref _startWithWindows, value); }
    public int MaxVisibleResults { get => _maxVisibleResults; set => SetProperty(ref _maxVisibleResults, value); }
    public bool IndexUwpApps { get => _indexUwpApps; set => SetProperty(ref _indexUwpApps, value); }
    public bool EnableClipboardHistory { get => _enableClipboardHistory; set => SetProperty(ref _enableClipboardHistory, value); }
    public bool EnableWindowSwitcher { get => _enableWindowSwitcher; set => SetProperty(ref _enableWindowSwitcher, value); }
    public bool EnableLiveCurrency { get => _enableLiveCurrency; set => SetProperty(ref _enableLiveCurrency, value); }

    // Folders & Web Shortcuts
    public string? SelectedCustomFolder { get => _selectedCustomFolder; set => SetProperty(ref _selectedCustomFolder, value); }
    public WebShortcutEntry? SelectedWebShortcut { get => _selectedWebShortcut; set => SetProperty(ref _selectedWebShortcut, value); }
    public string NewPrefix { get => _newPrefix; set => SetProperty(ref _newPrefix, value); }
    public string NewSiteName { get => _newSiteName; set => SetProperty(ref _newSiteName, value); }
    public string NewUrlTemplate { get => _newUrlTemplate; set => SetProperty(ref _newUrlTemplate, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }

    // Live Preview computed properties
    public System.Windows.CornerRadius PreviewCornerRadius => new(CornerRadius);
    public string CornerRadiusLabel => $"{(int)CornerRadius} px";
    public string CardWidthLabel => $"{(int)CardWidth} px";
    public string SearchBarHeightLabel => $"{(int)SearchBarHeight} px";
    public string OpacityLabel => $"{(int)Math.Round(BackgroundOpacity * 100)}%";

    public Brush PreviewCardBackground
    {
        get
        {
            ThemePalette p = ThemeService.GetPalette(ThemePreset);
            byte a = (byte)Math.Clamp((int)((EnableAcrylicBlur ? BackgroundOpacity * 0.72 : BackgroundOpacity) * 255), 110, 255);
            return new SolidColorBrush(Color.FromArgb(a, p.CardBase.R, p.CardBase.G, p.CardBase.B));
        }
    }

    public Brush PreviewCardBorder => new SolidColorBrush(ThemeService.GetPalette(ThemePreset).Border);
    public Brush PreviewPrimaryText => new SolidColorBrush(ThemeService.GetPalette(ThemePreset).PrimaryText);
    public Brush PreviewSecondaryText => new SolidColorBrush(ThemeService.GetPalette(ThemePreset).SecondaryText);
    public Brush PreviewSelectedRow => new SolidColorBrush(ThemeService.GetPalette(ThemePreset).ItemSelected);
    public Brush PreviewAccentBrush => new SolidColorBrush(ThemeService.ParseAccent(AccentColorHex));

    public void AddCustomFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return;
        }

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

        // Require at least one modifier key so normal typing is never captured globally
        if (modifiers == 0)
        {
            modifiers = NativeMethods.MOD_ALT;
            ModAlt = true;
        }

        uint vk = SelectedHotkeyKey?.VirtualKey ?? NativeMethods.VK_SPACE;

        return new AppSettings
        {
            HotkeyModifiers = modifiers,
            HotkeyVirtualKey = vk,
            HotkeyDisplay = BuildHotkeyDisplay(),
            StartWithWindows = StartWithWindows,
            OpenOnActiveMonitor = OpenOnActiveMonitor,
            MaxVisibleResults = MaxVisibleResults,
            IndexUwpApps = IndexUwpApps,
            EnableClipboardHistory = EnableClipboardHistory,
            EnableWindowSwitcher = EnableWindowSwitcher,
            EnableLiveCurrency = EnableLiveCurrency,
            ThemePreset = ThemePreset,
            ShapePreset = ShapePreset,
            AccentColorHex = AccentColorHex,
            CornerRadius = CornerRadius,
            CardWidth = CardWidth,
            SearchBarHeight = SearchBarHeight,
            BackgroundOpacity = BackgroundOpacity,
            EnableAcrylicBlur = EnableAcrylicBlur,
            EnableOpenAnimation = EnableOpenAnimation,
            HighlightMatches = HighlightMatches,
            ShowFooterHints = ShowFooterHints,
            CustomFolders = [.. CustomFolders],
            WebShortcuts = WebShortcuts.Select(w => new WebShortcutEntry
            {
                Prefix = w.Prefix.Trim(),
                Name = w.Name.Trim(),
                UrlTemplate = w.UrlTemplate.Trim()
            }).ToList()
        };
    }

    private void LoadFrom(AppSettings s)
    {
        ThemePreset = s.ThemePreset;
        ShapePreset = s.ShapePreset;
        AccentColorHex = s.AccentColorHex;
        CornerRadius = s.CornerRadius;
        CardWidth = s.CardWidth;
        SearchBarHeight = s.SearchBarHeight;
        BackgroundOpacity = s.BackgroundOpacity;
        EnableAcrylicBlur = s.EnableAcrylicBlur;
        EnableOpenAnimation = s.EnableOpenAnimation;
        HighlightMatches = s.HighlightMatches;
        ShowFooterHints = s.ShowFooterHints;
        OpenOnActiveMonitor = s.OpenOnActiveMonitor;

        ModAlt = (s.HotkeyModifiers & NativeMethods.MOD_ALT) != 0;
        ModCtrl = (s.HotkeyModifiers & NativeMethods.MOD_CONTROL) != 0;
        ModShift = (s.HotkeyModifiers & NativeMethods.MOD_SHIFT) != 0;
        ModWin = (s.HotkeyModifiers & NativeMethods.MOD_WIN) != 0;
        SelectedHotkeyKey = HotkeyKeys.FirstOrDefault(k => k.VirtualKey == s.HotkeyVirtualKey) ?? HotkeyKeys[0];

        StartWithWindows = s.StartWithWindows;
        MaxVisibleResults = s.MaxVisibleResults;
        IndexUwpApps = s.IndexUwpApps;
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
    }

    private void ApplyShapePreset(string preset)
    {
        ShapePreset = preset;
        switch (preset)
        {
            case "Pill":
                CornerRadius = 28;
                CardWidth = 660;
                SearchBarHeight = 56;
                break;
            case "Sharp":
                CornerRadius = 4;
                CardWidth = 644;
                SearchBarHeight = 56;
                break;
            case "Compact":
                CornerRadius = 12;
                CardWidth = 560;
                SearchBarHeight = 50;
                break;
            case "Wide":
                CornerRadius = 16;
                CardWidth = 780;
                SearchBarHeight = 62;
                break;
            default: // Spotlight
                CornerRadius = 14;
                CardWidth = 644;
                SearchBarHeight = 60;
                break;
        }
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

    private void NotifyPreviewBrushesChanged()
    {
        OnPropertyChanged(nameof(PreviewCardBackground));
        OnPropertyChanged(nameof(PreviewCardBorder));
        OnPropertyChanged(nameof(PreviewPrimaryText));
        OnPropertyChanged(nameof(PreviewSecondaryText));
        OnPropertyChanged(nameof(PreviewSelectedRow));
        OnPropertyChanged(nameof(PreviewAccentBrush));
    }
}
