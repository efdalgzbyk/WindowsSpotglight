using System.Windows;
using WinSpotlight.Services;

namespace WinSpotlight.Views;

public partial class UninstallDialog : Window
{
    public UninstallDialog()
    {
        InitializeComponent();

        bool canDeleteExe = UninstallerService.IsRunningFromDeployedExecutable();
        if (!canDeleteExe)
        {
            DeleteExeCheck.IsChecked = false;
            DeleteExeCheck.IsEnabled = false;
            DevModeNotice.Visibility = Visibility.Visible;
        }

        RefreshSummary();
    }

    public bool RemoveUserData => DeleteUserDataCheck.IsChecked == true;
    public bool RemoveExecutable => DeleteExeCheck.IsChecked == true && UninstallerService.IsRunningFromDeployedExecutable();

    private void OptionCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            RefreshSummary();
        }
    }

    private void RefreshSummary()
    {
        RemovalList.ItemsSource = UninstallerService.BuildRemovalSummary(RemoveUserData, RemoveExecutable);
    }

    private void Uninstall_Click(object sender, RoutedEventArgs e)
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
