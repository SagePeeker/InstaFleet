using System.Windows;
using System.Windows.Media;
using InstaFleet.App.ViewModels;
using InstaFleet.Core.Models;

namespace InstaFleet.App.Views;

public partial class AddAccountDialog : Window
{
    private readonly MainViewModel _vm;

    public AddAccountDialog(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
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
            ShowStatus("Enter a valid numeric IG User ID first.", true);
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
        if (string.IsNullOrWhiteSpace(candidate.IgUserId) || !candidate.IgUserId.All(char.IsDigit))
        {
            ShowStatus("IG User ID must be numeric.", true);
            return;
        }
        if (string.IsNullOrWhiteSpace(candidate.Username))
        {
            ShowStatus("Username is required.", true);
            return;
        }
        if (token.Length < 10)
        {
            ShowStatus("Access token is missing or too short.", true);
            return;
        }

        try
        {
            await _vm.AddLiveAccountAsync(candidate, token);
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            ShowStatus(ex.Message, true);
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
