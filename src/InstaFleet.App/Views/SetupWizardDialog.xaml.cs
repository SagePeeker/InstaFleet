using System.Windows;
using System.Windows.Media;
using InstaFleet.App.ViewModels;

namespace InstaFleet.App.Views;

public partial class SetupWizardDialog : Window
{
    private readonly MainViewModel _vm;
    private int _step = 1;

    public SetupWizardDialog(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;

        WinRedirectText.Text = vm.OAuthRedirectUriDisplay;
        FbAppIdBox.Text = vm.Settings.MetaAppId;
        IgAppIdBox.Text = vm.Settings.InstagramAppId;
        FbSecretStatus.Text = vm.MetaAppSecretStatus;
        IgSecretStatus.Text = vm.InstagramAppSecretStatus;
        DontShowAgainCheck.IsChecked = vm.Settings.HasCompletedSetupWizard || true;
        RefreshFfmpegLabel();
        UpdateStepUi();
    }

    private void UpdateStepUi()
    {
        Step1Panel.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
        Step4Panel.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;

        StepProgress.Value = _step;
        StepBadgeText.Text = $"Step {_step} of 4";
        BackBtn.IsEnabled = _step > 1;
        NextBtn.Visibility = _step < 4 ? Visibility.Visible : Visibility.Collapsed;
        FinishBtn.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshFfmpegLabel()
    {
        _vm.RefreshFfmpegStatus();
        FfmpegStatusLabel.Text = _vm.FfmpegStatusText;
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (_step > 1) _step--;
        UpdateStepUi();
    }

    private async void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_step == 3)
        {
            await SaveCredsInternalAsync(silentIfEmpty: true);
        }
        if (_step < 4) _step++;
        if (_step == 4) RefreshFfmpegLabel();
        UpdateStepUi();
    }

    private void OnOpenMetaPortalClick(object sender, RoutedEventArgs e)
    {
        _vm.OpenMetaDevelopersPortal();
    }

    private void OnOpenGuideClick(object sender, RoutedEventArgs e)
    {
        _vm.OpenSetupGuide();
    }

    private void OnCopyWinRedirectClick(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_vm.OAuthRedirectUriDisplay);
        ShowStatus("Copied Windows Redirect URI to clipboard.", false);
    }

    private void OnCopyHttpsRedirectClick(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText("https://localhost/instafleet-callback");
        ShowStatus("Copied HTTPS Redirect URI to clipboard.", false);
    }

    private async void OnSaveCredsClick(object sender, RoutedEventArgs e)
    {
        await SaveCredsInternalAsync(silentIfEmpty: false);
    }

    private async Task SaveCredsInternalAsync(bool silentIfEmpty)
    {
        var hasInput = !string.IsNullOrWhiteSpace(FbAppIdBox.Text) ||
                       !string.IsNullOrWhiteSpace(FbSecretBox.Password) ||
                       !string.IsNullOrWhiteSpace(IgAppIdBox.Text) ||
                       !string.IsNullOrWhiteSpace(IgSecretBox.Password);
        if (!hasInput)
        {
            if (!silentIfEmpty)
                ShowStatus("Nothing to save — enter an App ID/Secret or click Next to skip.", true);
            return;
        }
        try
        {
            await _vm.SaveWizardAppCredentialsAsync(
                IgAppIdBox.Text, IgSecretBox.Password,
                FbAppIdBox.Text, FbSecretBox.Password);
            FbSecretBox.Clear();
            IgSecretBox.Clear();
            FbSecretStatus.Text = _vm.MetaAppSecretStatus;
            IgSecretStatus.Text = _vm.InstagramAppSecretStatus;
            ShowStatus("Saved & encrypted credentials securely with Windows DPAPI.", false);
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
        }
    }

    private void OnConnectAccountsClick(object sender, RoutedEventArgs e)
    {
        var dlg = new AddAccountDialog(_vm) { Owner = this };
        dlg.ShowDialog();
    }

    private void OnInstallFfmpegClick(object sender, RoutedEventArgs e)
    {
        _vm.InstallFfmpegViaWinget();
        ShowStatus("Opened PowerShell to install FFmpeg via winget. Once it finishes, click Re-check.", false);
    }

    private void OnRecheckFfmpegClick(object sender, RoutedEventArgs e)
    {
        RefreshFfmpegLabel();
        ShowStatus(_vm.IsFfmpegAvailable ? "FFmpeg detected and ready for video overlays!" : "FFmpeg not found yet. Finish winget install and click Re-check.", !_vm.IsFfmpegAvailable);
    }

    private async void OnFinishClick(object sender, RoutedEventArgs e)
    {
        await _vm.MarkSetupWizardCompletedAsync(DontShowAgainCheck.IsChecked == true);
        DialogResult = true;
        Close();
    }

    private void ShowStatus(string message, bool isError)
    {
        StatusBanner.Visibility = Visibility.Visible;
        StatusText.Text = message;
        StatusText.Foreground = isError
            ? new SolidColorBrush(Color.FromRgb(0xFF, 0xA1, 0x98))
            : new SolidColorBrush(Color.FromRgb(0x7E, 0xE7, 0x87));
    }
}
