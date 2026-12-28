using System.Windows;
using System.Windows.Media;
using InstaFleet.App.ViewModels;
using InstaFleet.Core.Models;

namespace InstaFleet.App.Views;

public partial class AddAccountDialog : Window
{
    private readonly MainViewModel _vm;
    private CancellationTokenSource? _oauthCts;

    public AddAccountDialog(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        RedirectUriText.Text = vm.OAuthRedirectUriDisplay;
        Closed += (_, _) => _oauthCts?.Cancel();
    }

    private void OnCopyRedirectClick(object sender, RoutedEventArgs e)
    {
        Clipboard.SetText(_vm.OAuthRedirectUriDisplay);
        ShowStatus("Copied Redirect URI to clipboard.", false);
    }

    private async void OnSignInBrowserClick(object sender, RoutedEventArgs e)
    {
        _oauthCts?.Cancel();
        _oauthCts = new CancellationTokenSource();
        var provider = OAuthProviderCombo.SelectedIndex == 0
            ? AuthProvider.InstagramLoginGraph
            : AuthProvider.FacebookBusinessGraph;
        SignInBrowserBtn.IsEnabled = false;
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
        if (string.IsNullOrWhiteSpace(raw))
        {
            ShowStatus("Paste the redirected ?code=... URL first.", true);
            return;
        }
        var provider = OAuthProviderCombo.SelectedIndex == 0
            ? AuthProvider.InstagramLoginGraph
            : AuthProvider.FacebookBusinessGraph;
        ShowStatus("Exchanging code for 60-day token and fetching linked accounts...", false);
        try
        {
            var count = await _vm.CompleteManualOAuthCodeAsync(provider, OAuthGroupBox.Text, "https://localhost/instafleet-callback", raw, CancellationToken.None);
            ShowStatus($"Connected {count} account(s) cleanly!", false);
            ManualCodeBox.Clear();
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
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
        ShowStatus("Looking up Instagram account ID(s) & username(s) automatically...", false);
        try
        {
            var found = await _vm.ResolveAccountsFromTokenAsync(provider, token);
            var first = found[0];
            IgUserIdBox.Text = first.IgUserId;
            UsernameBox.Text = first.Username;
            DisplayNameBox.Text = first.DisplayName;
            ShowStatus(
                found.Count == 1
                    ? $"Found @{first.Username} (ID {first.IgUserId}, {first.FollowersCount:N0} followers)! Click Connect & Encrypt All Found."
                    : $"Found {found.Count} linked Instagram accounts! Click 'Connect & Encrypt All Found' to import all {found.Count} at once.",
                false);
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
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
        if (string.IsNullOrWhiteSpace(candidate.IgUserId) || !candidate.IgUserId.All(char.IsDigit))
        {
            ShowStatus("Click 'Auto-Fetch' or enter a numeric IG User ID first.", true);
            return;
        }
        if (string.IsNullOrWhiteSpace(token))
        {
            ShowStatus("Paste an OAuth access token first.", true);
            return;
        }
        ShowStatus("Contacting official Meta Graph API...", false);
        try
        {
            var msg = await _vm.TestCandidateAccountAsync(candidate, token);
            ShowStatus(msg, false);
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
        }
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        var candidate = BuildCandidate();
        var token = TokenBox.Password.Trim();
        if (token.Length < 10)
        {
            ShowStatus("Access token is missing or too short.", true);
            return;
        }
        SaveSingleBtn.IsEnabled = false;
        try
        {
            // Auto-resolve ALL linked accounts when ID is blank or provider is FB Business (supports 100+ Pages in 1 click!).
            if (string.IsNullOrWhiteSpace(candidate.IgUserId) || !candidate.IgUserId.All(char.IsDigit) || candidate.AuthProvider == AuthProvider.FacebookBusinessGraph)
            {
                var found = await _vm.ResolveAccountsFromTokenAsync(candidate.AuthProvider, token);
                if (found.Count > 1)
                {
                    var count = await _vm.UpsertResolvedProfilesAsync(found, candidate.Group, candidate.Notes);
                    ShowStatus($"Connected/updated {count} linked Instagram account(s)!", false);
                    DialogResult = true;
                    Close();
                    return;
                }
                if (string.IsNullOrWhiteSpace(candidate.IgUserId)) candidate.IgUserId = found[0].IgUserId;
                if (string.IsNullOrWhiteSpace(candidate.Username)) candidate.Username = found[0].Username;
                if (string.IsNullOrWhiteSpace(candidate.DisplayName)) candidate.DisplayName = found[0].DisplayName;
                candidate.FollowersCount = found[0].FollowersCount;
            }
            if (string.IsNullOrWhiteSpace(candidate.Username))
            {
                ShowStatus("Username is required.", true);
                return;
            }

            await _vm.AddLiveAccountAsync(candidate, token);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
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
            ? AuthProvider.InstagramLoginGraph
            : AuthProvider.FacebookBusinessGraph;
        var defaultGroup = string.IsNullOrWhiteSpace(BulkGroupBox.Text) ? "Brands" : BulkGroupBox.Text.Trim();

        BulkImportBtn.IsEnabled = false;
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
        StatusText.Text = message;
        StatusText.Foreground = isError
            ? new SolidColorBrush(Color.FromRgb(0xFF, 0xA1, 0x98))
            : new SolidColorBrush(Color.FromRgb(0x7E, 0xE7, 0x87));
    }
}
