using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using InstaFleet.App.ViewModels;
using InstaFleet.Core.Services;

namespace InstaFleet.App.Views;

public partial class SetupWizardDialog : Window
{
    private readonly MainViewModel _vm;
    private int _step = 1;
    private string _selectedMode = "UNIFIED";
    private bool _isInitializing = true;

    public SetupWizardDialog(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;

        _selectedMode = string.IsNullOrWhiteSpace(vm.Settings.PreferredSetupMode) ? "UNIFIED" : vm.Settings.PreferredSetupMode.ToUpperInvariant();
        RadioUnified.IsChecked = _selectedMode == "UNIFIED";
        RadioFb.IsChecked = _selectedMode == "FB";
        RadioIg.IsChecked = _selectedMode == "IG";
        RadioTokens.IsChecked = _selectedMode == "TOKENS";

        GraphVersionBox.Text = string.IsNullOrWhiteSpace(vm.Settings.GraphApiVersion) ? "v27.0" : vm.Settings.GraphApiVersion;
        ConfigIdBox.Text = vm.Settings.UnifiedLoginConfigId;
        FbAppIdBox.Text = vm.Settings.MetaAppId;
        IgAppIdBox.Text = vm.Settings.InstagramAppId;
        WizardRedirectBox.Text = string.IsNullOrWhiteSpace(vm.Settings.CustomOAuthRedirectUri)
            ? "https://localhost/instafleet-callback"
            : vm.Settings.CustomOAuthRedirectUri;
        FbSecretStatus.Text = vm.MetaAppSecretStatus;
        IgSecretStatus.Text = vm.InstagramAppSecretStatus;
        DontShowAgainCheck.IsChecked = vm.Settings.HasCompletedSetupWizard;

        _isInitializing = false;
        HighlightSelectedCard();
        ApplyModeCustomization();
        RefreshReadinessChecklist();
        UpdateStepUi();
    }

    private void OnUnifiedCardClick(object sender, MouseButtonEventArgs e) { RadioUnified.IsChecked = true; }
    private void OnFbCardClick(object sender, MouseButtonEventArgs e) { RadioFb.IsChecked = true; }
    private void OnIgCardClick(object sender, MouseButtonEventArgs e) { RadioIg.IsChecked = true; }
    private void OnTokensCardClick(object sender, MouseButtonEventArgs e) { RadioTokens.IsChecked = true; }

    private void OnModeRadioChanged(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        if (RadioUnified.IsChecked == true) _selectedMode = "UNIFIED";
        else if (RadioFb.IsChecked == true) _selectedMode = "FB";
        else if (RadioIg.IsChecked == true) _selectedMode = "IG";
        else if (RadioTokens.IsChecked == true) _selectedMode = "TOKENS";

        HighlightSelectedCard();
        ApplyModeCustomization();
    }

    private void HighlightSelectedCard()
    {
        var dim = (Brush)FindResource("BorderStrong");
        var pink = (Brush)FindResource("AccentPink");
        var blue = (Brush)FindResource("InfoBrush");
        var teal = (Brush)FindResource("TealBrush");
        var green = (Brush)FindResource("SuccessBrush");

        SetCardBorder(CardUnified, _selectedMode == "UNIFIED", pink, dim);
        SetCardBorder(CardFb, _selectedMode == "FB", blue, dim);
        SetCardBorder(CardIg, _selectedMode == "IG", teal, dim);
        SetCardBorder(CardTokens, _selectedMode == "TOKENS", green, dim);
    }

    private static void SetCardBorder(Border card, bool selected, Brush active, Brush inactive)
    {
        card.BorderBrush = selected ? active : inactive;
        card.BorderThickness = selected ? new Thickness(2) : new Thickness(1);
    }

    private void ApplyModeCustomization()
    {
        switch (_selectedMode)
        {
            case "UNIFIED":
                Step2Title.Text = "Meta Unified Login Checklist (Recommended)";
                Step2Intro.Text = "Creates a never-expiring System User token via Meta Business Portfolio — works for 1 to 500 accounts plus local video overlays.";
                ChkPortfolio.IsEnabled = true;
                FbCredCard.Opacity = 1.0;
                IgCredCard.Opacity = 0.65;
                break;
            case "FB":
                Step2Title.Text = "Classic Facebook Page Login Checklist";
                Step2Intro.Text = "Link your Instagram Business accounts to Facebook Pages — one token auto-imports 100–500+ linked accounts.";
                ChkPortfolio.IsEnabled = true;
                FbCredCard.Opacity = 1.0;
                IgCredCard.Opacity = 0.65;
                break;
            case "IG":
                Step2Title.Text = "Instagram Login Checklist (No Business Portfolio)";
                Step2Intro.Text = "Uses graph.instagram.com with 60-day tokens and public HTTPS media URLs.";
                ChkPortfolio.IsEnabled = false;
                FbCredCard.Opacity = 0.65;
                IgCredCard.Opacity = 1.0;
                break;
            default:
                Step2Title.Text = "Already Have Tokens — Quick Check";
                Step2Intro.Text = "You can skip Meta Developer setup and go straight to pasting 1 or 10–500 tokens on the final step!";
                FbCredCard.Opacity = 0.7;
                IgCredCard.Opacity = 0.7;
                break;
        }
    }

