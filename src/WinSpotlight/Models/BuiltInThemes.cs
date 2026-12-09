using System.Collections.Generic;

namespace WinSpotlight.Models;

/// <summary>
/// Nine curated built-in showcase themes covering Glass, Detached, Neon, Monospace, Light, Minimal,
/// plus three image-backed showcase themes (Anime, Cars/JDM, and Gaming).
/// </summary>
public static class BuiltInThemes
{
    public static IReadOnlyList<SpotlightTheme> CreateAll() =>
    [
        CreateMacOsMidnightGlass(),
        CreateArcDetachedFloating(),
        CreateCyberpunkNeonRim(),
        CreateTerminalMonoPill(),
        CreateFrostedPaperLight(),
        CreateNordSharpMinimal(),
        CreateTokyoRainAnime(),
        CreateMidnightJdmCars(),
        CreateObsidianRiftGaming()
    ];

    public static SpotlightTheme CreateMacOsMidnightGlass() => new()
    {
        SchemaVersion = 1,
        Id = "macos-midnight-glass",
        Name = "macOS Midnight Glass",
        Author = "WinSpotlight",
        Category = "glass",
        IsBuiltIn = true,
        Layout = new ThemeLayout { Mode = "unified", Width = 648, SearchBarHeight = 60, CornerRadius = 16, ResultsCornerRadius = 16, BorderThickness = 1.0, ItemHeight = 54 },
        Surface = new ThemeSurface
        {
            BackgroundStart = "#1E1E24", BackgroundEnd = "#191A22", BackgroundAngle = 90, Opacity = 0.93,
            BorderStart = "#3C3D4A", BorderEnd = "#3C3D4A", DividerColor = "#2A2B36", FooterBackground = "#16171E",
            ShadowColor = "#000000", ShadowBlur = 32, ShadowOpacity = 0.58
        },
        Colors = new ThemeColors
        {
            PrimaryText = "#F4F4F6", SecondaryText = "#8E8E9A", MutedText = "#5D5D68", Accent = "#6366F1",
            ItemHover = "#262630", ItemSelected = "#2E2F3E", ItemSelectedBorder = "#44455A",
            KeycapBackground = "#262630", KeycapBorder = "#3A3B48", KeycapText = "#A1A1AA"
        },
        Typography = new ThemeTypography { FontFamily = "Segoe UI Variable Text", SearchFontSize = 18.5 },
        Components = new ThemeComponents { SearchIcon = "search", SelectionStyle = "leftBar", BadgeStyle = "pill", ShowFooter = true, HighlightMatches = true },
        Motion = new ThemeMotion { OpenAnimation = "slideDown", DurationMs = 115 }
    };

    public static SpotlightTheme CreateArcDetachedFloating() => new()
    {
        SchemaVersion = 1,
        Id = "arc-detached-floating",
        Name = "Arc Detached Floating",
        Author = "WinSpotlight",
        Category = "glass",
        IsBuiltIn = true,
        Layout = new ThemeLayout { Mode = "detached", Width = 660, SearchBarHeight = 58, CornerRadius = 22, ResultsCornerRadius = 16, DetachedGap = 10, BorderThickness = 1.2, ItemHeight = 54 },
        Surface = new ThemeSurface
        {
            BackgroundStart = "#1B1929", BackgroundEnd = "#141322", BackgroundAngle = 90, Opacity = 0.94,
            BorderStart = "#4C3E7A", BorderEnd = "#2E3A5C", BorderAngle = 0, DividerColor = "#2A2640", FooterBackground = "#131120",
            ShadowColor = "#7C3AED", ShadowBlur = 28, ShadowOpacity = 0.44
        },
        Colors = new ThemeColors
        {
            PrimaryText = "#F5F3FF", SecondaryText = "#9F95BC", MutedText = "#6A6187", Accent = "#C084FC",
            ItemHover = "#252040", ItemSelected = "#31284E", ItemSelectedBorder = "#6D55A8",
            KeycapBackground = "#241E3A", KeycapBorder = "#3E3460", KeycapText = "#C4B5FD"
        },
        Typography = new ThemeTypography { FontFamily = "Segoe UI Variable Text", SearchFontSize = 18.5, Placeholder = "Jump anywhere, calculate, or run commands..." },
        Components = new ThemeComponents { SearchIcon = "sparkle", SelectionStyle = "filledPill", BadgeStyle = "pill", ShowFooter = true, HighlightMatches = true },
        Motion = new ThemeMotion { OpenAnimation = "scalePop", DurationMs = 125 }
    };

