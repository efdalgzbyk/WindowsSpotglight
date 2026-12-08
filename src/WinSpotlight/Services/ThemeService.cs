using System;
using System.Windows;
using System.Windows.Media;
using WinSpotlight.Models;

namespace WinSpotlight.Services;

public sealed record ThemePalette(
    Color CardBase,
    Color FooterBase,
    Color Border,
    Color Divider,
    Color PrimaryText,
    Color SecondaryText,
    Color MutedText,
    Color ItemHover,
    Color ItemSelected,
    Color ItemSelectedBorder,
    Color KeycapBg,
    Color KeycapBorder,
    Color KeycapText,
    Color ClearBg,
    Color ScrollThumb);

/// <summary>
/// Dynamically updates WPF resource brushes and computes DWM Acrylic ABGR tints from AppSettings.
/// </summary>
public static class ThemeService
{
    public static ThemePalette GetPalette(string preset)
    {
        return preset switch
        {
            "Obsidian" => new ThemePalette(
                CardBase: Color.FromRgb(0x11, 0x11, 0x15),
                FooterBase: Color.FromRgb(0x0B, 0x0B, 0x0E),
                Border: Color.FromRgb(0x27, 0x27, 0x2F),
                Divider: Color.FromRgb(0x20, 0x20, 0x28),
                PrimaryText: Color.FromRgb(0xF8, 0xF8, 0xFA),
                SecondaryText: Color.FromRgb(0x88, 0x88, 0x96),
                MutedText: Color.FromRgb(0x52, 0x52, 0x5E),
                ItemHover: Color.FromRgb(0x1B, 0x1B, 0x22),
                ItemSelected: Color.FromRgb(0x22, 0x22, 0x2C),
                ItemSelectedBorder: Color.FromRgb(0x36, 0x36, 0x45),
                KeycapBg: Color.FromRgb(0x1C, 0x1C, 0x24),
                KeycapBorder: Color.FromRgb(0x2E, 0x2E, 0x38),
                KeycapText: Color.FromRgb(0x9A, 0x9A, 0xA8),
                ClearBg: Color.FromRgb(0x22, 0x22, 0x2B),
                ScrollThumb: Color.FromRgb(0x36, 0x36, 0x42)),

            "Nord" => new ThemePalette(
                CardBase: Color.FromRgb(0x1E, 0x24, 0x30),
                FooterBase: Color.FromRgb(0x18, 0x1D, 0x27),
                Border: Color.FromRgb(0x35, 0x3F, 0x52),
                Divider: Color.FromRgb(0x2B, 0x34, 0x45),
                PrimaryText: Color.FromRgb(0xEC, 0xEF, 0xF4),
                SecondaryText: Color.FromRgb(0x9A, 0xA7, 0xBD),
                MutedText: Color.FromRgb(0x69, 0x76, 0x8E),
                ItemHover: Color.FromRgb(0x27, 0x30, 0x40),
                ItemSelected: Color.FromRgb(0x2E, 0x38, 0x4B),
                ItemSelectedBorder: Color.FromRgb(0x46, 0x54, 0x6E),
                KeycapBg: Color.FromRgb(0x26, 0x2E, 0x3E),
                KeycapBorder: Color.FromRgb(0x3B, 0x46, 0x5C),
                KeycapText: Color.FromRgb(0xB4, 0xC0, 0xD4),
                ClearBg: Color.FromRgb(0x2B, 0x34, 0x45),
                ScrollThumb: Color.FromRgb(0x43, 0x4F, 0x66)),

            "Light" => new ThemePalette(
                CardBase: Color.FromRgb(0xF6, 0xF7, 0xFA),
                FooterBase: Color.FromRgb(0xEC, 0xEE, 0xF4),
                Border: Color.FromRgb(0xD5, 0xD8, 0xE2),
                Divider: Color.FromRgb(0xE2, 0xE4, 0xEC),
                PrimaryText: Color.FromRgb(0x18, 0x18, 0x1F),
                SecondaryText: Color.FromRgb(0x5E, 0x62, 0x72),
                MutedText: Color.FromRgb(0x8E, 0x93, 0xA4),
                ItemHover: Color.FromRgb(0xEB, 0xED, 0xF4),
                ItemSelected: Color.FromRgb(0xE2, 0xE6, 0xF2),
                ItemSelectedBorder: Color.FromRgb(0xC4, 0xCA, 0xDC),
                KeycapBg: Color.FromRgb(0xE6, 0xE8, 0xF0),
                KeycapBorder: Color.FromRgb(0xCC, 0xD0, 0xDC),
                KeycapText: Color.FromRgb(0x4C, 0x50, 0x60),
                ClearBg: Color.FromRgb(0xE2, 0xE5, 0xEE),
                ScrollThumb: Color.FromRgb(0xBC, 0xC2, 0xD2)),

            _ => new ThemePalette( // Midnight (default)
                CardBase: Color.FromRgb(0x1E, 0x1E, 0x22),
                FooterBase: Color.FromRgb(0x17, 0x17, 0x1B),
                Border: Color.FromRgb(0x33, 0x33, 0x3A),
                Divider: Color.FromRgb(0x2A, 0x2A, 0x32),
                PrimaryText: Color.FromRgb(0xF4, 0xF4, 0xF6),
                SecondaryText: Color.FromRgb(0x8E, 0x8E, 0x98),
                MutedText: Color.FromRgb(0x5D, 0x5D, 0x68),
                ItemHover: Color.FromRgb(0x26, 0x26, 0x2E),
                ItemSelected: Color.FromRgb(0x2D, 0x2D, 0x38),
                ItemSelectedBorder: Color.FromRgb(0x42, 0x42, 0x52),
                KeycapBg: Color.FromRgb(0x26, 0x26, 0x2E),
                KeycapBorder: Color.FromRgb(0x3A, 0x3A, 0x44),
                KeycapText: Color.FromRgb(0xA1, 0xA1, 0xAA),
                ClearBg: Color.FromRgb(0x2A, 0x2A, 0x32),
                ScrollThumb: Color.FromRgb(0x3F, 0x3F, 0x4A))
        };
    }

