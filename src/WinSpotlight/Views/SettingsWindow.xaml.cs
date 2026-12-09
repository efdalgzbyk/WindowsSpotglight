using System;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using WinSpotlight.Models;
using WinSpotlight.ViewModels;
using Forms = System.Windows.Forms;

namespace WinSpotlight.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;
    private readonly Action<AppSettings> _onSave;

    public SettingsWindow(SettingsViewModel viewModel, Action<AppSettings> onSave)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _onSave = onSave;
        DataContext = _viewModel;
    }

    private void ImportThemeButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import WinSpotlight Theme (.wstheme)",
            Filter = "WinSpotlight Theme (*.wstheme;*.json)|*.wstheme;*.json|All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FileName))
        {
            _viewModel.TryImportThemeFile(dialog.FileName);
        }
    }

    private void ExportThemeButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export WinSpotlight Theme (.wstheme)",
            Filter = "WinSpotlight Theme (*.wstheme)|*.wstheme|JSON (*.json)|*.json",
            FileName = $"{SpotlightTheme.Slugify(_viewModel.ThemeName)}.wstheme"
        };

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FileName))
        {
            _viewModel.ExportActiveThemeToFile(dialog.FileName);
        }
    }

    private void BrowseImageButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose Background Image (Anime, Car, Gaming, Wallpaper)",
            Filter = "Images (*.jpg;*.jpeg;*.png;*.webp;*.bmp)|*.jpg;*.jpeg;*.png;*.webp;*.bmp|All Files (*.*)|*.*"
        };

        if (dialog.ShowDialog(this) == true && !string.IsNullOrWhiteSpace(dialog.FileName))
        {
            _viewModel.BackgroundImage = dialog.FileName;
            _viewModel.StatusMessage = $"Selected backdrop: {Path.GetFileName(dialog.FileName)}";
        }
    }

    private void AddFolderButton_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Select a folder to index in WinSpotlight",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };

        if (dialog.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
        {
            _viewModel.AddCustomFolder(dialog.SelectedPath);
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }

        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;

        string first = files[0];
        string ext = Path.GetExtension(first).ToLowerInvariant();
        if (ext is ".wstheme" or ".json")
        {
            _viewModel.TryImportThemeFile(first);
        }
        else if (ext is ".jpg" or ".jpeg" or ".png" or ".webp" or ".bmp")
        {
            _viewModel.BackgroundImage = first;
            _viewModel.ActiveTab = "Customize";
            _viewModel.StatusMessage = $"Applied dropped image: {Path.GetFileName(first)}";
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        AppSettings updated = _viewModel.BuildSettings();
        _onSave(updated);
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
