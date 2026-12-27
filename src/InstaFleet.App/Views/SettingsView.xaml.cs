using System.IO;
using System.Windows;
using System.Windows.Controls;
using InstaFleet.App.ViewModels;
using Microsoft.Win32;

namespace InstaFleet.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
    }

    private void OnBrowseFfmpegClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var ofd = new OpenFileDialog
        {
            Title = "Locate ffmpeg.exe",
            Filter = "FFmpeg Executable (ffmpeg.exe)|ffmpeg.exe|Executables (*.exe)|*.exe"
        };
        if (ofd.ShowDialog() == true)
        {
            vm.Settings.FfmpegPath = ofd.FileName;
            vm.RefreshFfmpegStatus();
            _ = vm.SaveStateAsync();
        }
    }

    private void OnExportSyncFileClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var sfd = new SaveFileDialog
        {
            Title = "Export Encrypted Sync File (.ifsync)",
            Filter = "InstaFleet Sync File (*.ifsync)|*.ifsync",
            FileName = $"instafleet_sync_{DateTime.Now:yyyyMMdd_HHmm}.ifsync"
        };
        if (sfd.ShowDialog() != true) return;
        var env = vm.ExportEncryptedSyncEnvelope();
        File.WriteAllText(sfd.FileName, env);
        vm.ShowToast($"Exported AES-256-GCM encrypted sync file: {Path.GetFileName(sfd.FileName)}.");
    }

    private async void OnImportSyncFileClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var ofd = new OpenFileDialog
        {
            Title = "Import Encrypted Sync File (.ifsync)",
            Filter = "InstaFleet Sync File (*.ifsync)|*.ifsync|All Files (*.*)|*.*"
        };
        if (ofd.ShowDialog() != true) return;
        try
        {
            var env = File.ReadAllText(ofd.FileName);
            await vm.ImportEncryptedSyncEnvelopeAsync(env);
        }
        catch (Exception ex)
        {
            vm.ShowToast($"Sync import failed: {ex.Message}", true);
        }
    }
}
