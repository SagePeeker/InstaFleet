using System.Windows;
using System.Windows.Threading;
using InstaFleet.App.ViewModels;
using InstaFleet.App.Views;

namespace InstaFleet.App;

public partial class App : Application
{
    private MainViewModel? _vm;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        _vm = new MainViewModel();
        var window = new MainWindow { DataContext = _vm };
        MainWindow = window;
        window.Show();

        await _vm.InitializeAsync();

        var skipWizard = Environment.GetCommandLineArgs().Any(a => string.Equals(a, "--no-wizard", StringComparison.OrdinalIgnoreCase));
        if (!skipWizard && _vm.ShouldShowSetupWizardOnStartup)
        {
            var wizard = new SetupWizardDialog(_vm) { Owner = window };
            wizard.ShowDialog();
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_vm is not null)
        {
            try { await _vm.SaveStateAsync(); } catch { }
            _vm.Dispose();
        }
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        _vm?.ReportUnexpectedError("UI Error", e.Exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        _vm?.ReportUnexpectedError("Background Task Error", e.Exception);
    }
}
