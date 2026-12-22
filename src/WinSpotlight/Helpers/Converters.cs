using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using WinSpotlight.Models;

namespace WinSpotlight.Helpers;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool flag = value is bool b && b;
        if (Invert)
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is Visibility v && (Invert ? v != Visibility.Visible : v == Visibility.Visible);
    }
}

public sealed class StringNullOrEmptyToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool isEmpty = string.IsNullOrEmpty(value as string);
        bool visible = Invert ? !isEmpty : isEmpty;
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public sealed class CategoryToBadgeBackgroundConverter : IValueConverter
{
    private static readonly SolidColorBrush AppBrush = Freeze(Color.FromRgb(0x23, 0x28, 0x42));
    private static readonly SolidColorBrush CalcBrush = Freeze(Color.FromRgb(0x18, 0x33, 0x2B));
    private static readonly SolidColorBrush FileBrush = Freeze(Color.FromRgb(0x36, 0x2B, 0x1A));
    private static readonly SolidColorBrush CommandBrush = Freeze(Color.FromRgb(0x38, 0x20, 0x28));
    private static readonly SolidColorBrush WebBrush = Freeze(Color.FromRgb(0x18, 0x2E, 0x3C));
    private static readonly SolidColorBrush ClipboardBrush = Freeze(Color.FromRgb(0x2E, 0x22, 0x40));
    private static readonly SolidColorBrush WindowBrush = Freeze(Color.FromRgb(0x1A, 0x32, 0x36));
    private static readonly SolidColorBrush TerminalBrush = Freeze(Color.FromRgb(0x21, 0x33, 0x24));
    private static readonly SolidColorBrush BookmarkBrush = Freeze(Color.FromRgb(0x36, 0x23, 0x32));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is ResultCategory cat
            ? cat switch
            {
                ResultCategory.App => AppBrush,
                ResultCategory.Calculator => CalcBrush,
                ResultCategory.File => FileBrush,
                ResultCategory.Command => CommandBrush,
                ResultCategory.Web => WebBrush,
                ResultCategory.Clipboard => ClipboardBrush,
                ResultCategory.Window => WindowBrush,
                ResultCategory.Terminal => TerminalBrush,
                ResultCategory.Bookmark => BookmarkBrush,
                _ => AppBrush
            }
            : AppBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

public sealed class CategoryToBadgeForegroundConverter : IValueConverter
{
    private static readonly SolidColorBrush AppBrush = Freeze(Color.FromRgb(0x81, 0x8C, 0xF8));
    private static readonly SolidColorBrush CalcBrush = Freeze(Color.FromRgb(0x34, 0xD3, 0x99));
    private static readonly SolidColorBrush FileBrush = Freeze(Color.FromRgb(0xFB, 0xBF, 0x24));
    private static readonly SolidColorBrush CommandBrush = Freeze(Color.FromRgb(0xFB, 0x71, 0x85));
    private static readonly SolidColorBrush WebBrush = Freeze(Color.FromRgb(0x38, 0xBD, 0xF8));
    private static readonly SolidColorBrush ClipboardBrush = Freeze(Color.FromRgb(0xC0, 0x84, 0xFC));
    private static readonly SolidColorBrush WindowBrush = Freeze(Color.FromRgb(0x2D, 0xD4, 0xBF));
    private static readonly SolidColorBrush TerminalBrush = Freeze(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly SolidColorBrush BookmarkBrush = Freeze(Color.FromRgb(0xF4, 0x72, 0xB6));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return value is ResultCategory cat
            ? cat switch
            {
                ResultCategory.App => AppBrush,
                ResultCategory.Calculator => CalcBrush,
                ResultCategory.File => FileBrush,
                ResultCategory.Command => CommandBrush,
                ResultCategory.Web => WebBrush,
                ResultCategory.Clipboard => ClipboardBrush,
                ResultCategory.Window => WindowBrush,
                ResultCategory.Terminal => TerminalBrush,
                ResultCategory.Bookmark => BookmarkBrush,
                _ => AppBrush
            }
            : AppBrush;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush Freeze(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

public sealed class ArmedToSubtitleBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush WarningBrush = CreateWarningBrush();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is true)
        {
            return WarningBrush;
        }

        return Application.Current?.TryFindResource("SecondaryTextBrush") ?? Brushes.Gray;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush CreateWarningBrush()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0xFB, 0x71, 0x85));
        brush.Freeze();
        return brush;
    }
}

public sealed class DoubleToCornerRadiusConverter : IValueConverter
{
    public bool BottomOnly { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double radius = value is double d ? Math.Max(0, d) : 14.0;
        if (BottomOnly)
        {
            double inner = Math.Max(0, radius - 1.0);
            return new CornerRadius(0, 0, inner, inner);
        }

        return new CornerRadius(radius);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
