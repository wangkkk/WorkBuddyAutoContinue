using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using WorkBuddyAutoContinue.Models;
using WorkBuddyAutoContinue.Services;

namespace WorkBuddyAutoContinue.ViewModels;

public sealed partial class WakeStatusViewModel : ObservableObject
{
    private readonly WakeTimerPolicy _policy;
    private readonly AppSettings _settings;
    private readonly AppLog _log;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WakeTimerStatus? _status;

    public WakeStatusViewModel(WakeTimerPolicy policy, AppSettings settings, LocalizationService localization, AppLog log)
    {
        _policy = policy;
        _settings = settings;
        Loc = localization;
        _log = log;
        Loc.LanguageChanged += (_, _) => Apply();
        Apply();
    }

    public LocalizationService Loc { get; }

    [ObservableProperty]
    private string _statusText = "";

    [ObservableProperty]
    private string _guideText = "";

    [ObservableProperty]
    private bool _isReady;

    [ObservableProperty]
    private bool _isWarning;

    [ObservableProperty]
    private bool _canAutoEnable;

    [ObservableProperty]
    private bool _showOpenSettings;

    [ObservableProperty]
    private bool _showGuide;

    [ObservableProperty]
    private bool _isBusy;

    public Task RefreshAsync() => RunExclusiveAsync(async () =>
    {
        _status = await Task.Run(_policy.Query);
    });

    public Task EnsureReadyAsync(bool autoEnable) => RunExclusiveAsync(async () =>
    {
        var status = await Task.Run(_policy.Query);
        if (autoEnable && _settings.WakeFromSleep && status.State == WakeTimerState.Disabled)
        {
            var enabled = await Task.Run(_policy.TryEnable);
            status = await Task.Run(_policy.Query);
            if (enabled && status.State == WakeTimerState.Enabled)
            {
                _log.Info("wake", Loc["log.wakeAutoEnabled"]);
            }
            else
            {
                _log.Warn("wake", Loc["log.wakeAutoEnableFailed"]);
            }
        }

        _status = status;
    });

    public void RefreshFromSettings() => Apply();

    [RelayCommand]
    private Task EnableAsync() => RunExclusiveAsync(async () =>
    {
        var enabled = await Task.Run(_policy.TryEnable);
        _status = await Task.Run(_policy.Query);
        if (enabled && _status.State == WakeTimerState.Enabled)
        {
            _log.Info("wake", Loc["log.wakeAutoEnabled"]);
        }
        else
        {
            _log.Warn("wake", Loc["log.wakeAutoEnableFailed"]);
        }
    });

    [RelayCommand]
    private Task RecheckAsync() => RefreshAsync();

    [RelayCommand]
    private Task OpenSettingsAsync() => RunExclusiveAsync(async () =>
    {
        try
        {
            await Task.Run(_policy.OpenSystemSettings);
            _log.Info("wake", Loc["log.wakeSettingsOpened"]);
        }
        catch (Exception exception)
        {
            _log.Warn("wake", Loc.Format("log.wakeSettingsFailed", exception.Message));
        }
    });

    private async Task RunExclusiveAsync(Func<Task> action)
    {
        await _gate.WaitAsync();
        try
        {
            IsBusy = true;
            await action();
        }
        catch (Exception exception)
        {
            _log.Warn("wake", Loc.Format("log.loopError", exception.Message));
        }
        finally
        {
            IsBusy = false;
            _gate.Release();
            Apply();
        }
    }

    private void Apply()
    {
        if (!_settings.WakeFromSleep)
        {
            SetState(Loc["Monitor.WakeOff"], "", ready: false, warning: false, canAutoEnable: false, showSettings: false, showGuide: false);
            return;
        }

        if (_status is null)
        {
            SetState(Loc["Monitor.WakeChecking"], "", ready: false, warning: false, canAutoEnable: false, showSettings: false, showGuide: false);
            return;
        }

        switch (_status.State)
        {
            case WakeTimerState.Enabled:
                SetState(Loc["Monitor.WakeEnabled"], "", ready: true, warning: false, canAutoEnable: false, showSettings: false, showGuide: false);
                break;
            case WakeTimerState.Disabled:
                SetState(Loc["Monitor.WakeDisabled"], Loc["Monitor.WakeGuide"], ready: false, warning: true, canAutoEnable: true, showSettings: true, showGuide: true);
                break;
            default:
                SetState(Loc["Monitor.WakeUnavailable"], Loc["Monitor.WakeGuideUnavailable"], ready: false, warning: true, canAutoEnable: false, showSettings: true, showGuide: true);
                break;
        }
    }

    private void SetState(string status, string guide, bool ready, bool warning, bool canAutoEnable, bool showSettings, bool showGuide)
    {
        StatusText = status;
        GuideText = guide;
        IsReady = ready;
        IsWarning = warning;
        CanAutoEnable = canAutoEnable;
        ShowOpenSettings = showSettings;
        ShowGuide = showGuide;
    }
}