    public static SpotlightTheme CreateCyberpunkNeonRim() => new()
    {
        SchemaVersion = 1,
        Id = "cyberpunk-neon-rim",
        Name = "Cyberpunk Neon Rim",
        Author = "WinSpotlight",
        Category = "neon",
        IsBuiltIn = true,
        Layout = new ThemeLayout { Mode = "unified", Width = 660, SearchBarHeight = 58, CornerRadius = 10, ResultsCornerRadius = 10, BorderThickness = 1.5, ItemHeight = 54 },
        Surface = new ThemeSurface
        {
            BackgroundStart = "#0E0E18", BackgroundEnd = "#150E22", BackgroundAngle = 120, Opacity = 0.95,
            BorderStart = "#EC4899", BorderEnd = "#22D3EE", BorderAngle = 0, DividerColor = "#2D1E3E", FooterBackground = "#0B0B14",
            ShadowColor = "#EC4899", ShadowBlur = 30, ShadowOpacity = 0.48
        },
        Colors = new ThemeColors
        {
            PrimaryText = "#F8FAFC", SecondaryText = "#94A3B8", MutedText = "#64748B", Accent = "#22D3EE",
            ItemHover = "#19192B", ItemSelected = "#1E2238", ItemSelectedBorder = "#22D3EE",
            KeycapBackground = "#1B162C", KeycapBorder = "#4A2759", KeycapText = "#F472B6"
        },
        Typography = new ThemeTypography { FontFamily = "Segoe UI Variable Text", SearchFontSize = 18.5 },
        Components = new ThemeComponents { SearchIcon = "bolt", SelectionStyle = "glowOutline", BadgeStyle = "outline", ShowFooter = true, HighlightMatches = true },
        Motion = new ThemeMotion { OpenAnimation = "scalePop", DurationMs = 110 }
    };

    public static SpotlightTheme CreateTerminalMonoPill() => new()
    {
        SchemaVersion = 1,
        Id = "terminal-mono-pill",
        Name = "Terminal Mono Pill",
        Author = "WinSpotlight",
        Category = "minimal",
        IsBuiltIn = true,
        Layout = new ThemeLayout { Mode = "detached", Width = 660, SearchBarHeight = 54, CornerRadius = 26, ResultsCornerRadius = 16, DetachedGap = 10, BorderThickness = 1.2, ItemHeight = 52 },
        Surface = new ThemeSurface
        {
            BackgroundStart = "#0D1210", BackgroundEnd = "#0A0E0C", BackgroundAngle = 90, Opacity = 0.96,
            BorderStart = "#1F3B2C", BorderEnd = "#1F3B2C", DividerColor = "#192F23", FooterBackground = "#080C0A",
            ShadowColor = "#22C55E", ShadowBlur = 24, ShadowOpacity = 0.35
        },
        Colors = new ThemeColors
        {
            PrimaryText = "#DCFCE7", SecondaryText = "#6B9079", MutedText = "#466351", Accent = "#4ADE80",
            ItemHover = "#122119", ItemSelected = "#15281E", ItemSelectedBorder = "#2A543D",
            KeycapBackground = "#13231A", KeycapBorder = "#244734", KeycapText = "#86EFAC"
        },
        Typography = new ThemeTypography { FontFamily = "Cascadia Code", SearchFontSize = 17, TitleFontSize = 13.5, SubtitleFontSize = 11, Placeholder = "exec > search apps, files, or shell..." },
        Components = new ThemeComponents { SearchIcon = "terminal", SelectionStyle = "leftBar", BadgeStyle = "dot", ShowFooter = true, HighlightMatches = true },
        Motion = new ThemeMotion { OpenAnimation = "fade", DurationMs = 95 }
    };

    public static SpotlightTheme CreateFrostedPaperLight() => new()
    {
        SchemaVersion = 1,
        Id = "frosted-paper-light",
        Name = "Frosted Paper Light",
        Author = "WinSpotlight",
        Category = "light",
        IsBuiltIn = true,
        Layout = new ThemeLayout { Mode = "unified", Width = 648, SearchBarHeight = 60, CornerRadius = 16, ResultsCornerRadius = 16, BorderThickness = 1.0, ItemHeight = 54 },
        Surface = new ThemeSurface
        {
            BackgroundStart = "#FFFFFF", BackgroundEnd = "#F8FAFC", BackgroundAngle = 90, Opacity = 0.96,
            BorderStart = "#CBD5E1", BorderEnd = "#CBD5E1", DividerColor = "#E2E8F0", FooterBackground = "#F1F5F9",
            ShadowColor = "#1E293B", ShadowBlur = 26, ShadowOpacity = 0.25
        },
        Colors = new ThemeColors
        {
            PrimaryText = "#0F172A", SecondaryText = "#64748B", MutedText = "#94A3B8", Accent = "#2563EB",
            ItemHover = "#F1F5F9", ItemSelected = "#EFF6FF", ItemSelectedBorder = "#BFDBFE",
            KeycapBackground = "#E2E8F0", KeycapBorder = "#CBD5E1", KeycapText = "#475569"
        },
        Typography = new ThemeTypography { FontFamily = "Segoe UI Variable Text", SearchFontSize = 18.5 },
        Components = new ThemeComponents { SearchIcon = "search", SelectionStyle = "filledPill", BadgeStyle = "pill", ShowFooter = true, HighlightMatches = true },
        Motion = new ThemeMotion { OpenAnimation = "slideDown", DurationMs = 115 }
    };

