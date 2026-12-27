using System.IO;
using System.Windows;
using System.Windows.Controls;
using InstaFleet.App.ViewModels;
using Microsoft.Win32;

namespace InstaFleet.App.Views;

public partial class AccountsView : UserControl
{
    public AccountsView()
    {
        InitializeComponent();
    }

    private void OnAddAccountClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var dlg = new AddAccountDialog(vm) { Owner = Window.GetWindow(this) };
        dlg.ShowDialog();
    }

    private void OnImportCsvClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var dlg = new ImportCsvDialog(vm) { Owner = Window.GetWindow(this) };
        dlg.ShowDialog();
    }

    private void OnExportCsvClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var sfd = new SaveFileDialog
        {
            Filter = "CSV File (*.csv)|*.csv",
            FileName = $"instafleet_accounts_{DateTime.Now:yyyyMMdd_HHmm}.csv",
            Title = "Export Accounts Summary CSV (tokens excluded)"
        };
        if (sfd.ShowDialog() != true) return;
        File.WriteAllText(sfd.FileName, vm.ExportAccountsCsvContent());
        vm.ShowToast($"Exported accounts summary to {Path.GetFileName(sfd.FileName)} (no access tokens included).");
    }

    private void OnCustomizeOverlayClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.SelectedAccount is null) return;
        var dlg = new AccountOverlayDialog(vm, vm.SelectedAccount) { Owner = Window.GetWindow(this) };
        dlg.ShowDialog();
    }
}
