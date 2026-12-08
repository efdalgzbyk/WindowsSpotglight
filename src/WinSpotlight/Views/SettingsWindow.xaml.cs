using System;
using System.Windows;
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
