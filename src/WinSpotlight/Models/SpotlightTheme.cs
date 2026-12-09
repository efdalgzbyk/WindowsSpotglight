using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinSpotlight.Models;

/// <summary>
/// Declarative pure-visual .wstheme v1 JSON contract shared 1:1 between the WPF engine and the Web Theme Studio.
/// </summary>
public sealed class SpotlightTheme
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = "macos-midnight-glass";
    public string Name { get; set; } = "macOS Midnight Glass";
    public string Author { get; set; } = "WinSpotlight";
    public string Category { get; set; } = "glass";

    [JsonIgnore]
    public bool IsBuiltIn { get; set; }

    public ThemeLayout Layout { get; set; } = new();
    public ThemeSurface Surface { get; set; } = new();
    public ThemeColors Colors { get; set; } = new();
    public ThemeTypography Typography { get; set; } = new();
    public ThemeComponents Components { get; set; } = new();
    public ThemeMotion Motion { get; set; } = new();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public SpotlightTheme Clone()
    {
        string json = JsonSerializer.Serialize(this, CompactJsonOptions);
        SpotlightTheme copy = JsonSerializer.Deserialize<SpotlightTheme>(json, CompactJsonOptions) ?? new SpotlightTheme();
        copy.IsBuiltIn = IsBuiltIn;
        return copy;
    }

    public void Sanitize()
    {
        SchemaVersion = 1;
        Id = string.IsNullOrWhiteSpace(Id) ? "custom-theme" : Slugify(Id);
        Name = string.IsNullOrWhiteSpace(Name) ? "Custom Theme" : Name.Trim();
        Author = string.IsNullOrWhiteSpace(Author) ? "Community" : Author.Trim();
        Category = string.IsNullOrWhiteSpace(Category) ? "custom" : Category.Trim().ToLowerInvariant();

        Layout ??= new ThemeLayout();
        Surface ??= new ThemeSurface();
        Colors ??= new ThemeColors();
        Typography ??= new ThemeTypography();
        Components ??= new ThemeComponents();
        Motion ??= new ThemeMotion();

        Layout.Mode = Layout.Mode?.Equals("detached", StringComparison.OrdinalIgnoreCase) == true ? "detached" : "unified";
        Layout.Width = Math.Clamp(Layout.Width, 500.0, 860.0);
        Layout.SearchBarHeight = Math.Clamp(Layout.SearchBarHeight, 46.0, 74.0);
        Layout.CornerRadius = Math.Clamp(Layout.CornerRadius, 0.0, 32.0);
        Layout.ResultsCornerRadius = Math.Clamp(Layout.ResultsCornerRadius, 0.0, 28.0);
        Layout.DetachedGap = Math.Clamp(Layout.DetachedGap, 6.0, 20.0);
        Layout.BorderThickness = Math.Clamp(Layout.BorderThickness, 0.0, 3.0);
        Layout.ItemHeight = Math.Clamp(Layout.ItemHeight, 46.0, 64.0);

        Surface.BackgroundAngle = Math.Clamp(Surface.BackgroundAngle, 0.0, 360.0);
        Surface.BorderAngle = Math.Clamp(Surface.BorderAngle, 0.0, 360.0);
        Surface.Opacity = Math.Clamp(Surface.Opacity, 0.60, 1.0);
        Surface.BackgroundImage ??= string.Empty;
        Surface.BackgroundImageOpacity = Math.Clamp(Surface.BackgroundImageOpacity, 0.0, 1.0);
        Surface.BackgroundImageOverlayOpacity = Math.Clamp(Surface.BackgroundImageOverlayOpacity, 0.0, 0.95);
        Surface.BackgroundImageBlur = Math.Clamp(Surface.BackgroundImageBlur, 0.0, 20.0);
        Surface.BackgroundImageStretch = NormalizeStretch(Surface.BackgroundImageStretch);
        Surface.ShadowBlur = Math.Clamp(Surface.ShadowBlur, 0.0, 48.0);
        Surface.ShadowOpacity = Math.Clamp(Surface.ShadowOpacity, 0.0, 0.85);

        Typography.FontFamily = string.IsNullOrWhiteSpace(Typography.FontFamily)
            ? "Segoe UI Variable Text"
            : Typography.FontFamily.Trim();
        Typography.SearchFontSize = Math.Clamp(Typography.SearchFontSize, 15.0, 24.0);
        Typography.TitleFontSize = Math.Clamp(Typography.TitleFontSize, 12.0, 17.0);
        Typography.SubtitleFontSize = Math.Clamp(Typography.SubtitleFontSize, 10.0, 14.0);
        Typography.Placeholder = string.IsNullOrWhiteSpace(Typography.Placeholder)
            ? "Search apps, files, math, or /commands..."
            : Typography.Placeholder.Trim();

        Components.SearchIcon = NormalizeSearchIcon(Components.SearchIcon);
        Components.SelectionStyle = NormalizeSelectionStyle(Components.SelectionStyle);
        Components.BadgeStyle = NormalizeBadgeStyle(Components.BadgeStyle);

        Motion.OpenAnimation = NormalizeAnimation(Motion.OpenAnimation);
        Motion.DurationMs = Math.Clamp(Motion.DurationMs, 60, 250);
    }

    public static string Slugify(string input)
    {
        Span<char> buffer = stackalloc char[Math.Min(input.Length, 64)];
        int len = 0;
        bool prevDash = false;
        foreach (char c in input.Trim().ToLowerInvariant())
        {
            if (len >= buffer.Length) break;
            if (char.IsLetterOrDigit(c))
            {
                buffer[len++] = c;
                prevDash = false;
            }
            else if ((c is ' ' or '-' or '_') && len > 0 && !prevDash)
            {
                buffer[len++] = '-';
                prevDash = true;
            }
        }

        string result = new string(buffer[..len]).Trim('-');
        return string.IsNullOrEmpty(result) ? "custom-theme" : result;
    }

    private static string NormalizeStretch(string? raw) => raw?.ToLowerInvariant() switch
    {
        "uniform" or "contain" => "uniform",
        "fill" => "fill",
        _ => "uniformToFill"
    };

    private static string NormalizeSearchIcon(string? raw) => raw?.ToLowerInvariant() switch
    {
        "sparkle" => "sparkle",
        "terminal" => "terminal",
        "bolt" => "bolt",
        "command" => "command",
        "none" => "none",
        _ => "search"
    };

    private static string NormalizeSelectionStyle(string? raw) => raw?.ToLowerInvariant() switch
    {
        "filledpill" => "filledPill",
        "glowoutline" => "glowOutline",
        "minimal" => "minimal",
        _ => "leftBar"
    };

    private static string NormalizeBadgeStyle(string? raw) => raw?.ToLowerInvariant() switch
    {
        "outline" => "outline",
        "dot" => "dot",
        "hidden" => "hidden",
        _ => "pill"
    };

    private static string NormalizeAnimation(string? raw) => raw?.ToLowerInvariant() switch
    {
        "none" => "none",
        "fade" => "fade",
        "scalepop" => "scalePop",
        _ => "slideDown"
    };
}

