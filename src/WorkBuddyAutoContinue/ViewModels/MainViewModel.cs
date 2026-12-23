using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkBuddyAutoContinue.Models;
using WorkBuddyAutoContinue.Services;

namespace WorkBuddyAutoContinue.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly AutoContinueService _service;
    private readonly AppSettings _settings;
    private readonly SettingsStore _settingsStore;
    private readonly LocalizationService _loc;
    private readonly DispatcherTimer _timer;
    private readonly Queue<PromptRequest> _dialogQueue = new();
    private object _currentPage;
    private PromptRequest? _currentDialog;

    public MainViewModel(
        AutoContinueService service,
        AppSettings settings,
        SettingsStore settingsStore,
        AppLog log,
        LocalizationService localization,
        WakeTimerPolicy wakePolicy)
    {
        _service = service;
        _settings = settings;
        _settingsStore = settingsStore;
        _loc = localization;
        Loc = localization;

        Wake = new WakeStatusViewModel(wakePolicy, settings, localization, log);
        Monitor = new MonitorViewModel(service, settings, localization, Wake, ToggleMonitoringAsync, ScheduleManualAsync, CancelManual);
        Presets = new PresetsViewModel(settings, localization, service, OnPresetsChanged);
        Settings = new SettingsViewModel(settings, localization, Wake, OnSettingsChanged, SetLanguage);
        Logs = new LogViewModel(log, localization);

        _currentPage = Monitor;
        _loc.LanguageChanged += (_, _) => OnLanguageChanged();
        _service.PromptRequested += OnPromptRequested;
        RefreshSnapshot();

        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => RefreshSnapshot());
        _timer.Start();
    }

    public LocalizationService Loc { get; }

    public WakeStatusViewModel Wake { get; }

    public MonitorViewModel Monitor { get; }

    public PresetsViewModel Presets { get; }

    public SettingsViewModel Settings { get; }

    public LogViewModel Logs { get; }

    public object CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (ReferenceEquals(_currentPage, value))
            {
                return;
            }

            _currentPage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsMonitorPage));
            OnPropertyChanged(nameof(IsPresetsPage));
            OnPropertyChanged(nameof(IsSettingsPage));
            OnPropertyChanged(nameof(IsLogsPage));
            OnPropertyChanged(nameof(HeaderTitle));
            OnPropertyChanged(nameof(HeaderSubtitle));
        }
    }

    public bool IsMonitorPage => CurrentPage is MonitorViewModel;

    public bool IsPresetsPage => CurrentPage is PresetsViewModel;

    public bool IsSettingsPage => CurrentPage is SettingsViewModel;

    public bool IsLogsPage => CurrentPage is LogViewModel;

    public bool IsChinese => _loc.Language == "zh-CN";

    public bool IsEnglish => _loc.Language == "en-US";

    public string HeaderTitle => CurrentPage switch
    {
        PresetsViewModel => Loc["Presets.Title"],
        SettingsViewModel => Loc["Settings.Title"],
        LogViewModel => Loc["Logs.Title"],
        _ => Loc["Monitor.Title"],
    };

    public string HeaderSubtitle => CurrentPage switch
    {
        PresetsViewModel => Loc["Presets.Subtitle"],
        SettingsViewModel => Loc["Settings.Subtitle"],
        LogViewModel => Loc["Logs.Subtitle"],
        _ => Loc["Monitor.Subtitle"],
    };

    public string SidebarStatusText => Loc[IsMonitoring ? "Sidebar.Monitoring" : "Sidebar.Paused"];

    public string SidebarNextLabel => Loc["Sidebar.NextRun"];

    [ObservableProperty]
    private bool _isMonitoring;

    [ObservableProperty]
    private bool _sidebarHasNext;

    [ObservableProperty]
    private string _sidebarCountdown = "";

    [ObservableProperty]
    private string _sidebarNextTarget = "";

    [ObservableProperty]
    private string _sidebarPreset = "";

    [ObservableProperty]
    private bool _isDialogOpen;

    [ObservableProperty]
    private string _dialogTitle = "";

    [ObservableProperty]
    private string _dialogMessage = "";

    public async Task InitializeAsync()
    {
        if (_settings.StartMonitoringOnLaunch)
        {
            await ToggleMonitoringAsync();
            return;
        }

        await Wake.RefreshAsync();
        RefreshSnapshot();
    }

    public async Task ShutdownAsync()
    {
        _timer.Stop();
        if (_service.IsRunning)
        {
            await _service.StopAsync();
        }

        _settingsStore.Save(_settings);
    }

    [RelayCommand]
    private void Navigate(string? page)
    {
        CurrentPage = page switch
        {
            "Presets" => Presets,
            "Settings" => Settings,
            "Logs" => Logs,
            _ => Monitor,
        };
    }

    [RelayCommand]
    private void SetLanguage(string? language) => ApplyLanguage(language == "en-US" ? "en-US" : "zh-CN");

    [RelayCommand]
    private void DismissDialog()
    {
        if (_dialogQueue.Count > 0)
        {
            ShowDialog(_dialogQueue.Dequeue());
            return;
        }

        _currentDialog = null;
        IsDialogOpen = false;
    }

    partial void OnIsMonitoringChanged(bool value) => OnPropertyChanged(nameof(SidebarStatusText));

    private async Task ToggleMonitoringAsync()
    {
        if (_service.IsRunning)
        {
            await _service.StopAsync();
        }
        else
        {
            if (_settings.WakeFromSleep)
            {
                await Wake.EnsureReadyAsync(autoEnable: true);
            }

            _service.Start();
        }

        RefreshSnapshot();
    }

    private async Task<bool> ScheduleManualAsync(DateTimeOffset at)
    {
        if (!_service.IsRunning)
        {
            await ToggleMonitoringAsync();
        }

        var scheduled = _service.ScheduleManual(at);
        RefreshSnapshot();
        return scheduled;
    }

    private void CancelManual()
    {
        _service.CancelManual();
        RefreshSnapshot();
    }

    private void ApplyLanguage(string language)
    {
        if (_loc.Language == language)
        {
            return;
        }

        _settings.Language = language;
        _loc.SetLanguage(language);
        _settingsStore.Save(_settings);
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(IsChinese));
        OnPropertyChanged(nameof(IsEnglish));
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(HeaderSubtitle));
        OnPropertyChanged(nameof(SidebarStatusText));
        OnPropertyChanged(nameof(SidebarNextLabel));
        if (IsDialogOpen && _currentDialog is not null)
        {
            ShowDialog(_currentDialog);
        }

        ReloadCurrentPage();
        RefreshSnapshot();
    }

    private void ReloadCurrentPage()
    {
        var page = _currentPage;
        _currentPage = null!;
        OnPropertyChanged(nameof(CurrentPage));
        _currentPage = page;
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(IsMonitorPage));
        OnPropertyChanged(nameof(IsPresetsPage));
        OnPropertyChanged(nameof(IsSettingsPage));
        OnPropertyChanged(nameof(IsLogsPage));
    }

    private void OnPromptRequested(PromptRequest request)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (IsDialogOpen)
            {
                _dialogQueue.Enqueue(request);
                return;
            }

            ShowDialog(request);
        });
    }

    private void ShowDialog(PromptRequest request)
    {
        _currentDialog = request;
        DialogTitle = Loc[request.TitleKey];
        DialogMessage = Loc.Format(request.MessageKey, request.Args);
        IsDialogOpen = true;
    }

    private void OnSettingsChanged(bool wakeChanged)
    {
        _settingsStore.Save(_settings);
        _service.ApplySettingsChanged();
        Monitor.RefreshFromSettings();
        Wake.RefreshFromSettings();

        if (wakeChanged && _settings.WakeFromSleep)
        {
            _ = Wake.EnsureReadyAsync(autoEnable: true);
        }

        RefreshSnapshot();
    }

    private void OnPresetsChanged()
    {
        _settingsStore.Save(_settings);
        _service.ApplySettingsChanged();
        RefreshSnapshot();
    }

    private void RefreshSnapshot()
    {
        var snapshot = _service.GetSnapshot();
        IsMonitoring = snapshot.IsRunning;
        Monitor.ApplySnapshot(snapshot);
        Presets.ApplySnapshot(snapshot.ContinuationCount);
        ApplySidebar(snapshot);
    }

    private void ApplySidebar(MonitorSnapshot snapshot)
    {
        var nextAt = snapshot.NextTriggerAt;
        SidebarHasNext = nextAt is not null;

        if (nextAt is null)
        {
            SidebarCountdown = Loc["Sidebar.NoPlan"];
            SidebarNextTarget = "";
            SidebarPreset = "";
            return;
        }

        SidebarCountdown = TimeText.FormatCountdown(nextAt.Value - DateTimeOffset.Now, Loc["Unit.Day"]);
        SidebarNextTarget = snapshot.NextIsManual
            ? Loc.Format("Sidebar.ManualTarget", TimeText.Short(nextAt.Value))
            : TimeText.Short(nextAt.Value);
        SidebarPreset = PresetText.Next(Loc, _settings, snapshot.ContinuationCount);
    }
}
