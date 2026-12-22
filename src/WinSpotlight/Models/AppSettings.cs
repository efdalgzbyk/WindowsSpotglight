using System.Collections.Generic;
using WinSpotlight.Helpers;

namespace WinSpotlight.Models;

public sealed class AppSettings
{
    public const int CurrentSettingsVersion = 2;

    // Schema version for safe one-time upgrade migrations (0 = pre-v3.1 settings)
    public int SettingsVersion { get; set; }

    // Hotkey settings (Default: Alt + Space)
    public uint HotkeyModifiers { get; set; } = NativeMethods.MOD_ALT;
    public uint HotkeyVirtualKey { get; set; } = NativeMethods.VK_SPACE;
    public string HotkeyDisplay { get; set; } = "Alt + Space";

    // General behavior
    public bool StartWithWindows { get; set; } = true;
    public bool OpenOnActiveMonitor { get; set; } = true;
    public int MaxVisibleResults { get; set; } = 8;
    public bool IndexUwpApps { get; set; } = true;
    public bool IndexBrowserBookmarks { get; set; } = true;
    public bool ShowEmptyQuerySuggestions { get; set; } = true;
    public bool ShowQuickPreviewByDefault { get; set; }
    public bool EnableDirectChromeSearch { get; set; } = true;
    public bool EnableClipboardHistory { get; set; } = true;
    public bool EnableWindowSwitcher { get; set; } = true;
    public bool EnableLiveCurrency { get; set; } = true;

    // Active v1 .wstheme Design Engine state
    public string ActiveThemeId { get; set; } = "macos-midnight-glass";
    public SpotlightTheme ActiveTheme { get; set; } = BuiltInThemes.CreateMacOsMidnightGlass();

    // Custom indexed directories (added on top of Desktop, Documents, Downloads)
    public List<string> CustomFolders { get; set; } = [];

    // Custom web search prefixes
    public List<WebShortcutEntry> WebShortcuts { get; set; } = CreateDefaultWebShortcuts();

    public static List<WebShortcutEntry> CreateDefaultWebShortcuts() =>
    [
        new WebShortcutEntry { Prefix = "g", Name = "Google", UrlTemplate = "https://www.google.com/search?q={query}" },
        new WebShortcutEntry { Prefix = "yt", Name = "YouTube", UrlTemplate = "https://www.youtube.com/results?search_query={query}" },
        new WebShortcutEntry { Prefix = "gh", Name = "GitHub", UrlTemplate = "https://github.com/search?q={query}" },
        new WebShortcutEntry { Prefix = "wiki", Name = "Wikipedia", UrlTemplate = "https://en.wikipedia.org/wiki/Special:Search?search={query}" },
        new WebShortcutEntry { Prefix = "tr", Name = "Google Translate", UrlTemplate = "https://translate.google.com/?sl=auto&tl=en&text={query}&op=translate" }
    ];

    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.ActiveTheme = (ActiveTheme ?? BuiltInThemes.CreateMacOsMidnightGlass()).Clone();
        copy.CustomFolders = [.. CustomFolders];
        copy.WebShortcuts = [];
        foreach (WebShortcutEntry entry in WebShortcuts)
        {
            copy.WebShortcuts.Add(new WebShortcutEntry
            {
                Prefix = entry.Prefix,
                Name = entry.Name,
                UrlTemplate = entry.UrlTemplate
            });
        }

        return copy;
    }
}
