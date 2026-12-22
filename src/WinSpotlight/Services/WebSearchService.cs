using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Handles configurable web search prefixes (default: g, yt, gh, wiki, tr),
/// direct Google Chrome search (`chrome <query>`, `c <query>`, and always-available Chrome search option),
/// and fallback Google Search.
/// </summary>
public sealed class WebSearchService
{
    private const string GlobeGlyph =
        "M12,2 A10,10 0 1,0 22,12 A10,10 0 0,0 12,2 Z M11,4.07 V6 H8.54 A8.05,8.05 0 0,1 11,4.07 Z " +
        "M6.5,8 H11 V11 H4.07 A7.94,7.94 0 0,1 6.5,8 Z M4.07,13 H11 V16 H6.5 A7.94,7.94 0 0,1 4.07,13 Z " +
        "M11,19.93 A8.05,8.05 0 0,1 8.54,18 H11 V19.93 Z M13,19.93 V18 H15.46 A8.05,8.05 0 0,1 13,19.93 Z " +
        "M17.5,16 H13 V13 H19.93 A7.94,7.94 0 0,1 17.5,16 Z M19.93,11 H13 V8 H17.5 A7.94,7.94 0 0,1 19.93,11 Z " +
        "M13,4.07 A8.05,8.05 0 0,1 15.46,6 H13 V4.07 Z";

    private const string ChromeGlyph =
        "M12,2 A10,10 0 1,0 22,12 A10,10 0 0,0 12,2 Z M12,7.5 A4.5,4.5 0 1,1 7.5,12 A4.5,4.5 0 0,1 12,7.5 Z " +
        "M12,9.2 A2.8,2.8 0 1,0 14.8,12 A2.8,2.8 0 0,0 12,9.2 Z";

    private const string PlayGlyph =
        "M4,6 A2,2 0 0,1 6,4 H18 A2,2 0 0,1 20,6 V18 A2,2 0 0,1 18,20 H6 A2,2 0 0,1 4,18 V6 Z M10,8.5 V15.5 L16,12 L10,8.5 Z";

    private const string CodeGlyph =
        "M9.4,16.6 L4.8,12 L9.4,7.4 L8,6 L2,12 L8,18 L9.4,16.6 Z M14.6,16.6 L19.2,12 L14.6,7.4 L16,6 L22,12 L16,18 L14.6,16.6 Z";

    private static readonly Lazy<string?> CachedChromePath = new(DetectChromeExecutablePath);

    private readonly SettingsService? _settingsService;

    public WebSearchService(SettingsService? settingsService = null)
    {
        _settingsService = settingsService;
    }

    public static string? ChromeExecutablePath => CachedChromePath.Value;

    /// <summary>
    /// Matches direct Chrome search prefixes:
    ///   - `chrome <query>` (exclusive top result)
    ///   - `c <query>` (top result alongside any matching local items)
    /// </summary>
    public SearchResultItem? TryMatchChromePrefix(string query, out bool isExclusive)
    {
        isExclusive = false;
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        string trimmed = query.Trim();
        int spaceIndex = trimmed.IndexOf(' ');
        if (spaceIndex <= 0)
        {
            return null;
        }

        string prefix = trimmed[..spaceIndex].Trim();
        string term = trimmed[(spaceIndex + 1)..].Trim();
        if (string.IsNullOrWhiteSpace(term))
        {
            return null;
        }

        if (prefix.Equals("chrome", StringComparison.OrdinalIgnoreCase))
        {
            isExclusive = true;
            return CreateChromeSearchResult(term, score: 9_600.0);
        }

        if (prefix.Equals("c", StringComparison.OrdinalIgnoreCase))
        {
            isExclusive = false;
            return CreateChromeSearchResult(term, score: 9_600.0);
        }

        return null;
    }

    public SearchResultItem CreateChromeSearchResult(string query, double score, bool isFallback = false)
    {
        string term = query.Trim();
        bool isDirectUrl = TryNormalizeDirectUrl(term, out string directUrl);
        string targetUrl = isDirectUrl
            ? directUrl
            : $"https://www.google.com/search?q={Uri.EscapeDataString(term)}";

        string? chromePath = ChromeExecutablePath;
        bool hasChrome = !string.IsNullOrEmpty(chromePath);
        string browserLabel = hasChrome ? "Google Chrome" : "default browser";

        string title = isDirectUrl
            ? $"Open '{term}' in Chrome"
            : $"Search in Chrome for '{term}'";

        string subtitle = isDirectUrl
            ? $"{targetUrl} — Open directly in {browserLabel}"
            : isFallback
                ? $"No local matches — Google Search in {browserLabel}"
                : $"Google Search — Open directly in {browserLabel}";

        return new SearchResultItem
        {
            Id = $"web:chrome:{term}",
            Title = title,
            Subtitle = subtitle,
            Category = ResultCategory.Web,
            Payload = targetUrl,
            IconPath = chromePath,
            GlyphPathData = ChromeGlyph,
            Score = score,
            ExecuteAction = () => OpenInChromeOrDefault(targetUrl)
        };
    }

