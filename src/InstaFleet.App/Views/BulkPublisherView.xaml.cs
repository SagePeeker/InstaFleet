using System.Windows;
using System.Windows.Controls;
using InstaFleet.App.ViewModels;
using Microsoft.Win32;

namespace InstaFleet.App.Views;

public partial class BulkPublisherView : UserControl
{
    public BulkPublisherView()
    {
        InitializeComponent();
    }

    private void OnBrowseFileClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var ofd = new OpenFileDialog
        {
            Title = "Select video or image to publish",
            Filter = "Media Files (*.mp4;*.mov;*.jpg;*.jpeg;*.png)|*.mp4;*.mov;*.jpg;*.jpeg;*.png|Video Files (*.mp4;*.mov)|*.mp4;*.mov|Images (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png"
        };
        if (ofd.ShowDialog() == true)
        {
            vm.PublisherLocalFile = ofd.FileName;
        }
    }

    private void OnBrowseOverlayImageClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var ofd = new OpenFileDialog
        {
            Title = "Select PNG/JPG overlay frame or logo",
            Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"
        };
        if (ofd.ShowDialog() == true)
        {
            vm.OverlayCustomImagePath = ofd.FileName;
        }
    }

    private void OnClearOverlayImageClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        vm.OverlayCustomImagePath = string.Empty;
    }

    private async void OnExportOverlayPngClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var sfd = new SaveFileDialog
        {
            Title = "Export 1080x1920 Overlay PNG Preview",
            Filter = "PNG Image (*.png)|*.png",
            FileName = $"instafleet_overlay_preview_{DateTime.Now:yyyyMMdd_HHmm}.png"
        };
        if (sfd.ShowDialog() != true) return;
        await vm.ExportOverlayPreviewPngAsync(sfd.FileName);
    }
}
