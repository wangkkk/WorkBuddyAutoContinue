using WorkBuddyAutoContinue.Models;

namespace WorkBuddyAutoContinue.Services;

public sealed class AutoContinueService : IDisposable
{
    private static readonly TimeSpan IdleScanInterval = TimeSpan.FromMilliseconds(2000);
    private static readonly TimeSpan PendingScanInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan HandledRetention = TimeSpan.FromDays(7);
    private const int MaxHandledNotices = 300;

    private readonly IWorkBuddyUi _ui;
    private readonly IWakeScheduler _wake;
    private readonly AppSettings _settings;
    private readonly AppState _state;
    private readonly StateStore _stateStore;
    private readonly AppLog _log;
    private readonly LocalizationService _localization;
    private readonly Func<DateTimeOffset> _now;

    private readonly object _gate = new();
    private readonly List<PendingTrigger> _pending = [];
    private readonly List<WindowStatus> _windows = [];
    private readonly HashSet<string> _handledKeys;
    private readonly HashSet<IntPtr> _unreadableWindows = [];
    private readonly HashSet<string> _ignoredKeys = [];
    private readonly HashSet<IntPtr> _knownWindows = [];

    private TargetEdition _lastTarget;
    private bool _noWindowLogged;
    private DateTimeOffset? _armedTargetAt;
    private string? _lastWakeError;
    private int _rescanRequested;
    private int _running;
    private CancellationTokenSource? _cancellation;
    private Task? _loop;

    public AutoContinueService(
        IWorkBuddyUi ui,
        IWakeScheduler wake,
        AppSettings settings,
        AppState state,
        StateStore stateStore,
        AppLog log,
        LocalizationService localization,
        Func<DateTimeOffset>? now = null)
    {
        _ui = ui;
        _wake = wake;
        _settings = settings;
        _state = state;
        _stateStore = stateStore;
        _log = log;
        _localization = localization;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _lastTarget = settings.TargetEdition;
        _handledKeys = new HashSet<string>(state.HandledNotices.Select(item => item.Key), StringComparer.Ordinal);
        foreach (var saved in state.PendingTriggers)
        {
            if (IncludesTarget(saved.Edition) && !_handledKeys.Contains(saved.Key))
            {
                _pending.Add(saved.ToPending());
            }
        }

        _pending.Sort((left, right) => left.TargetAt.CompareTo(right.TargetAt));
    }

    public event Action<PromptRequest>? PromptRequested;

    public bool IsRunning => Volatile.Read(ref _running) == 1;