    public static Color ParseAccent(string hex)
    {
        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color parsed)
            {
                return parsed;
            }
        }
        catch
        {
            // Fallback to Indigo
        }

        return Color.FromRgb(0x63, 0x66, 0xF1);
    }

    public static void ApplyToResources(ResourceDictionary resources, AppSettings settings)
    {
        ThemePalette palette = GetPalette(settings.ThemePreset);
        Color accent = ParseAccent(settings.AccentColorHex);

        // When DWM Acrylic is active, keep WPF card fill very light so the frosted blur shines through cleanly
        byte cardAlpha = settings.EnableAcrylicBlur
            ? (byte)Math.Clamp((int)(settings.BackgroundOpacity * 70), 18, 95)
            : (byte)Math.Clamp((int)(settings.BackgroundOpacity * 255), 140, 255);

        byte footerAlpha = settings.EnableAcrylicBlur
            ? (byte)Math.Clamp((int)(settings.BackgroundOpacity * 105), 35, 130)
            : (byte)Math.Clamp((int)(Math.Min(1.0, settings.BackgroundOpacity + 0.04) * 255), 160, 255);

        SetBrush(resources, "CardBackgroundBrush", Color.FromArgb(cardAlpha, palette.CardBase.R, palette.CardBase.G, palette.CardBase.B));
        SetBrush(resources, "CardFooterBrush", Color.FromArgb(footerAlpha, palette.FooterBase.R, palette.FooterBase.G, palette.FooterBase.B));
        SetBrush(resources, "CardBorderBrush", palette.Border);
        SetBrush(resources, "DividerBrush", palette.Divider);
        SetBrush(resources, "PrimaryTextBrush", palette.PrimaryText);
        SetBrush(resources, "SecondaryTextBrush", palette.SecondaryText);
        SetBrush(resources, "MutedTextBrush", palette.MutedText);
        SetBrush(resources, "AccentBrush", accent);
        SetBrush(resources, "ItemHoverBrush", Color.FromArgb(settings.EnableAcrylicBlur ? (byte)165 : (byte)255, palette.ItemHover.R, palette.ItemHover.G, palette.ItemHover.B));
        SetBrush(resources, "ItemSelectedBrush", Color.FromArgb(settings.EnableAcrylicBlur ? (byte)200 : (byte)255, palette.ItemSelected.R, palette.ItemSelected.G, palette.ItemSelected.B));
        SetBrush(resources, "ItemSelectedBorderBrush", palette.ItemSelectedBorder);
        SetBrush(resources, "KeycapBackgroundBrush", palette.KeycapBg);
        SetBrush(resources, "KeycapBorderBrush", palette.KeycapBorder);
        SetBrush(resources, "KeycapTextBrush", palette.KeycapText);
        SetBrush(resources, "ClearButtonBackgroundBrush", palette.ClearBg);
        SetBrush(resources, "ScrollThumbBrush", palette.ScrollThumb);
    }

    /// <summary>
    /// Computes ABGR uint color for Win32 ACCENT_ENABLE_ACRYLICBLURBEHIND.
    /// </summary>
    public static uint GetAcrylicAbgrColor(AppSettings settings)
    {
        ThemePalette palette = GetPalette(settings.ThemePreset);
        byte alpha = (byte)Math.Clamp((int)(settings.BackgroundOpacity * 210), 85, 225);
        return ((uint)alpha << 24) | ((uint)palette.CardBase.B << 16) | ((uint)palette.CardBase.G << 8) | palette.CardBase.R;
    }

    private static void SetBrush(ResourceDictionary resources, string key, Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        resources[key] = brush;
    }
}
