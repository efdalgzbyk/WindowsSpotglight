using System;
using System.Windows;
using System.Windows.Media;
using WinSpotlight.Models;
using WinSpotlight.Services;

namespace WinSpotlight.Views;

public partial class ThemeInstallDialog : Window
{
    public ThemeInstallDialog(SpotlightTheme theme, string sourceDescription)
    {
        InitializeComponent();

        SourceLabel.Text = sourceDescription;
        ThemeTitleText.Text = theme.Name;
        ThemeMetaText.Text = $"by {theme.Author}  ·  Category: {theme.Category}  ·  Layout: {theme.Layout.Mode}";
        ThemeDetailsText.Text =
            $"Width: {(int)theme.Layout.Width}px  ·  Radius: {(int)theme.Layout.CornerRadius}px  ·  Font: {theme.Typography.FontFamily}  ·  Animation: {theme.Motion.OpenAnimation}";

        SwatchCard.Background = ThemeService.CreateCardBackgroundBrush(theme);
        SwatchCard.BorderBrush = ThemeService.CreateCardBorderBrush(theme);
        ThemeTitleText.Foreground = new SolidColorBrush(ThemeService.ParseColor(theme.Colors.PrimaryText, Colors.White));
        ThemeMetaText.Foreground = new SolidColorBrush(ThemeService.ParseColor(theme.Colors.Accent, Color.FromRgb(99, 102, 241)));
        ThemeDetailsText.Foreground = new SolidColorBrush(ThemeService.ParseColor(theme.Colors.SecondaryText, Colors.LightGray));

        if (!string.IsNullOrWhiteSpace(theme.Surface.BackgroundImage))
        {
            ImageNoteText.Visibility = Visibility.Visible;
            ImageNoteText.Text = theme.Surface.BackgroundImage.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? $"Note: This theme loads an external HTTPS backdrop image ({theme.Surface.BackgroundImage})."
                : "Note: This theme includes a custom background image.";
        }
    }

    private void Install_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