    private void UpdateStepUi()
    {
        Step1Panel.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
        Step4Panel.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;

        StepProgress.Value = _step;
        StepBadgeText.Text = $"Step {_step} of 4";
        StepSubtitleText.Text = _step switch
        {
            1 => "Pick how you want to connect your Instagram accounts",
            2 => "Complete your quick Meta Developer checklist & Redirect URL",
            3 => "Save & encrypt your App ID, Secret, Config ID & API version",
            _ => "Verify readiness, connect accounts & confirm upgrade protection"
        };

        BackBtn.IsEnabled = _step > 1;
        NextBtn.Visibility = _step < 4 ? Visibility.Visible : Visibility.Collapsed;
        NextBtn.Content = (_step == 1 && _selectedMode == "TOKENS") ? "Skip to Connect →" : "Next →";
        FinishBtn.Visibility = _step == 4 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshReadinessChecklist()
    {
        _vm.RefreshFfmpegStatus();
        var green = (Brush)FindResource("SuccessBrush");
        var amber = (Brush)FindResource("WarningBrush");

        var ver = _vm.Settings.GraphApiVersion;
        StatusGraphVer.Text = $"✓ Graph API Version: {ver} (typo-checked)";
        StatusGraphVer.Foreground = green;

        var hasFb = !string.IsNullOrWhiteSpace(_vm.Settings.MetaAppId) && _vm.MetaAppSecretStatus.Contains("Encrypted");
        var hasIg = !string.IsNullOrWhiteSpace(_vm.Settings.InstagramAppId) && _vm.InstagramAppSecretStatus.Contains("Encrypted");
        if (hasFb || hasIg)
        {
            StatusCreds.Text = $"✓ Saved App Credentials: {(hasFb ? "Meta/FB " : "")}{(hasIg ? "Instagram " : "")}(DPAPI encrypted)";
            StatusCreds.Foreground = green;
        }
        else
        {
            StatusCreds.Text = "○ App ID/Secret not saved yet (optional if pasting tokens directly).";
            StatusCreds.Foreground = amber;
        }

        var count = _vm.ConnectedAccountCount;
        if (count > 0)
        {
            StatusAccounts.Text = $"✓ Connected Accounts: {count} ({_vm.ConnectedAccountsPreview})";
            StatusAccounts.Foreground = green;
        }
        else
        {
            StatusAccounts.Text = "○ Connected Accounts: 0 — click 'Connect Accounts Now...' below.";
            StatusAccounts.Foreground = amber;
        }

        StatusFfmpeg.Text = _vm.IsFfmpegAvailable
            ? $"✓ FFmpeg Ready: video frames & overlays enabled"
            : "○ FFmpeg not detected — click '1-Click Install FFmpeg' for video overlays.";
        StatusFfmpeg.Foreground = _vm.IsFfmpegAvailable ? green : amber;

        StatusUpgradeSafety.Text = $"🛡 Upgrade Safe: Your {count} account(s) live in {_vm.StateFilePath} (separate from InstaFleet.exe) with automatic versioned backups in backups/.";
    }

    private async void OnBackClick(object sender, RoutedEventArgs e)
    {
        StatusBanner.Visibility = Visibility.Collapsed;
        if (_step == 4 && _selectedMode == "TOKENS") _step = 1;
        else if (_step > 1) _step--;
        await Task.CompletedTask;
        UpdateStepUi();
    }

    private async void OnNextClick(object sender, RoutedEventArgs e)
    {
        StatusBanner.Visibility = Visibility.Collapsed;
        if (_step == 1)
        {
            await _vm.SavePreferredSetupModeAsync(_selectedMode);
            if (_selectedMode == "TOKENS")
            {
                _step = 4;
                RefreshReadinessChecklist();
                UpdateStepUi();
                return;
            }
        }
        else if (_step == 2)
        {
            var redir = WizardRedirectBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(redir))
                await _vm.SaveOAuthHintsAsync(ConfigIdBox.Text.Trim(), redir);
        }
        else if (_step == 3)
        {
            var ok = await SaveCredsInternalAsync(silentIfEmpty: true);
            if (!ok) return;
        }

        if (_step < 4) _step++;
        if (_step == 4) RefreshReadinessChecklist();
        UpdateStepUi();
    }

