using System;
using System.Windows;
using System.Windows.Media;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

/// <summary>
/// Converts a declarative SpotlightTheme (.wstheme v1) into frozen WPF ResourceDictionary brushes,
/// DWM Acrylic ABGR tints, and vector search icon geometries with near-zero RAM overhead.
/// </summary>
public static class ThemeService
{
    public const string IconSearch =
        "M15.5,14 H14.71 L14.43,13.73 A6.471,6.471 0 0,0 16,9.5 A6.5,6.5 0 1,0 9.5,16 A6.471,6.471 0 0,0 13.73,14.43 L14,14.71 V15.5 L19,20.49 L20.49,19 L15.5,14 Z M9.5,14 A4.5,4.5 0 1,1 14,9.5 A4.494,4.494 0 0,1 9.5,14 Z";

    public const string IconSparkle =
        "M12,2 L14.5,9.5 L22,12 L14.5,14.5 L12,22 L9.5,14.5 L2,12 L9.5,9.5 Z";

    public const string IconTerminal =
        "M5,7 L10,12 L5,17 L6.6,18.6 L13.2,12 L6.6,5.4 Z M12.5,16.5 H19 V18.5 H12.5 Z";

    public const string IconBolt =
        "M13,2 L4,14 H11 L10,22 L20,10 H13 Z";

    public const string IconCommand =
        "M6.5,2 A3.5,3.5 0 0,0 3,5.5 A3.5,3.5 0 0,0 6.5,9 H8 V15 H6.5 A3.5,3.5 0 0,0 3,18.5 A3.5,3.5 0 0,0 6.5,22 A3.5,3.5 0 0,0 10,18.5 V17 H14 V18.5 A3.5,3.5 0 0,0 17.5,22 A3.5,3.5 0 0,0 21,18.5 A3.5,3.5 0 0,0 17.5,15 H16 V9 H17.5 A3.5,3.5 0 0,0 21,5.5 A3.5,3.5 0 0,0 17.5,2 A3.5,3.5 0 0,0 14,5.5 V7 H10 V5.5 A3.5,3.5 0 0,0 6.5,2 Z M6.5,4 A1.5,1.5 0 0,1 8,5.5 V7 H6.5 A1.5,1.5 0 0,1 6.5,4 Z M17.5,4 A1.5,1.5 0 0,1 17.5,7 H16 V5.5 A1.5,1.5 0 0,1 17.5,4 Z M10,9 H14 V15 H10 V9 Z M6.5,17 H8 V18.5 A1.5,1.5 0 1,1 6.5,17 Z M16,17 H17.5 A1.5,1.5 0 1,1 16,18.5 V17 Z";

    public static string GetSearchIconPathData(string iconName) => iconName?.ToLowerInvariant() switch
    {
        "sparkle" => IconSparkle,
        "terminal" => IconTerminal,
        "bolt" => IconBolt,
        "command" => IconCommand,
        "none" => string.Empty,
        _ => IconSearch
    };

    public static Color ParseColor(string? hex, Color fallback)
    {
        if (!string.IsNullOrWhiteSpace(hex))
        {
            try
            {
                if (ColorConverter.ConvertFromString(hex.Trim()) is Color parsed)
                {
                    return parsed;
                }
            }
            catch
            {
                // Fallback below
            }
        }

        return fallback;
    }

    public static Brush CreateCardBackgroundBrush(SpotlightTheme theme)
    {
        ThemeSurface s = theme.Surface;
        Color c1 = ParseColor(s.BackgroundStart, Color.FromRgb(0x1E, 0x1E, 0x24));
        Color c2 = ParseColor(s.BackgroundEnd, c1);

        byte alpha = s.EnableAcrylicBlur
            ? (byte)Math.Clamp((int)(s.Opacity * 70), 18, 95)
            : (byte)Math.Clamp((int)(s.Opacity * 255), 140, 255);

        Color start = Color.FromArgb(alpha, c1.R, c1.G, c1.B);
        Color end = Color.FromArgb(alpha, c2.R, c2.G, c2.B);

        if (start == end)
        {
            var solid = new SolidColorBrush(start);
            solid.Freeze();
            return solid;
        }

        var grad = new LinearGradientBrush(start, end, s.BackgroundAngle);
        grad.Freeze();
        return grad;
    }

    public static Brush CreateCardBorderBrush(SpotlightTheme theme)
    {
        ThemeSurface s = theme.Surface;
        Color c1 = ParseColor(s.BorderStart, Color.FromRgb(0x3A, 0x3B, 0x48));
        Color c2 = ParseColor(s.BorderEnd, c1);

        if (c1 == c2)
        {
            var solid = new SolidColorBrush(c1);
            solid.Freeze();
            return solid;
        }

        var grad = new LinearGradientBrush(c1, c2, s.BorderAngle);
        grad.Freeze();
        return grad;
    }