public sealed class ThemeLayout
{
    public string Mode { get; set; } = "unified";
    public double Width { get; set; } = 648;
    public double SearchBarHeight { get; set; } = 60;
    public double CornerRadius { get; set; } = 16;
    public double ResultsCornerRadius { get; set; } = 16;
    public double DetachedGap { get; set; } = 10;
    public double BorderThickness { get; set; } = 1.0;
    public double ItemHeight { get; set; } = 54;
}

public sealed class ThemeSurface
{
    public string BackgroundStart { get; set; } = "#1E1E24";
    public string BackgroundEnd { get; set; } = "#191A22";
    public double BackgroundAngle { get; set; } = 90;
    public double Opacity { get; set; } = 0.93;

    public string BackgroundImage { get; set; } = string.Empty;
    public double BackgroundImageOpacity { get; set; } = 1.0;
    public string BackgroundImageOverlayColor { get; set; } = "#0D0E14";
    public double BackgroundImageOverlayOpacity { get; set; } = 0.54;
    public string BackgroundImageStretch { get; set; } = "uniformToFill";
    public double BackgroundImageBlur { get; set; }

    public string BorderStart { get; set; } = "#3A3B48";
    public string BorderEnd { get; set; } = "#3A3B48";
    public double BorderAngle { get; set; }
    public string DividerColor { get; set; } = "#2A2B36";
    public string FooterBackground { get; set; } = "#16171E";

    public bool EnableAcrylicBlur { get; set; }
    public string ShadowColor { get; set; } = "#000000";
    public double ShadowBlur { get; set; } = 32;
    public double ShadowOpacity { get; set; } = 0.58;
}

public sealed class ThemeColors
{
    public string PrimaryText { get; set; } = "#F4F4F6";
    public string SecondaryText { get; set; } = "#8E8E9A";
    public string MutedText { get; set; } = "#5D5D68";
    public string Accent { get; set; } = "#6366F1";
    public string ItemHover { get; set; } = "#262630";
    public string ItemSelected { get; set; } = "#2D2E3C";
    public string ItemSelectedBorder { get; set; } = "#44455A";
    public string KeycapBackground { get; set; } = "#262630";
    public string KeycapBorder { get; set; } = "#3A3B48";
    public string KeycapText { get; set; } = "#A1A1AA";
}

public sealed class ThemeTypography
{
    public string FontFamily { get; set; } = "Segoe UI Variable Text";
    public double SearchFontSize { get; set; } = 18.5;
    public double TitleFontSize { get; set; } = 14;
    public double SubtitleFontSize { get; set; } = 11.5;
    public string Placeholder { get; set; } = "Search apps, files, math, >cmd, w windows, or /commands...";
}

public sealed class ThemeComponents
{
    public string SearchIcon { get; set; } = "search";
    public string SelectionStyle { get; set; } = "leftBar";
    public string BadgeStyle { get; set; } = "pill";
    public bool ShowFooter { get; set; } = true;
    public bool HighlightMatches { get; set; } = true;
}

public sealed class ThemeMotion
{
    public string OpenAnimation { get; set; } = "slideDown";
    public int DurationMs { get; set; } = 115;
}
