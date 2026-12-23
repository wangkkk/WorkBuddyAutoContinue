namespace WorkBuddyAutoContinue.Models;

public sealed class SavedTrigger
{
    public string Key { get; set; } = "";

    public WorkBuddyEdition Edition { get; set; }

    public long WindowHandle { get; set; }

    public int ProcessId { get; set; }

    public string ProcessName { get; set; } = "";

    public string Title { get; set; } = "";

    public DateTimeOffset ResetAt { get; set; }

    public string Message { get; set; } = "";

    public DateTimeOffset TargetAt { get; set; }

    public DateTimeOffset DetectedAt { get; set; }

    public static SavedTrigger From(PendingTrigger trigger) => new()
    {
        Key = trigger.Key,
        Edition = trigger.Window.Edition,
        WindowHandle = trigger.Window.Handle.ToInt64(),
        ProcessId = trigger.Window.ProcessId,
        ProcessName = trigger.Window.ProcessName,
        Title = trigger.Window.Title,
        ResetAt = trigger.Notice.ResetAt,
        Message = trigger.Notice.Message,
        TargetAt = trigger.TargetAt,
        DetectedAt = trigger.DetectedAt,
    };

    public PendingTrigger ToPending()
    {
        var window = new WorkBuddyWindow(new IntPtr(WindowHandle), ProcessId, ProcessName, Edition, Title, false);
        return new PendingTrigger(window, new RateLimitNotice(ResetAt, Message), TargetAt, DetectedAt, Key);
    }
}
