using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using WorkBuddyAutoContinue.Models;
using WorkBuddyAutoContinue.Services;
using WorkBuddyAutoContinue.ViewModels;
using WorkBuddyAutoContinue.Views;

namespace WorkBuddyAutoContinue;

public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private AutoContinueService? _service;
    private SleepWakeScheduler? _wake;
    private IWorkBuddyUi? _ui;
    private MainViewModel? _viewModel;
    private bool _shutdownStarted;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            desktop.MainWindow = CreateMainWindow();
            desktop.ShutdownRequested += OnShutdownRequested;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private MainWindow CreateMainWindow()
    {
        var dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorkBuddyAutoContinue");

        var localization = new LocalizationService();
        var settingsStore = new SettingsStore(dataDirectory);
        var settings = settingsStore.Load();
        localization.SetLanguage(settings.Language, raiseEvents: false);

        var stateStore = new StateStore(dataDirectory);
        var state = stateStore.Load();
        var log = new AppLog(localization, Path.Combine(dataDirectory, "logs"));
        var wakePolicy = new WakeTimerPolicy();

        _wake = new SleepWakeScheduler();
        _ui = new WorkBuddyUiAutomation(localization);
        _service = new AutoContinueService(_ui, _wake, settings, state, stateStore, log, localization);
        _viewModel = new MainViewModel(_service, settings, settingsStore, log, localization, wakePolicy);

        return new MainWindow { DataContext = _viewModel };
    }

    private void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e)
    {
        if (_shutdownStarted)
        {
            return;
        }

        e.Cancel = true;
        _shutdownStarted = true;
        _ = ShutdownAsync();
    }

    private async Task ShutdownAsync()
    {
        if (_viewModel is not null)
        {
            await _viewModel.ShutdownAsync();
        }

        _service?.Dispose();
        _ui?.Dispose();
        _wake?.Dispose();
        _desktop?.Shutdown();
    }
}
