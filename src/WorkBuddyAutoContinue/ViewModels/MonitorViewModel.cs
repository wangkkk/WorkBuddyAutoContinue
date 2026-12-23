using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkBuddyAutoContinue.Models;
using WorkBuddyAutoContinue.Services;

namespace WorkBuddyAutoContinue.ViewModels;

public sealed record WindowItem(string Title, string ProcessName, string EditionText, string StatusText, bool IsWarning);

public sealed partial class MonitorViewModel : ObservableObject
{
    private readonly AutoContinueService _service;
    private readonly AppSettings _settings;
    private readonly Func<Task> _toggleMonitoring;
    private readonly Func<DateTimeOffset, Task<bool>> _scheduleManual;
    private readonly Action _cancelManual;

    private MonitorSnapshot _lastSnapshot = MonitorSnapshot.Empty;
    private string _windowsSignature = "";

    public MonitorViewModel(
        AutoContinueService service,
        AppSettings settings,
        LocalizationService localization,
        WakeStatusViewModel wake,
        Func<Task> toggleMonitoring,
        Func<DateTimeOffset, Task<bool>> scheduleManual,
        Action cancelManual)
    {
        _service = service;
        _settings = settings;
        _toggleMonitoring = toggleMonitoring;
        _scheduleManual = scheduleManual;
        _cancelManual = cancelManual;
        Loc = localization;
        Wake = wake;

        var defaultAt = DateTimeOffset.Now.AddHours(1);
        var rounded = new DateTime(defaultAt.Year, defaultAt.Month, defaultAt.Day, defaultAt.Hour, defaultAt.Minute - defaultAt.Minute % 5, 0);
        ManualDate = new DateTimeOffset(rounded, TimeZoneInfo.Local.GetUtcOffset(rounded));
        ManualTime = rounded.TimeOfDay;
        ManualPolicyText = BuildManualPolicyText();

        Loc.LanguageChanged += (_, _) =>
        {
            _windowsSignature = "";
            ApplySnapshot(_lastSnapshot);
            RaiseStaticTexts();
        };
    }

    public LocalizationService Loc { get; }

    public WakeStatusViewModel Wake { get; }

    public ObservableCollection<WindowItem> Windows { get; } = [];

    [ObservableProperty]
    private bool _isMonitoring;

    [ObservableProperty]
    private bool _hasNextTrigger;

    [ObservableProperty]
    private bool _hasNoTrigger = true;

    [ObservableProperty]
    private bool _hasMultiplePending;

    [ObservableProperty]
    private string _nextCountdown = "";

    [ObservableProperty]
    private string _nextRunAtText = "";

    [ObservableProperty]
    private string _nextPresetText = "";

    [ObservableProperty]
    private string _pendingCountText = "";

    [ObservableProperty]
    private string _guardHandledText = "";

    [ObservableProperty]
    private bool _hasWindows;

    [ObservableProperty]
    private bool _hasNoWindows = true;

    [ObservableProperty]
    private DateTimeOffset? _manualDate;

    [ObservableProperty]
    private TimeSpan? _manualTime;

    [ObservableProperty]
    private bool _hasManualTrigger;

    [ObservableProperty]
    private string _manualStatusText = "";

    [ObservableProperty]
    private bool _hasManualError;

    [ObservableProperty]
    private string _manualErrorText = "";

    [ObservableProperty]
    private string _manualPolicyText = "";

    public string HeroTitle => Loc[IsMonitoring ? "Monitor.HeroRunningTitle" : "Monitor.HeroPausedTitle"];

    public string HeroBody => Loc[IsMonitoring ? "Monitor.HeroRunningBody" : "Monitor.HeroPausedBody"];

    public string ToggleButtonText => Loc[IsMonitoring ? "Common.Stop" : "Common.Start"];

    public string GuardCooldownText => Loc.Format("Monitor.GuardCooldown", _settings.CooldownSeconds);