    private void OnOpenMetaPortalClick(object sender, RoutedEventArgs e)
    {
        _vm.OpenMetaDevelopersPortal();
        ShowStatus("Opened Meta Developers Dashboard in your browser.", false);
    }

    private void OnOpenBusinessPortalClick(object sender, RoutedEventArgs e)
    {
        Process.Start(new ProcessStartInfo("https://business.facebook.com/settings/") { UseShellExecute = true });
        ShowStatus("Opened Meta Business Settings in your browser.", false);
    }

    private void OnOpenGuideClick(object sender, RoutedEventArgs e)
    {
        _vm.OpenSetupGuide();
        ShowStatus("Opened Setup Guide.", false);
    }

    private async void OnCopyCustomRedirectClick(object sender, RoutedEventArgs e)
    {
        var uri = WizardRedirectBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(uri)) uri = "https://localhost/instafleet-callback";
        Clipboard.SetText(uri);
        await _vm.SaveOAuthHintsAsync(ConfigIdBox.Text.Trim(), uri);
        ShowStatus($"Copied & saved Redirect URL: {uri}", false);
    }

    private async void OnSaveCredsClick(object sender, RoutedEventArgs e)
    {
        await SaveCredsInternalAsync(silentIfEmpty: false);
    }

    private async Task<bool> SaveCredsInternalAsync(bool silentIfEmpty)
    {
        SaveCredsBtn.IsEnabled = false;
        try
        {
            var verRaw = GraphVersionBox.Text.Trim();
            string cleanVer;
            try
            {
                cleanVer = OAuthLoginHelper.NormalizeGraphApiVersion(verRaw, throwOnInvalid: true);
                GraphVersionBox.Text = cleanVer;
            }
            catch (Exception ex)
            {
                ShowStatus(ex.Message, true);
                return false;
            }

            var hasCreds = !string.IsNullOrWhiteSpace(FbAppIdBox.Text) ||
                           !string.IsNullOrWhiteSpace(FbSecretBox.Password) ||
                           !string.IsNullOrWhiteSpace(IgAppIdBox.Text) ||
                           !string.IsNullOrWhiteSpace(IgSecretBox.Password) ||
                           !string.IsNullOrWhiteSpace(ConfigIdBox.Text);

            await _vm.SaveWizardAppCredentialsAsync(
                IgAppIdBox.Text, IgSecretBox.Password,
                FbAppIdBox.Text, FbSecretBox.Password,
                cleanVer, ConfigIdBox.Text, WizardRedirectBox.Text);

            FbSecretBox.Clear();
            IgSecretBox.Clear();
            FbSecretStatus.Text = _vm.MetaAppSecretStatus;
            IgSecretStatus.Text = _vm.InstagramAppSecretStatus;

            if (hasCreds || !silentIfEmpty)
                ShowStatus($"Saved & encrypted securely (Graph API {cleanVer}, Windows DPAPI).", false);
            return true;
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
            return false;
        }
        finally
        {
            SaveCredsBtn.IsEnabled = true;
        }
    }

    private void OnConnectAccountsClick(object sender, RoutedEventArgs e)
    {
        var dlg = new AddAccountDialog(_vm) { Owner = this };
        dlg.ShowDialog();
        RefreshReadinessChecklist();
        if (_vm.ConnectedAccountCount > 0)
            ShowStatus($"Ready! {_vm.ConnectedAccountCount} account(s) connected & safely backed up.", false);
    }

    private void OnInstallFfmpegClick(object sender, RoutedEventArgs e)
    {
        _vm.InstallFfmpegViaWinget();
        ShowStatus("Opened PowerShell to install FFmpeg via winget. Once done, click Re-check Status.", false);
    }

    private void OnRecheckAllClick(object sender, RoutedEventArgs e)
    {
        RefreshReadinessChecklist();
        ShowStatus("Status refreshed!", false);
    }

    private void OnBackupNowClick(object sender, RoutedEventArgs e)
    {
        var path = _vm.CreateManualBackup("wizard");
        ShowStatus(path is null
            ? "No saved state.json yet — connect an account first."
            : $"Backup saved safely: {System.IO.Path.GetFileName(path)}", path is null);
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
        StatusBanner.BorderBrush = isError
            ? new SolidColorBrush(Color.FromRgb(0xF8, 0x51, 0x49))
            : new SolidColorBrush(Color.FromRgb(0x2E, 0xA0, 0x43));
        StatusBanner.Background = isError
            ? new SolidColorBrush(Color.FromRgb(0x2D, 0x16, 0x19))
            : new SolidColorBrush(Color.FromRgb(0x14, 0x29, 0x1E));
        StatusText.Text = message;
        StatusText.Foreground = isError
            ? new SolidColorBrush(Color.FromRgb(0xFF, 0xA1, 0x98))
            : new SolidColorBrush(Color.FromRgb(0x7E, 0xE7, 0x87));
    }
}
