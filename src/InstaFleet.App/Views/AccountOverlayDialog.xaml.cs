using System.Globalization;
using System.IO;
using System.Windows;
using InstaFleet.App.Services;
using InstaFleet.App.ViewModels;
using InstaFleet.Core.Models;
using InstaFleet.Core.Services;
using Microsoft.Win32;

namespace InstaFleet.App.Views;

public partial class AccountOverlayDialog : Window
{
    private readonly MainViewModel _vm;
    private readonly InstagramAccount _account;
    private bool _loading = true;

    public AccountOverlayDialog(MainViewModel vm, InstagramAccount account)
    {
        InitializeComponent();
        _vm = vm;
        _account = account;
        HeaderTitle.Text = $"Overlay for {account.Handle}";

        var seed = account.OverlayOverride?.Clone() ?? vm.GlobalOverlay.Clone();
        seed.Enabled = true;

        LayoutCombo.SelectedIndex = seed.LayoutMode == OverlayLayoutMode.FloatOverVideo ? 1 : 0;
        PaddingBox.Text = seed.FramePaddingPx.ToString();
        HeadingBox.Text = seed.HeadingText;
        ShowAccountBarCheck.IsChecked = seed.ShowAccountBar;
        AccountLabelBox.Text = seed.AccountLabelTemplate;
        ShowFollowCtaCheck.IsChecked = seed.ShowFollowCta;
        FollowCtaBox.Text = seed.FollowCtaText;
        ImagePathBox.Text = seed.CustomOverlayImagePath;
        FullFrameCheck.IsChecked = seed.CustomImageFullFrame;
        CornerCombo.SelectedIndex = (int)seed.CustomImageCorner;
        LogoSizeBox.Text = seed.CustomLogoSizePx.ToString();
        OpacityBox.Text = seed.CustomImageOpacity.ToString("0.##", CultureInfo.InvariantCulture);
        FrameBgBox.Text = seed.FrameBackgroundHex;
        BorderColorBox.Text = seed.FrameBorderColorHex;
        AccentBox.Text = seed.AccentColorHex;
        TextColorBox.Text = seed.TextColorHex;

        if (account.OverlayOverride is null) ModeInherit.IsChecked = true;
        else if (!account.OverlayOverride.Enabled) ModeDisable.IsChecked = true;
        else ModeCustom.IsChecked = true;

        _loading = false;
        UpdatePreview();
    }

    private OverlayConfig ReadFormConfig()
    {
        int.TryParse(PaddingBox.Text, out var pad);
        int.TryParse(LogoSizeBox.Text, out var logoSize);
        double.TryParse(OpacityBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var opacity);
        if (opacity <= 0) opacity = 0.95;

        return new OverlayConfig
        {
            Enabled = true,
            LayoutMode = LayoutCombo.SelectedIndex == 1 ? OverlayLayoutMode.FloatOverVideo : OverlayLayoutMode.FramedBorder,
            FramePaddingPx = Math.Clamp(pad, 0, 240),
            HeadingText = HeadingBox.Text,
            ShowAccountBar = ShowAccountBarCheck.IsChecked == true,
            AccountLabelTemplate = AccountLabelBox.Text,
            ShowFollowCta = ShowFollowCtaCheck.IsChecked == true,
            FollowCtaText = FollowCtaBox.Text,
            CustomOverlayImagePath = ImagePathBox.Text.Trim(),
            CustomImageFullFrame = FullFrameCheck.IsChecked == true,
            CustomImageCorner = (OverlayCorner)Math.Clamp(CornerCombo.SelectedIndex, 0, 3),
            CustomLogoSizePx = logoSize <= 0 ? 130 : Math.Clamp(logoSize, 36, 640),
            CustomImageOpacity = Math.Clamp(opacity, 0.05, 1.0),
            FrameBackgroundHex = FrameBgBox.Text,
            FrameBorderColorHex = BorderColorBox.Text,
            AccentColorHex = AccentBox.Text,
            TextColorHex = TextColorBox.Text
        };
    }

    private void OnFieldChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        UpdatePreview();
    }

    private void OnFieldChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (_loading) return;
        UpdatePreview();
    }

    private void OnFieldChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loading) return;
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        var isCustom = ModeCustom.IsChecked == true;
        CustomPanel.IsEnabled = isCustom;
        CustomPanel.Opacity = isCustom ? 1.0 : 0.45;

        if (ModeDisable.IsChecked == true)
        {
            PreviewImage.Source = null;
            PreviewCaption.Text = $"Overlays disabled for {_account.Handle}.";
            ValidationText.Text = string.Empty;
            return;
        }

        var cfg = isCustom ? ReadFormConfig() : _vm.GlobalOverlay.Clone();
        cfg.Enabled = true;
        var val = OverlayConfigResolver.Validate(cfg);
        ValidationText.Text = string.Join(" • ", val.Errors.Concat(val.Warnings));

        var resolved = OverlayConfigResolver.Resolve(cfg, false, _account, 0);
        if (resolved is not null)
        {
            PreviewImage.Source = WpfOverlayRenderer.RenderPreviewBitmap(resolved, 244);
            PreviewCaption.Text = isCustom
                ? $"Custom override active for {_account.Handle}"
                : $"Previewing inherited global overlay for {_account.Handle}";
        }
    }

    private void OnBrowseImageClick(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog
        {
            Title = "Choose PNG/JPG overlay, frame, or logo",
            Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg"
        };
        if (ofd.ShowDialog() == true)
        {
            ImagePathBox.Text = ofd.FileName;
        }
    }

    private void OnClearImageClick(object sender, RoutedEventArgs e)
    {
        ImagePathBox.Text = string.Empty;
    }

    private async void OnExportPngClick(object sender, RoutedEventArgs e)
    {
        var cfg = ModeCustom.IsChecked == true ? ReadFormConfig() : _vm.GlobalOverlay.Clone();
        cfg.Enabled = true;
        var resolved = OverlayConfigResolver.Resolve(cfg, false, _account, 0);
        if (resolved is null) return;

        var sfd = new SaveFileDialog
        {
            Filter = "PNG Image (*.png)|*.png",
            FileName = $"overlay_{_account.Username}.png"
        };
        if (sfd.ShowDialog() != true) return;
        await new WpfOverlayRenderer().RenderOverlayPngAsync(resolved, sfd.FileName, CancellationToken.None);
        _vm.ShowToast($"Saved 1080×1920 overlay PNG to {Path.GetFileName(sfd.FileName)}.");
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        OverlayConfig? result = null;
        if (ModeDisable.IsChecked == true)
        {
            result = new OverlayConfig { Enabled = false };
        }
        else if (ModeCustom.IsChecked == true)
        {
            result = ReadFormConfig();
            var val = OverlayConfigResolver.Validate(result);
            if (!val.IsValid)
            {
                ValidationText.Text = string.Join(" • ", val.Errors);
                return;
            }
        }

        await _vm.SaveAccountOverlayOverrideAsync(_account, result);
        DialogResult = true;
        Close();
    }
}
