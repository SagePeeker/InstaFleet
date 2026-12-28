using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using InstaFleet.App.ViewModels;
using InstaFleet.Core.Models;
using InstaFleet.Core.Services;

namespace InstaFleet.App.Views;

public partial class AddAccountDialog : Window
{
    private readonly MainViewModel _vm;
    private CancellationTokenSource? _oauthCts;

    public AddAccountDialog(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        ConfigIdBox.Text = vm.Settings.UnifiedLoginConfigId;
        RedirectUriBox.Text = string.IsNullOrWhiteSpace(vm.Settings.CustomOAuthRedirectUri)
            ? "https://localhost/instafleet-callback"
            : vm.Settings.CustomOAuthRedirectUri;
        Closed += (_, _) => _oauthCts?.Cancel();
    }

    private void OnCopyHttpsRedirectClick(object sender, RoutedEventArgs e)
    {
        var uri = RedirectUriBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(uri)) uri = "https://localhost/instafleet-callback";
        Clipboard.SetText(uri);
        ShowStatus($"Copied Redirect URL: {uri}", false);
    }

    private async void OnOpenHttpsLoginClick(object sender, RoutedEventArgs e)
    {
        var provider = OAuthProviderCombo.SelectedIndex == 0
            ? AuthProvider.FacebookBusinessGraph
            : AuthProvider.InstagramLoginGraph;
        var redirectUri = RedirectUriBox.Text.Trim();
        var configId = ConfigIdBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(redirectUri))
        {
            ShowStatus("Enter your Registered HTTPS Redirect URL first (e.g. https://sagepeeker.github.io/InstaFleet/callback).", true);
            return;
        }
        var appId = provider == AuthProvider.InstagramLoginGraph
            ? _vm.Settings.InstagramAppId
            : _vm.Settings.MetaAppId;
        if (string.IsNullOrWhiteSpace(appId))
        {
            ShowStatus("Save your Meta / Instagram App ID under Settings & Logs (or Setup Wizard Step 3) first.", true);
            return;
        }
        try
        {
            await _vm.SaveOAuthHintsAsync(configId, redirectUri);
            var url = OAuthLoginHelper.BuildAuthorizeUrl(provider, appId, redirectUri, OAuthLoginHelper.GenerateCsrfState(), _vm.Settings.GraphApiVersion, configId);
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            ShowStatus("Opened official login in your browser! Approve access, copy the redirected URL (containing ?code=...), paste it below, and click Complete.", false);
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
        }
    }

    private async void OnSignInBrowserClick(object sender, RoutedEventArgs e)
    {
        _oauthCts?.Cancel();
        _oauthCts = new CancellationTokenSource();
        var provider = OAuthProviderCombo.SelectedIndex == 0
            ? AuthProvider.FacebookBusinessGraph
            : AuthProvider.InstagramLoginGraph;
        SignInBrowserBtn.IsEnabled = false;
        ShowStatus("Opening browser login on localhost callback (127.0.0.1:47822)...", false);
        try
        {
            var count = await _vm.SignInViaBrowserOAuthAsync(
                provider,
                OAuthGroupBox.Text,
                msg => Dispatcher.Invoke(() => ShowStatus(msg, false)),
                _oauthCts.Token);
            ShowStatus($"Connected {count} account(s) cleanly!", false);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
        }
        finally
        {
            SignInBrowserBtn.IsEnabled = true;
        }
    }

    private async void OnCompleteManualCodeClick(object sender, RoutedEventArgs e)
    {
        var raw = ManualCodeBox.Text.Trim();
        var redirectUri = RedirectUriBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(raw))
        {
            ShowStatus("Paste the redirected ?code=... URL first.", true);
            return;
        }
        if (string.IsNullOrWhiteSpace(redirectUri))
        {
            ShowStatus("Enter your Registered HTTPS Redirect URL first.", true);
            return;
        }
        var provider = OAuthProviderCombo.SelectedIndex == 0
            ? AuthProvider.FacebookBusinessGraph
            : AuthProvider.InstagramLoginGraph;
        CompleteCodeBtn.IsEnabled = false;
        ShowStatus("Exchanging authorization code with Meta and loading account(s)...", false);
        try
        {
            await _vm.SaveOAuthHintsAsync(ConfigIdBox.Text.Trim(), redirectUri);
            var count = await _vm.CompleteManualOAuthCodeAsync(provider, OAuthGroupBox.Text, redirectUri, raw, CancellationToken.None);
            ShowStatus($"Connected {count} account(s) cleanly!", false);
            ManualCodeBox.Clear();
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
        }
        finally
        {
            CompleteCodeBtn.IsEnabled = true;
        }
    }

    private async void OnAutoFetchClick(object sender, RoutedEventArgs e)
    {
        var token = TokenBox.Password.Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            ShowStatus("Paste your access token first, then click Auto-Fetch.", true);
            return;
        }
        var provider = ProviderCombo.SelectedIndex == 1 ? AuthProvider.InstagramLoginGraph : AuthProvider.FacebookBusinessGraph;
        AutoFetchBtn.IsEnabled = false;
        ShowStatus("Looking up Instagram account ID(s) & username(s)...", false);
        try
        {
            var found = await _vm.ResolveAccountsFromTokenAsync(provider, token);
            var first = found[0];
            IgUserIdBox.Text = first.IgUserId;
            UsernameBox.Text = first.Username;
            DisplayNameBox.Text = first.DisplayName;
            ShowStatus(
                found.Count == 1
                    ? $"Found @{first.Username} (ID {first.IgUserId}, {first.FollowersCount:N0} followers)! Click Connect & Encrypt."
                    : $"Found {found.Count} linked Instagram accounts! Leave ID blank to import all {found.Count} at once, or click Connect & Encrypt.",
                false);
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
        }
        finally
        {
            AutoFetchBtn.IsEnabled = true;
        }
    }

    private InstagramAccount BuildCandidate() => new()
    {
        IgUserId = IgUserIdBox.Text.Trim(),
        Username = UsernameBox.Text.Trim().TrimStart('@'),
        DisplayName = string.IsNullOrWhiteSpace(DisplayNameBox.Text) ? UsernameBox.Text.Trim().TrimStart('@') : DisplayNameBox.Text.Trim(),
        Group = string.IsNullOrWhiteSpace(GroupBox.Text) ? "Default" : GroupBox.Text.Trim(),
        AuthProvider = ProviderCombo.SelectedIndex == 1 ? AuthProvider.InstagramLoginGraph : AuthProvider.FacebookBusinessGraph,
        Notes = NotesBox.Text.Trim(),
        Mode = AccountMode.Live
    };

    private async void OnTestClick(object sender, RoutedEventArgs e)
    {
        var candidate = BuildCandidate();
        var token = TokenBox.Password.Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            ShowStatus("Paste an access token first.", true);
            return;
        }
        if (string.IsNullOrWhiteSpace(candidate.IgUserId) || !candidate.IgUserId.All(char.IsDigit))
        {
            ShowStatus("Enter your numeric IG User ID (e.g. 178414000000123) or click 'Auto-Fetch' first.", true);
            return;
        }
        TestBtn.IsEnabled = false;
        ShowStatus("Contacting official Meta Graph API...", false);
        try
        {
            var msg = await _vm.TestCandidateAccountAsync(candidate, token);
            ShowStatus(msg, false);
        }
        catch (Exception ex)
        {
            ShowStatus($"Test failed: {ex.Message}", true);
        }
        finally
        {
            TestBtn.IsEnabled = true;
        }
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var candidate = BuildCandidate();
        var token = TokenBox.Password.Trim();
        if (token.Length < 10)
        {
            ShowStatus("Access token is missing or too short — paste your token in the Access Token box.", true);
            return;
        }
        SaveSingleBtn.IsEnabled = false;
        ShowStatus("Connecting and encrypting account...", false);
        try
        {
            var hasManualId = !string.IsNullOrWhiteSpace(candidate.IgUserId) && candidate.IgUserId.All(char.IsDigit);

            // If user already supplied a valid Numeric IG User ID, save DIRECTLY without forcing /me/accounts!
            // (Fixes Unified Login SUAT tokens AND lets manual IDs connect immediately.)
            if (!hasManualId)
            {
                var found = await _vm.ResolveAccountsFromTokenAsync(candidate.AuthProvider, token);
                if (found.Count > 1)
                {
                    var count = await _vm.UpsertResolvedProfilesAsync(found, candidate.Group, candidate.Notes);
                    ShowStatus($"Connected/updated {count} Instagram account(s)!", false);
                    DialogResult = true;
                    Close();
                    return;
                }
                candidate.IgUserId = found[0].IgUserId;
                if (string.IsNullOrWhiteSpace(candidate.Username)) candidate.Username = found[0].Username;
                if (string.IsNullOrWhiteSpace(candidate.DisplayName)) candidate.DisplayName = found[0].DisplayName;
                candidate.FollowersCount = found[0].FollowersCount;
            }
            else if (string.IsNullOrWhiteSpace(candidate.Username))
            {
                // Fetch just username/followers directly from /{ig-user-id} — works for Unified Login SUAT tokens!
                var testMsg = await _vm.TestCandidateAccountAsync(candidate, token);
                var atIdx = testMsg.IndexOf('@');
                if (atIdx >= 0)
                {
                    var rest = testMsg[(atIdx + 1)..];
                    var sp = rest.IndexOf(' ');
                    candidate.Username = sp > 0 ? rest[..sp] : rest;
                    if (string.IsNullOrWhiteSpace(candidate.DisplayName)) candidate.DisplayName = candidate.Username;
                }
            }

            if (string.IsNullOrWhiteSpace(candidate.Username))
            {
                ShowStatus("Username is required (enter it or leave ID blank to Auto-Fetch).", true);
                return;
            }

            await _vm.AddLiveAccountAsync(candidate, token);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            ShowStatus($"Could not connect: {ex.Message}", true);
        }
        finally
        {
            SaveSingleBtn.IsEnabled = true;
        }
    }

    private async void OnBulkImportClick(object sender, RoutedEventArgs e)
    {
        var raw = BulkTokensBox.Text;
        if (string.IsNullOrWhiteSpace(raw))
        {
            ShowStatus("Paste one or more tokens (one per line) first.", true);
            return;
        }
        var provider = BulkProviderCombo.SelectedIndex == 0
            ? AuthProvider.FacebookBusinessGraph
            : AuthProvider.InstagramLoginGraph;
        var defaultGroup = string.IsNullOrWhiteSpace(BulkGroupBox.Text) ? "Brands" : BulkGroupBox.Text.Trim();

        BulkImportBtn.IsEnabled = false;
        ShowStatus("Starting parallel token lookup...", false);
        try
        {
            var summary = await _vm.BulkImportTokensAsync(
                raw, provider, defaultGroup,
                msg => Dispatcher.Invoke(() => ShowStatus(msg, false)));
            BulkTokensBox.Clear();
            ShowStatus(summary, false);
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
        }
        finally
        {
            BulkImportBtn.IsEnabled = true;
        }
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