    public static SpotlightTheme CreateNordSharpMinimal() => new()
    {
        SchemaVersion = 1,
        Id = "nord-sharp-minimal",
        Name = "Nord Sharp Minimal",
        Author = "WinSpotlight",
        Category = "minimal",
        IsBuiltIn = true,
        Layout = new ThemeLayout { Mode = "unified", Width = 644, SearchBarHeight = 56, CornerRadius = 4, ResultsCornerRadius = 4, BorderThickness = 1.0, ItemHeight = 52 },
        Surface = new ThemeSurface
        {
            BackgroundStart = "#242B3A", BackgroundEnd = "#1E2431", BackgroundAngle = 90, Opacity = 0.96,
            BorderStart = "#3B465E", BorderEnd = "#4C5A78", DividerColor = "#2E374B", FooterBackground = "#191E2A",
            ShadowColor = "#000000", ShadowBlur = 26, ShadowOpacity = 0.55
        },
        Colors = new ThemeColors
        {
            PrimaryText = "#ECEFF4", SecondaryText = "#9AA7BD", MutedText = "#69768E", Accent = "#88C0D0",
            ItemHover = "#2A3346", ItemSelected = "#2E384D", ItemSelectedBorder = "#4C5A78",
            KeycapBackground = "#2A3346", KeycapBorder = "#3F4B64", KeycapText = "#D8DEE9"
        },
        Typography = new ThemeTypography { FontFamily = "Segoe UI Variable Text", SearchFontSize = 18 },
        Components = new ThemeComponents { SearchIcon = "search", SelectionStyle = "leftBar", BadgeStyle = "dot", ShowFooter = true, HighlightMatches = true },
        Motion = new ThemeMotion { OpenAnimation = "fade", DurationMs = 100 }
    };

    public static SpotlightTheme CreateTokyoRainAnime() => new()
    {
        SchemaVersion = 1,
        Id = "tokyo-rain-anime",
        Name = "Tokyo Rain (Anime)",
        Author = "WinSpotlight",
        Category = "anime",
        IsBuiltIn = true,
        Layout = new ThemeLayout { Mode = "unified", Width = 660, SearchBarHeight = 58, CornerRadius = 18, ResultsCornerRadius = 16, BorderThickness = 1.4, ItemHeight = 54 },
        Surface = new ThemeSurface
        {
            BackgroundStart = "#14111E", BackgroundEnd = "#0E101A", BackgroundAngle = 90, Opacity = 0.95,
            BackgroundImage = "builtin://tokyo-rain",
            BackgroundImageOpacity = 1.0,
            BackgroundImageOverlayColor = "#0D0A18",
            BackgroundImageOverlayOpacity = 0.54,
            BackgroundImageStretch = "uniformToFill",
            BackgroundImageBlur = 2.0,
            BorderStart = "#F472B6", BorderEnd = "#38BDF8", BorderAngle = 0, DividerColor = "#3A2B52", FooterBackground = "#100C1A",
            ShadowColor = "#EC4899", ShadowBlur = 28, ShadowOpacity = 0.45
        },
        Colors = new ThemeColors
        {
            PrimaryText = "#F8FAFC", SecondaryText = "#D1D5DB", MutedText = "#9CA3AF", Accent = "#F472B6",
            ItemHover = "#2B1E3F", ItemSelected = "#3D264D", ItemSelectedBorder = "#F472B6",
            KeycapBackground = "#241935", KeycapBorder = "#4F3369", KeycapText = "#F9A8D4"
        },
        Typography = new ThemeTypography { FontFamily = "Segoe UI Variable Text", SearchFontSize = 18.5, Placeholder = "Search apps, music, files, or /commands..." },
        Components = new ThemeComponents { SearchIcon = "sparkle", SelectionStyle = "leftBar", BadgeStyle = "pill", ShowFooter = true, HighlightMatches = true },
        Motion = new ThemeMotion { OpenAnimation = "scalePop", DurationMs = 120 }
    };

