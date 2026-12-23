namespace WorkBuddyAutoContinue.Models;

public sealed record WorkBuddyWindow(
    IntPtr Handle,
    int ProcessId,
    string ProcessName,
    WorkBuddyEdition Edition,
    string Title,
    bool IsMinimized);

public sealed record RateLimitNotice(DateTimeOffset ResetAt, string Message);

public sealed record PendingTrigger(
    WorkBuddyWindow Window,
    RateLimitNotice Notice,
    DateTimeOffset TargetAt,
    DateTimeOffset DetectedAt,
    string Key);

public sealed record WindowStatus(WorkBuddyWindow Window, int TextCount, bool IsReadable);

public sealed record MonitorSnapshot(
    bool IsRunning,
    IReadOnlyList<WindowStatus> Windows,
    IReadOnlyList<PendingTrigger> Pending,
    DateTimeOffset? ManualTriggerAt,
    int ContinuationCount,
    int HandledCount)
{
    public PendingTrigger? NextTrigger => Pending.Count == 0 ? null : Pending[0];

    public DateTimeOffset? NextTriggerAt
    {
        get
        {
            var auto = NextTrigger?.TargetAt;
            if (auto is null)
            {
                return ManualTriggerAt;
            }

            if (ManualTriggerAt is null)
            {
                return auto;
            }

            return ManualTriggerAt.Value <= auto.Value ? ManualTriggerAt : auto;
        }
    }

    public bool NextIsManual => ManualTriggerAt is not null
                                && (NextTrigger is null || ManualTriggerAt.Value <= NextTrigger.TargetAt);

    public static MonitorSnapshot Empty { get; } = new(false, [], [], null, 0, 0);
}

public sealed record LogEntry(string Time, string Stage, string Message)
{
    public string TimeLabel => $"[{Time}]";

    public string StageLabel => $"[{Stage}]";
}

public sealed record SendOutcome(bool Success, string Detail);