    public SearchResultItem? TryMatchPrefix(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        string trimmed = query.Trim();
        int spaceIndex = trimmed.IndexOf(' ');
        if (spaceIndex <= 0)
        {
            return null;
        }

        string prefix = trimmed[..spaceIndex].Trim();
        string term = trimmed[(spaceIndex + 1)..].Trim();
        if (string.IsNullOrWhiteSpace(term))
        {
            return null;
        }

        var shortcuts = _settingsService?.Current.WebShortcuts ?? AppSettings.CreateDefaultWebShortcuts();
        foreach (WebShortcutEntry entry in shortcuts)
        {
            if (string.Equals(entry.Prefix?.Trim(), prefix, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(entry.UrlTemplate))
            {
                string escaped = Uri.EscapeDataString(term);
                string url = entry.UrlTemplate.Contains("{query}", StringComparison.OrdinalIgnoreCase)
                    ? entry.UrlTemplate.Replace("{query}", escaped, StringComparison.OrdinalIgnoreCase)
                    : entry.UrlTemplate + escaped;

                string host = ExtractHost(url);
                string glyph = SelectGlyph(prefix);

                return CreateWebResult(
                    id: $"web:{prefix.ToLowerInvariant()}:{term}",
                    title: $"Search {entry.Name} for '{term}'",
                    subtitle: $"{host} — Open in default browser",
                    url: url,
                    glyph: glyph,
                    score: 9_500.0);
            }
        }

        return null;
    }

    public SearchResultItem CreateGoogleFallback(string query)
    {
        string term = query.Trim();
        return CreateWebResult(
            id: $"web:fallback:{term}",
            title: $"Search Google for '{term}'",
            subtitle: "No local matches — Open Google Search in default browser",
            url: $"https://www.google.com/search?q={Uri.EscapeDataString(term)}",
            glyph: GlobeGlyph,
            score: 100.0);
    }

    internal static bool TryNormalizeDirectUrl(string input, out string url)
    {
        url = string.Empty;
        if (string.IsNullOrWhiteSpace(input) || input.Contains(' '))
        {
            return false;
        }

        if (input.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            input.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            if (Uri.TryCreate(input, UriKind.Absolute, out Uri? abs) && !string.IsNullOrWhiteSpace(abs.Host))
            {
                url = abs.AbsoluteUri;
                return true;
            }

            return false;
        }

        if (input.StartsWith("localhost:", StringComparison.OrdinalIgnoreCase) ||
            input.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            url = "http://" + input;
            return true;
        }

        // Match simple domain names like github.com, google.com.tr, docs.microsoft.com/en-us
        int slashIdx = input.IndexOf('/');
        string hostPart = slashIdx >= 0 ? input[..slashIdx] : input;
        int dotIdx = hostPart.LastIndexOf('.');
        if (dotIdx > 0 && dotIdx < hostPart.Length - 2)
        {
            string tld = hostPart[(dotIdx + 1)..];
            bool allLetters = true;
            foreach (char ch in tld)
            {
                if (!char.IsAsciiLetter(ch))
                {
                    allLetters = false;
                    break;
                }
            }

            if (allLetters && tld.Length is >= 2 and <= 10 && Uri.TryCreate("https://" + input, UriKind.Absolute, out Uri? uri))
            {
                url = uri.AbsoluteUri;
                return true;
            }
        }

        return false;
    }

    private static string SelectGlyph(string prefix)
    {
        return prefix.ToLowerInvariant() switch
        {
            "yt" => PlayGlyph,
            "gh" => CodeGlyph,
            _ => GlobeGlyph
        };
    }

    private static string ExtractHost(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            ? uri.Host.Replace("www.", string.Empty, StringComparison.OrdinalIgnoreCase)
            : "web";
    }

    private static SearchResultItem CreateWebResult(
        string id,
        string title,
        string subtitle,
        string url,
        string glyph,
        double score)
    {
        return new SearchResultItem
        {
            Id = id,
            Title = title,
            Subtitle = subtitle,
            Category = ResultCategory.Web,
            Payload = url,
            GlyphPathData = glyph,
            Score = score,
            ExecuteAction = () => OpenUrl(url)
        };
    }

    private static void OpenInChromeOrDefault(string url)
    {
        string? chromePath = ChromeExecutablePath;
        if (!string.IsNullOrEmpty(chromePath) && File.Exists(chromePath))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = chromePath,
                    Arguments = $"\"{url}\"",
                    UseShellExecute = true
                });
                return;
            }
            catch
            {
                // Fall back to system default browser
            }
        }

        OpenUrl(url);
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore browser launch errors
        }
    }

    private static string? DetectChromeExecutablePath()
    {
        const string appPathsKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";

        try
        {
            using RegistryKey? lmKey = Registry.LocalMachine.OpenSubKey(appPathsKey, writable: false);
            if (lmKey?.GetValue(null) is string lmPath && File.Exists(lmPath))
            {
                return lmPath;
            }
        }
        catch
        {
            // Registry read may be restricted
        }

        try
        {
            using RegistryKey? cuKey = Registry.CurrentUser.OpenSubKey(appPathsKey, writable: false);
            if (cuKey?.GetValue(null) is string cuPath && File.Exists(cuPath))
            {
                return cuPath;
            }
        }
        catch
        {
            // Registry read may be restricted
        }

        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe")
        ];

        foreach (string path in candidates)
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }
}
