using System.IO;
using System.Windows;
using System.Windows.Controls;
using InstaFleet.App.ViewModels;
using Microsoft.Win32;

namespace InstaFleet.App.Views;

public partial class JobMonitorView : UserControl
{
    public JobMonitorView()
    {
        InitializeComponent();
    }

    private void OnExportCampaignCsvClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.SelectedCampaign is null) return;
        var sfd = new SaveFileDialog
        {
            Filter = "CSV File (*.csv)|*.csv",
            FileName = $"instafleet_campaign_{DateTime.Now:yyyyMMdd_HHmm}.csv",
            Title = "Export Campaign Job Ledger CSV"
        };
        if (sfd.ShowDialog() != true) return;
        File.WriteAllText(sfd.FileName, vm.ExportSelectedCampaignCsvContent());
        vm.ShowToast($"Exported campaign ledger to {Path.GetFileName(sfd.FileName)}.");
    }
}