    public static SpotlightTheme CreateMidnightJdmCars() => new()
    {
        SchemaVersion = 1,
        Id = "midnight-jdm-cars",
        Name = "Midnight JDM (Cars)",
        Author = "WinSpotlight",
        Category = "cars",
        IsBuiltIn = true,
        Layout = new ThemeLayout { Mode = "detached", Width = 668, SearchBarHeight = 56, CornerRadius = 22, ResultsCornerRadius = 16, DetachedGap = 10, BorderThickness = 1.4, ItemHeight = 54 },
        Surface = new ThemeSurface
        {
            BackgroundStart = "#110D12", BackgroundEnd = "#0B0D14", BackgroundAngle = 90, Opacity = 0.95,
            BackgroundImage = "builtin://midnight-jdm",
            BackgroundImageOpacity = 1.0,
            BackgroundImageOverlayColor = "#0C090D",
            BackgroundImageOverlayOpacity = 0.56,
            BackgroundImageStretch = "uniformToFill",
            BackgroundImageBlur = 1.5,
            BorderStart = "#F43F5E", BorderEnd = "#38BDF8", BorderAngle = 0, DividerColor = "#38222B", FooterBackground = "#0E0A0F",
            ShadowColor = "#E11D48", ShadowBlur = 28, ShadowOpacity = 0.46
        },
        Colors = new ThemeColors
        {
            PrimaryText = "#F8FAFC", SecondaryText = "#D1D5DB", MutedText = "#9CA3AF", Accent = "#FB7185",
            ItemHover = "#2B1A22", ItemSelected = "#3B1C28", ItemSelectedBorder = "#FB7185",
            KeycapBackground = "#26161E", KeycapBorder = "#522838", KeycapText = "#FDA4AF"
        },
        Typography = new ThemeTypography { FontFamily = "Segoe UI Variable Text", SearchFontSize = 18.5, Placeholder = "Launch fast — apps, units, files..." },
        Components = new ThemeComponents { SearchIcon = "bolt", SelectionStyle = "leftBar", BadgeStyle = "pill", ShowFooter = true, HighlightMatches = true },
        Motion = new ThemeMotion { OpenAnimation = "slideDown", DurationMs = 110 }
    };

    public static SpotlightTheme CreateObsidianRiftGaming() => new()
    {
        SchemaVersion = 1,
        Id = "obsidian-rift-gaming",
        Name = "Obsidian Rift (Gaming)",
        Author = "WinSpotlight",
        Category = "gaming",
        IsBuiltIn = true,
        Layout = new ThemeLayout { Mode = "unified", Width = 660, SearchBarHeight = 58, CornerRadius = 12, ResultsCornerRadius = 12, BorderThickness = 1.4, ItemHeight = 54 },
        Surface = new ThemeSurface
        {
            BackgroundStart = "#0A1214", BackgroundEnd = "#0E0C18", BackgroundAngle = 90, Opacity = 0.95,
            BackgroundImage = "builtin://obsidian-rift",
            BackgroundImageOpacity = 1.0,
            BackgroundImageOverlayColor = "#091012",
            BackgroundImageOverlayOpacity = 0.52,
            BackgroundImageStretch = "uniformToFill",
            BackgroundImageBlur = 2.0,
            BorderStart = "#34D399", BorderEnd = "#A855F7", BorderAngle = 0, DividerColor = "#203936", FooterBackground = "#080E10",
            ShadowColor = "#10B981", ShadowBlur = 28, ShadowOpacity = 0.42
        },
        Colors = new ThemeColors
        {
            PrimaryText = "#F8FAFC", SecondaryText = "#D1D5DB", MutedText = "#94A3B8", Accent = "#34D399",
            ItemHover = "#162C29", ItemSelected = "#1A3832", ItemSelectedBorder = "#34D399",
            KeycapBackground = "#132925", KeycapBorder = "#28574C", KeycapText = "#6EE7B7"
        },
        Typography = new ThemeTypography { FontFamily = "Segoe UI Variable Text", SearchFontSize = 18.5, Placeholder = "Search games, Discord, >commands..." },
        Components = new ThemeComponents { SearchIcon = "search", SelectionStyle = "glowOutline", BadgeStyle = "pill", ShowFooter = true, HighlightMatches = true },
        Motion = new ThemeMotion { OpenAnimation = "scalePop", DurationMs = 115 }
    };
}