    public void ApplySnapshot(MonitorSnapshot snapshot)
    {
        _lastSnapshot = snapshot;
        IsMonitoring = snapshot.IsRunning;

        var nextAt = snapshot.NextTriggerAt;
        var planCount = snapshot.Pending.Count + (snapshot.ManualTriggerAt is null ? 0 : 1);
        HasNextTrigger = nextAt is not null;
        HasNoTrigger = nextAt is null;
        HasMultiplePending = planCount > 1;

        if (nextAt is null)
        {
            NextCountdown = "";
            NextRunAtText = "";
            NextPresetText = "";
            PendingCountText = "";
        }
        else
        {
            NextCountdown = TimeText.FormatCountdown(nextAt.Value - DateTimeOffset.Now, Loc["Unit.Day"]);
            NextRunAtText = snapshot.NextIsManual
                ? Loc.Format("Monitor.ManualRunAt", TimeText.Short(nextAt.Value))
                : Loc.Format("Monitor.NextRunAt", TimeText.Short(snapshot.NextTrigger!.Notice.ResetAt), TimeText.Short(nextAt.Value));
            NextPresetText = PresetText.Next(Loc, _settings, snapshot.ContinuationCount);
            PendingCountText = Loc.Format("Monitor.PendingCount", planCount);
        }

        HasManualTrigger = snapshot.ManualTriggerAt is not null;
        ManualStatusText = snapshot.ManualTriggerAt is { } manualAt
            ? Loc.Format(
                "Monitor.ManualScheduled",
                TimeText.Full(manualAt),
                TimeText.FormatCountdown(manualAt - DateTimeOffset.Now, Loc["Unit.Day"]))
            : "";

        GuardHandledText = Loc.Format("Monitor.GuardHandled", snapshot.HandledCount);
        RebuildWindows(snapshot.Windows);
    }

    public void RefreshFromSettings()
    {
        OnPropertyChanged(nameof(GuardCooldownText));
        ManualPolicyText = BuildManualPolicyText();
        if (HasManualError)
        {
            ManualErrorText = Loc["Monitor.ManualPastError"];
        }
    }

    [RelayCommand]
    private Task ToggleMonitoringAsync() => _toggleMonitoring();

    [RelayCommand]
    private void RefreshWindows() => _service.RequestRescan();

    [RelayCommand]
    private async Task ScheduleManualAsync()
    {
        if (ManualDate is null || ManualTime is null)
        {
            ShowManualError();
            return;
        }

        var date = ManualDate.Value;
        var time = ManualTime.Value;
        var local = new DateTime(date.Year, date.Month, date.Day, time.Hours, time.Minutes, time.Seconds, DateTimeKind.Unspecified);
        var at = new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
        if (at <= DateTimeOffset.Now)
        {
            ShowManualError();
            return;
        }

        HasManualError = false;
        ManualErrorText = "";
        if (!await _scheduleManual(at))
        {
            ShowManualError();
        }
    }

    [RelayCommand]
    private void CancelManual() => _cancelManual();

    partial void OnManualDateChanged(DateTimeOffset? value) => ClearManualError();

    partial void OnManualTimeChanged(TimeSpan? value) => ClearManualError();

    partial void OnIsMonitoringChanged(bool value)
    {
        OnPropertyChanged(nameof(HeroTitle));
        OnPropertyChanged(nameof(HeroBody));
        OnPropertyChanged(nameof(ToggleButtonText));
    }

    private void RaiseStaticTexts()
    {
        OnPropertyChanged(nameof(HeroTitle));
        OnPropertyChanged(nameof(HeroBody));
        OnPropertyChanged(nameof(ToggleButtonText));
        OnPropertyChanged(nameof(GuardCooldownText));
        ManualPolicyText = BuildManualPolicyText();
    }

    private string BuildManualPolicyText() => _settings.ManualIgnoreHours > 0
        ? Loc.Format("Monitor.ManualIgnoreOn", _settings.ManualIgnoreHours)
        : Loc["Monitor.ManualIgnoreOff"];

    private void ShowManualError()
    {
        ManualErrorText = Loc["Monitor.ManualPastError"];
        HasManualError = true;
    }

    private void ClearManualError()
    {
        if (!HasManualError)
        {
            return;
        }

        HasManualError = false;
        ManualErrorText = "";
    }

    private void RebuildWindows(IReadOnlyList<WindowStatus> statuses)
    {
        var signature = string.Join("|", statuses.Select(status =>
            $"{status.Window.Handle}:{status.Window.Title}:{status.Window.IsMinimized}:{status.TextCount}:{status.IsReadable}"));
        if (signature == _windowsSignature)
        {
            return;
        }

        _windowsSignature = signature;
        Windows.Clear();
        foreach (var status in statuses)
        {
            var edition = Loc[status.Window.Edition == WorkBuddyEdition.China ? "Monitor.EditionChina" : "Monitor.EditionInternational"];
            var state = status.IsReadable
                ? Loc.Format("Monitor.WindowTexts", status.TextCount)
                : Loc[status.Window.IsMinimized ? "Monitor.WindowMinimized" : "Monitor.WindowUnreadable"];
            Windows.Add(new WindowItem(status.Window.Title, status.Window.ProcessName, edition, state, !status.IsReadable));
        }

        HasWindows = Windows.Count > 0;
        HasNoWindows = !HasWindows;
    }
}
