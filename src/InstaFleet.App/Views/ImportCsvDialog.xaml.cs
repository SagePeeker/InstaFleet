using System.IO;
using System.Text;
using System.Windows;
using InstaFleet.App.ViewModels;
using InstaFleet.Core.Services;
using Microsoft.Win32;

namespace InstaFleet.App.Views;

public partial class ImportCsvDialog : Window
{
    private readonly MainViewModel _vm;
    private CsvImportResult? _lastResult;

    public ImportCsvDialog(MainViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        CsvBox.Text = CsvAccountService.SampleTemplate;
    }

    private void OnLoadFileClick(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog { Filter = "CSV File (*.csv)|*.csv|All Files (*.*)|*.*" };
        if (ofd.ShowDialog() == true)
        {
            CsvBox.Text = File.ReadAllText(ofd.FileName);
            _lastResult = null;
            ImportBtn.IsEnabled = false;
        }
    }

    private void OnSaveTemplateClick(object sender, RoutedEventArgs e)
    {
        var sfd = new SaveFileDialog { Filter = "CSV File (*.csv)|*.csv", FileName = "instafleet_import_template.csv" };
        if (sfd.ShowDialog() == true)
        {
            File.WriteAllText(sfd.FileName, CsvAccountService.SampleTemplate);
            SummaryText.Text = $"Saved template to {Path.GetFileName(sfd.FileName)}.";
        }
    }

    private void OnValidateClick(object sender, RoutedEventArgs e)
    {
        _lastResult = _vm.ValidateCsvImport(CsvBox.Text);
        var sb = new StringBuilder();
        foreach (var err in _lastResult.Errors)
            sb.AppendLine($"[ERROR line {err.LineNumber}] {err.Message}");
        foreach (var acc in _lastResult.Accounts)
            sb.AppendLine($"[OK] @{acc.Username} (ID {acc.IgUserId}, {acc.AuthProvider}, group '{acc.Group}')");

        SummaryText.Text = $"Validated {_lastResult.TotalDataRows} row(s): {_lastResult.Accounts.Count} valid, {_lastResult.Errors.Count} error(s).";
        ValidationLog.Text = sb.ToString();
        ImportBtn.IsEnabled = _lastResult.Accounts.Count > 0;
    }

    private async void OnImportClick(object sender, RoutedEventArgs e)
    {
        if (_lastResult is null || _lastResult.Accounts.Count == 0) return;
        await _vm.CommitCsvImportAsync(_lastResult.Accounts);
        DialogResult = true;
        Close();
    }
}
