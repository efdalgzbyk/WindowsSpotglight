using System.Collections.Generic;
using WinSpotlight.Helpers;

namespace WinSpotlight.Models;

public sealed class AppSettings
{
    // Hotkey settings (Default: Alt + Space)
    public uint HotkeyModifiers { get; set; } = NativeMethods.MOD_ALT;
    public uint HotkeyVirtualKey { get; set; } = NativeMethods.VK_SPACE;
    public string HotkeyDisplay { get; set; } = "Alt + Space";

    // General behavior
    public bool StartWithWindows { get; set; }
    public bool OpenOnActiveMonitor { get; set; } = true;
    public int MaxVisibleResults { get; set; } = 8;
    public bool IndexUwpApps { get; set; } = true;
    public bool EnableClipboardHistory { get; set; } = true;
    public bool EnableWindowSwitcher { get; set; } = true;
    public bool EnableLiveCurrency { get; set; } = true;

    // Appearance & customizable search bar shape
    public string ThemePreset { get; set; } = "Midnight";     // Midnight, Obsidian, Nord, Light
    public string ShapePreset { get; set; } = "Spotlight";    // Spotlight, Pill, Sharp, Compact, Wide, Custom
    public string AccentColorHex { get; set; } = "#6366F1";
    public double CornerRadius { get; set; } = 14.0;
    public double CardWidth { get; set; } = 644.0;
    public double SearchBarHeight { get; set; } = 60.0;
    public double BackgroundOpacity { get; set; } = 0.92;
    public bool EnableAcrylicBlur { get; set; }
    public bool EnableOpenAnimation { get; set; } = true;
    public bool HighlightMatches { get; set; } = true;
    public bool ShowFooterHints { get; set; } = true;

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