    public static void ApplyToResources(ResourceDictionary resources, SpotlightTheme theme)
    {
        theme.Sanitize();
        ThemeSurface s = theme.Surface;
        ThemeColors c = theme.Colors;

        bool hasImage = !string.IsNullOrWhiteSpace(s.BackgroundImage);
        bool translucentItems = s.EnableAcrylicBlur || hasImage;

        resources["CardBackgroundBrush"] = CreateCardBackgroundBrush(theme);
        resources["CardBorderBrush"] = CreateCardBorderBrush(theme);

        Color footerBase = ParseColor(s.FooterBackground, Color.FromRgb(0x16, 0x17, 0x1E));
        byte footerAlpha = translucentItems
            ? (byte)Math.Clamp((int)(s.Opacity * 175), 90, 210)
            : (byte)Math.Clamp((int)(Math.Min(1.0, s.Opacity + 0.04) * 255), 160, 255);
        SetBrush(resources, "CardFooterBrush", Color.FromArgb(footerAlpha, footerBase.R, footerBase.G, footerBase.B));

        SetBrush(resources, "DividerBrush", ParseColor(s.DividerColor, Color.FromRgb(0x2A, 0x2B, 0x36)));
        SetBrush(resources, "PrimaryTextBrush", ParseColor(c.PrimaryText, Color.FromRgb(0xF4, 0xF4, 0xF6)));
        SetBrush(resources, "SecondaryTextBrush", ParseColor(c.SecondaryText, Color.FromRgb(0x8E, 0x8E, 0x9A)));
        SetBrush(resources, "MutedTextBrush", ParseColor(c.MutedText, Color.FromRgb(0x5D, 0x5D, 0x68)));
        SetBrush(resources, "AccentBrush", ParseColor(c.Accent, Color.FromRgb(0x63, 0x66, 0xF1)));

        Color hover = ParseColor(c.ItemHover, Color.FromRgb(0x26, 0x26, 0x30));
        Color selected = ParseColor(c.ItemSelected, Color.FromRgb(0x2D, 0x2E, 0x3C));
        Color selectedBorder = ParseColor(c.ItemSelectedBorder, Color.FromRgb(0x44, 0x45, 0x5A));
        byte rowAlpha = translucentItems ? (byte)168 : (byte)255;

        SetBrush(resources, "ItemHoverBrush", Color.FromArgb(rowAlpha, hover.R, hover.G, hover.B));
        SetBrush(resources, "ItemSelectedBrush", Color.FromArgb(translucentItems ? (byte)195 : (byte)255, selected.R, selected.G, selected.B));
        SetBrush(resources, "ItemSelectedBorderBrush", selectedBorder);

        SetBrush(resources, "KeycapBackgroundBrush", ParseColor(c.KeycapBackground, Color.FromRgb(0x26, 0x26, 0x30)));
        SetBrush(resources, "KeycapBorderBrush", ParseColor(c.KeycapBorder, Color.FromRgb(0x3A, 0x3B, 0x48)));
        SetBrush(resources, "KeycapTextBrush", ParseColor(c.KeycapText, Color.FromRgb(0xA1, 0xA1, 0xAA)));
        SetBrush(resources, "ClearButtonBackgroundBrush", ParseColor(c.KeycapBackground, Color.FromRgb(0x2A, 0x2A, 0x32)));
        SetBrush(resources, "ScrollThumbBrush", ParseColor(c.KeycapBorder, Color.FromRgb(0x3F, 0x3F, 0x4A)));

        // Image readability scrim brush
        Color scrimBase = ParseColor(s.BackgroundImageOverlayColor, Color.FromRgb(0x0D, 0x0E, 0x14));
        byte scrimAlpha = (byte)Math.Clamp((int)Math.Round(s.BackgroundImageOverlayOpacity * 255), 0, 245);
        SetBrush(resources, "ImageScrimBrush", Color.FromArgb(scrimAlpha, scrimBase.R, scrimBase.G, scrimBase.B));
    }

    public static uint GetAcrylicAbgrColor(SpotlightTheme theme)
    {
        Color c = ParseColor(theme.Surface.BackgroundStart, Color.FromRgb(0x1E, 0x1E, 0x24));
        byte alpha = (byte)Math.Clamp((int)(theme.Surface.Opacity * 210), 85, 225);
        return ((uint)alpha << 24) | ((uint)c.B << 16) | ((uint)c.G << 8) | c.R;
    }

    private static void SetBrush(ResourceDictionary resources, string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
    }
}