    public void Start()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            return;
        }

        var now = _now();
        var expiredAuto = new List<PendingTrigger>();
        DateTimeOffset? expiredManual = null;
        lock (_gate)
        {
            _knownWindows.Clear();
            _unreadableWindows.Clear();
            _windows.Clear();
            _noWindowLogged = false;

            _pending.Clear();
            foreach (var saved in _state.PendingTriggers)
            {
                if (IncludesTarget(saved.Edition) && !_handledKeys.Contains(saved.Key))
                {
                    _pending.Add(saved.ToPending());
                }
            }

            _pending.Sort((left, right) => left.TargetAt.CompareTo(right.TargetAt));
            for (var index = _pending.Count - 1; index >= 0; index--)
            {
                if (_pending[index].TargetAt <= now)
                {
                    expiredAuto.Add(_pending[index]);
                    _pending.RemoveAt(index);
                }
            }

            foreach (var item in expiredAuto)
            {
                MarkHandled(item.Key, now);
            }

            if (_state.ManualTriggerAt is { } manualAt && manualAt <= now)
            {
                _state.ManualTriggerAt = null;
                _ignoredKeys.Clear();
                expiredManual = manualAt;
            }

            SavePendingLocked();
        }

        _armedTargetAt = null;
        _lastWakeError = null;
        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;
        _log.Info("monitor", _localization.Format("log.monitorStarted", TargetLabel()));
        foreach (var item in expiredAuto)
        {
            _log.Warn("limit", _localization.Format("log.noticeExpired", TimeText.Short(item.Notice.ResetAt)));
            RaisePrompt(new PromptRequest("Prompt.ExpiredTitle", "Prompt.ExpiredAuto", [TimeText.Short(item.TargetAt)]));
        }

        if (expiredManual is not null)
        {
            _log.Warn("plan", _localization.Format("log.manualExpired", TimeText.Short(expiredManual.Value)));
            RaisePrompt(new PromptRequest("Prompt.ExpiredTitle", "Prompt.ExpiredManual", [TimeText.Short(expiredManual.Value)]));
        }

        _loop = Task.Run(() => RunAsync(token), CancellationToken.None);
    }

    public async Task StopAsync()
    {
        if (Interlocked.Exchange(ref _running, 0) == 0)
        {
            return;
        }

        var cancellation = _cancellation;
        var loop = _loop;
        _cancellation = null;
        _loop = null;

        if (cancellation is not null)
        {
            await cancellation.CancelAsync().ConfigureAwait(false);
        }

        if (loop is not null)
        {
            try
            {
                await loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        cancellation?.Dispose();
        _wake.Cancel();
        _armedTargetAt = null;

        lock (_gate)
        {
            _pending.Clear();
        }

        _log.Info("monitor", _localization["log.monitorStopped"]);
    }

    public void RequestRescan() => Interlocked.Exchange(ref _rescanRequested, 1);

    public void ApplySettingsChanged()
    {
        PendingTrigger[] dropped = [];
        lock (_gate)
        {
            if (_lastTarget != _settings.TargetEdition)
            {
                _lastTarget = _settings.TargetEdition;
                dropped = _pending.Where(item => !IncludesTarget(item.Window.Edition)).ToArray();
                foreach (var item in dropped)
                {
                    _pending.Remove(item);
                }

                if (IsRunning)
                {
                    SavePendingLocked();
                }
                else
                {
                    _state.PendingTriggers.RemoveAll(item => !IncludesTarget(item.Edition));
                    _stateStore.Save(_state);
                }

                _knownWindows.Clear();
                _unreadableWindows.Clear();
                _noWindowLogged = false;
            }
        }

        DateTimeOffset? manualAt;
        lock (_gate)
        {
            manualAt = _state.ManualTriggerAt;
        }

        if (manualAt is not null)
        {
            var ignored = DropPendingInManualWindow(manualAt.Value);
            LogIgnored(ignored, manualAt.Value);
            if (_settings.ManualIgnoreHours <= 0)
            {
                lock (_gate)
                {
                    _ignoredKeys.Clear();
                }
            }
        }

        if (dropped.Length > 0)
        {
            _wake.Cancel();
            _armedTargetAt = null;
        }

        if (!_settings.WakeFromSleep)
        {
            _wake.Cancel();
            _armedTargetAt = null;
        }
        else
        {
            ArmWakeForNext();
        }

        Interlocked.Exchange(ref _rescanRequested, 1);
    }

    public void ResetContinuationCount()
    {
        lock (_gate)
        {
            _state.ContinuationCount = 0;
            _stateStore.Save(_state);
        }

        _log.Info("settings", _localization["log.counterReset"]);
    }

    public bool ScheduleManual(DateTimeOffset at)
    {
        var now = _now();
        if (at <= now)
        {
            return false;
        }

        lock (_gate)
        {
            _state.ManualTriggerAt = at;
            _ignoredKeys.Clear();
            _stateStore.Save(_state);
        }

        _log.Info("plan", _localization.Format("log.manualScheduled", TimeText.Short(at)));

        var ignored = DropPendingInManualWindow(at);
        LogIgnored(ignored, at);

        ArmWakeForNext();
        Interlocked.Exchange(ref _rescanRequested, 1);
        return true;
    }

    public void CancelManual()
    {
        lock (_gate)
        {
            if (_state.ManualTriggerAt is null)
            {
                return;
            }

            _state.ManualTriggerAt = null;
            _ignoredKeys.Clear();
            _stateStore.Save(_state);
        }

        _log.Info("plan", _localization["log.manualCancelled"]);
        ArmWakeForNext();
        Interlocked.Exchange(ref _rescanRequested, 1);
    }

    public MonitorSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            return new MonitorSnapshot(IsRunning, [.. _windows], [.. _pending], _state.ManualTriggerAt, _state.ContinuationCount, _state.HandledNotices.Count);
        }
    }

    internal void Tick()
    {
        var now = _now();
        Scan(now);

        while (true)
        {
            PendingTrigger? due;
            DateTimeOffset? manualDue;
            lock (_gate)
            {
                due = _pending.Where(item => item.TargetAt <= now).MinBy(item => item.TargetAt);
                manualDue = _state.ManualTriggerAt is { } manualAt && manualAt <= now ? manualAt : null;
            }

            if (manualDue is not null && (due is null || manualDue.Value <= due.TargetAt))
            {
                ExecuteManual(manualDue.Value, now);
            }
            else if (due is not null)
            {
                Execute(due, now);
            }
            else
            {
                break;
            }

            now = _now();
        }

        ArmWakeForNext();
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _running, 0);
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        _cancellation = null;
        _wake.Cancel();
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                Tick();
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception exception)
            {
                _log.Warn("error", _localization.Format("log.loopError", exception.Message));
            }

            try
            {
                await Task.Delay(NextDelay(), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private TimeSpan NextDelay()
    {
        if (Interlocked.Exchange(ref _rescanRequested, 0) == 1)
        {
            return TimeSpan.FromMilliseconds(50);
        }

        DateTimeOffset? next;
        lock (_gate)
        {
            next = EarliestTargetLocked();
        }

        if (next is null)
        {
            return IdleScanInterval;
        }

        var remaining = next.Value - _now();
        if (remaining <= TimeSpan.Zero)
        {
            return TimeSpan.FromMilliseconds(100);
        }

        return remaining < PendingScanInterval ? remaining : PendingScanInterval;
    }

    private void Scan(DateTimeOffset now)
    {
        IReadOnlyList<WorkBuddyWindow> windows;
        try
        {
            windows = _ui.FindWindows(_settings.TargetEdition);
        }
        catch (Exception exception)
        {
            _log.Warn("error", _localization.Format("log.loopError", exception.Message));
            return;
        }

        ReportWindowChanges(windows);
        var statuses = new List<WindowStatus>(windows.Count);

        foreach (var window in windows)
        {
            IReadOnlyList<string> texts;
            try
            {
                texts = _ui.ReadTexts(window);
            }
            catch (Exception)
            {
                texts = [];
            }

            var readable = texts.Count > 0;
            statuses.Add(new WindowStatus(window, texts.Count, readable));

            if (!readable)
            {
                bool firstFailure;
                lock (_gate)
                {
                    firstFailure = _unreadableWindows.Add(window.Handle);
                }

                if (firstFailure)
                {
                    _log.Warn("monitor", _localization.Format("log.windowUnreadable", window.Title));
                }

                continue;
            }

            bool recovered;
            lock (_gate)
            {
                recovered = _unreadableWindows.Remove(window.Handle);
            }

            if (recovered)
            {
                _log.Info("monitor", _localization.Format("log.windowReadable", window.Title));
            }

            var notice = RateLimitDetector.Detect(texts, now);
            if (notice is not null)
            {
                Consider(window, notice, now);
            }
        }

        lock (_gate)
        {
            _windows.Clear();
            _windows.AddRange(statuses);
        }
    }

    private void ReportWindowChanges(IReadOnlyList<WorkBuddyWindow> windows)
    {
        var handles = windows.Select(window => window.Handle).ToHashSet();
        var added = new List<WorkBuddyWindow>();
        var logNoWindow = false;

        lock (_gate)
        {
            foreach (var window in windows)
            {
                if (_knownWindows.Add(window.Handle))
                {
                    added.Add(window);
                }
            }

            _knownWindows.IntersectWith(handles);
            _unreadableWindows.IntersectWith(handles);

            if (windows.Count > 0)
            {
                _noWindowLogged = false;
            }
            else if (!_noWindowLogged)
            {
                _noWindowLogged = true;
                logNoWindow = true;
            }
        }

        foreach (var window in added)
        {
            _log.Info("monitor", _localization.Format("log.windowFound", window.Title, EditionLabel(window.Edition)));
        }

        if (logNoWindow)
        {
            _log.Info("monitor", _localization["log.noWindow"]);
        }
    }

    private void Consider(WorkBuddyWindow window, RateLimitNotice notice, DateTimeOffset now)
    {
        var key = $"{window.Edition}:{notice.ResetAt.ToUnixTimeSeconds() / 60}";
        lock (_gate)
        {
            if (_handledKeys.Contains(key) || _pending.Any(item => item.Key == key))
            {
                return;
            }
        }

        DateTimeOffset? manualAt;
        lock (_gate)
        {
            manualAt = _state.ManualTriggerAt;
        }

        if (manualAt is not null && IsInManualWindow(notice.ResetAt, manualAt.Value))
        {
            bool firstIgnored;
            lock (_gate)
            {
                firstIgnored = _ignoredKeys.Add(key);
            }

            if (firstIgnored)
            {
                LogIgnored([notice], manualAt.Value);
            }

            return;
        }

        var targetAt = notice.ResetAt.AddSeconds(_settings.TriggerOffsetSeconds);
        if (targetAt <= now)
        {
            MarkHandled(key, now);
            _log.Warn("limit", _localization.Format("log.noticeExpired", TimeText.Short(notice.ResetAt)));
            return;
        }

        var trigger = new PendingTrigger(window, notice, targetAt, now, key);
        lock (_gate)
        {
            if (_handledKeys.Contains(key) || _pending.Any(item => item.Key == key))
            {
                return;
            }

            _pending.Add(trigger);
            _pending.Sort((left, right) => left.TargetAt.CompareTo(right.TargetAt));
            SavePendingLocked();
        }

        _log.Info("limit", _localization.Format("log.limitDetected", TimeText.Short(notice.ResetAt), TimeText.Short(targetAt)));
    }

    private void Execute(PendingTrigger due, DateTimeOffset now)
    {
        int attemptNumber;
        int continuationCount;
        DateTimeOffset? lastSent;
        var editionKey = due.Window.Edition.ToString();

        lock (_gate)
        {
            _pending.Remove(due);
            SavePendingLocked();
            attemptNumber = _state.ContinuationCount + 1;
            continuationCount = _state.ContinuationCount;
            lastSent = _state.LastSentAt.TryGetValue(editionKey, out var value) ? value : null;
        }

        MarkHandled(due.Key, now);

        var cooldown = TimeSpan.FromSeconds(_settings.CooldownSeconds);
        if (lastSent is not null && now - lastSent.Value < cooldown)
        {
            _log.Warn("plan", _localization.Format(
                "log.cooldownSkipped",
                (int)Math.Max(0, (now - lastSent.Value).TotalSeconds),
                _settings.CooldownSeconds));
            return;
        }

        var presets = _settings.GetPresetsSnapshot();
        if (presets.Length == 0)
        {
            _log.Warn("send", _localization["log.noPreset"]);
            RaisePrompt(new PromptRequest("Prompt.EmptyPresetTitle", "Prompt.EmptyPresets", []));
            return;
        }

        var index = _settings.PickPresetIndex(continuationCount, presets.Length);
        var text = presets[index].Trim();
        if (text.Length == 0)
        {
            _log.Warn("send", _localization["log.noPreset"]);
            RaisePrompt(new PromptRequest("Prompt.EmptyPresetTitle", "Prompt.EmptyPreset", [index + 1]));
            return;
        }

        var window = ResolveWindow(due.Window);
        if (window is null)
        {
            _log.Warn("send", _localization.Format("log.windowGone", due.Window.Title));
            return;
        }

        var preview = Preview(text);
        _log.Info("send", _localization.Format("log.sending", attemptNumber, index + 1, preview));

        SendOutcome outcome;
        try
        {
            outcome = _ui.SendContinuation(window, text);
        }
        catch (Exception exception)
        {
            outcome = new SendOutcome(false, exception.Message);
        }

        var sentAt = _now();
        lock (_gate)
        {
            _state.LastSentAt[editionKey] = sentAt;
            if (outcome.Success)
            {
                _state.ContinuationCount++;
            }

            _stateStore.Save(_state);
        }

        if (outcome.Success)
        {
            _log.Info("send", _localization.Format("log.sent", continuationCount + 1, preview, outcome.Detail));
        }
        else
        {
            _log.Warn("send", _localization.Format("log.sendFailed", outcome.Detail));
        }
    }

    private void ExecuteManual(DateTimeOffset manualAt, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (_state.ManualTriggerAt != manualAt)
            {
                return;
            }

            _state.ManualTriggerAt = null;
            _stateStore.Save(_state);
        }

        _log.Info("plan", _localization.Format("log.manualTriggered", TimeText.Short(manualAt)));

        var presets = _settings.GetPresetsSnapshot();
        if (presets.Length == 0)
        {
            _log.Warn("send", _localization["log.noPreset"]);
            RaisePrompt(new PromptRequest("Prompt.EmptyPresetTitle", "Prompt.EmptyPresets", []));
            return;
        }

        int continuationCount;
        lock (_gate)
        {
            continuationCount = _state.ContinuationCount;
        }

        var index = _settings.PickPresetIndex(continuationCount, presets.Length);
        var text = presets[index].Trim();
        if (text.Length == 0)
        {
            _log.Warn("send", _localization["log.noPreset"]);
            RaisePrompt(new PromptRequest("Prompt.EmptyPresetTitle", "Prompt.EmptyPreset", [index + 1]));
            return;
        }

        IReadOnlyList<WorkBuddyWindow> windows;
        try
        {
            windows = _ui.FindWindows(_settings.TargetEdition);
        }
        catch (Exception)
        {
            windows = [];
        }

        if (windows.Count == 0)
        {
            _log.Warn("send", _localization["log.manualNoWindow"]);
            return;
        }

        var preview = Preview(text);
        _log.Info("send", _localization.Format("log.manualSending", continuationCount + 1, index + 1, preview));

        var anySuccess = false;
        foreach (var window in windows)
        {
            SendOutcome outcome;
            try
            {
                outcome = _ui.SendContinuation(window, text);
            }
            catch (Exception exception)
            {
                outcome = new SendOutcome(false, exception.Message);
            }

            var sentAt = _now();
            lock (_gate)
            {
                if (outcome.Success)
                {
                    _state.LastSentAt[window.Edition.ToString()] = sentAt;
                    anySuccess = true;
                }
            }

            if (outcome.Success)
            {
                _log.Info("send", _localization.Format("log.manualSent", window.Title, preview, outcome.Detail));
            }
            else
            {
                _log.Warn("send", _localization.Format("log.manualSendFailed", window.Title, outcome.Detail));
            }
        }

        lock (_gate)
        {
            if (anySuccess)
            {
                _state.ContinuationCount++;
            }

            _stateStore.Save(_state);
        }
    }

    private WorkBuddyWindow? ResolveWindow(WorkBuddyWindow original)
    {
        IReadOnlyList<WorkBuddyWindow> current;
        try
        {
            current = _ui.FindWindows(_settings.TargetEdition);
        }
        catch (Exception)
        {
            return null;
        }

        return current.FirstOrDefault(window => window.Handle == original.Handle)
               ?? current.FirstOrDefault(window => window.Edition == original.Edition);
    }

    private void ArmWakeForNext()
    {
        DateTimeOffset? next;
        lock (_gate)
        {
            next = EarliestTargetLocked();
        }

        if (next is null || !_settings.WakeFromSleep)
        {
            if (_armedTargetAt is not null)
            {
                _wake.Cancel();
                _armedTargetAt = null;
            }

            return;
        }

        if (_armedTargetAt == next.Value)
        {
            return;
        }

        if (_wake.Arm(next.Value))
        {
            _armedTargetAt = next.Value;
            _lastWakeError = null;
            _log.Info("wake", _localization.Format("log.wakeArmed", TimeText.Short(next.Value)));
            return;
        }

        _armedTargetAt = null;
        var error = _wake.LastError ?? "unknown error";
        if (error != _lastWakeError)
        {
            _lastWakeError = error;
            _log.Warn("wake", _localization.Format("log.wakeArmFailed", error));
        }
    }

    private void SavePendingLocked()
    {
        _state.PendingTriggers = _pending.Select(SavedTrigger.From).ToList();
        _stateStore.Save(_state);
    }

    private void RaisePrompt(PromptRequest request)
    {
        try
        {
            PromptRequested?.Invoke(request);
        }
        catch (Exception)
        {
        }
    }

    private DateTimeOffset? EarliestTargetLocked()
    {
        DateTimeOffset? next = _pending.Count == 0 ? null : _pending.Min(item => item.TargetAt);
        if (_state.ManualTriggerAt is { } manualAt && (next is null || manualAt < next.Value))
        {
            next = manualAt;
        }

        return next;
    }

    private bool IsInManualWindow(DateTimeOffset resetAt, DateTimeOffset manualAt)
    {
        var hours = _settings.ManualIgnoreHours;
        return hours > 0 && resetAt >= manualAt && resetAt <= manualAt.AddHours(hours);
    }

    private List<RateLimitNotice> DropPendingInManualWindow(DateTimeOffset manualAt)
    {
        var ignored = new List<RateLimitNotice>();
        lock (_gate)
        {
            for (var index = _pending.Count - 1; index >= 0; index--)
            {
                var item = _pending[index];
                if (!IsInManualWindow(item.Notice.ResetAt, manualAt))
                {
                    continue;
                }

                _pending.RemoveAt(index);
                ignored.Add(item.Notice);
            }

            if (ignored.Count > 0)
            {
                SavePendingLocked();
            }
        }

        return ignored;
    }

    private void LogIgnored(IEnumerable<RateLimitNotice> notices, DateTimeOffset manualAt)
    {
        foreach (var notice in notices)
        {
            _log.Info("limit", _localization.Format(
                "log.manualIgnoredAuto",
                TimeText.Short(notice.ResetAt),
                TimeText.Short(manualAt),
                _settings.ManualIgnoreHours));
        }
    }

    private void MarkHandled(string key, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_handledKeys.Add(key))
            {
                return;
            }

            _state.HandledNotices.Add(new HandledNotice { Key = key, HandledAt = now });
            var cutoff = now - HandledRetention;
            _state.HandledNotices.RemoveAll(item => item.HandledAt < cutoff);
            if (_state.HandledNotices.Count > MaxHandledNotices)
            {
                _state.HandledNotices.RemoveRange(0, _state.HandledNotices.Count - MaxHandledNotices);
            }

            _stateStore.Save(_state);
        }
    }

    private bool IncludesTarget(WorkBuddyEdition edition) => _settings.TargetEdition switch
    {
        TargetEdition.Both => true,
        TargetEdition.China => edition == WorkBuddyEdition.China,
        TargetEdition.International => edition == WorkBuddyEdition.International,
        _ => false,
    };

    private string TargetLabel() => _settings.TargetEdition switch
    {
        TargetEdition.China => _localization["Settings.TargetChina"],
        TargetEdition.International => _localization["Settings.TargetInternational"],
        _ => _localization["Settings.TargetBoth"],
    };

    private string EditionLabel(WorkBuddyEdition edition) => edition == WorkBuddyEdition.China
        ? _localization["Monitor.EditionChina"]
        : _localization["Monitor.EditionInternational"];

    private static string Preview(string text)
    {
        var singleLine = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return singleLine.Length <= 28 ? singleLine : singleLine[..28] + "…";
    }
}
