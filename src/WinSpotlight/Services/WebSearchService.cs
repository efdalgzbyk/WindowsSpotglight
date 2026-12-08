using System;
using System.Diagnostics;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Handles configurable web search prefixes (default: g, yt, gh, wiki, tr) and Google fallback.
/// </summary>
public sealed class WebSearchService
{
    private const string GlobeGlyph =
        "M12,2 A10,10 0 1,0 22,12 A10,10 0 0,0 12,2 Z M11,4.07 V6 H8.54 A8.05,8.05 0 0,1 11,4.07 Z " +
        "M6.5,8 H11 V11 H4.07 A7.94,7.94 0 0,1 6.5,8 Z M4.07,13 H11 V16 H6.5 A7.94,7.94 0 0,1 4.07,13 Z " +
        "M11,19.93 A8.05,8.05 0 0,1 8.54,18 H11 V19.93 Z M13,19.93 V18 H15.46 A8.05,8.05 0 0,1 13,19.93 Z " +
        "M17.5,16 H13 V13 H19.93 A7.94,7.94 0 0,1 17.5,16 Z M19.93,11 H13 V8 H17.5 A7.94,7.94 0 0,1 19.93,11 Z " +
        "M13,4.07 A8.05,8.05 0 0,1 15.46,6 H13 V4.07 Z";

    private const string PlayGlyph =
        "M4,6 A2,2 0 0,1 6,4 H18 A2,2 0 0,1 20,6 V18 A2,2 0 0,1 18,20 H6 A2,2 0 0,1 4,18 V6 Z M10,8.5 V15.5 L16,12 L10,8.5 Z";

    private const string CodeGlyph =
        "M9.4,16.6 L4.8,12 L9.4,7.4 L8,6 L2,12 L8,18 L9.4,16.6 Z M14.6,16.6 L19.2,12 L14.6,7.4 L16,6 L22,12 L16,18 L14.6,16.6 Z";

    private readonly SettingsService? _settingsService;

    public WebSearchService(SettingsService? settingsService = null)
    {
        _settingsService = settingsService;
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
}
