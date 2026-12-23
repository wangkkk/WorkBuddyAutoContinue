namespace WorkBuddyAutoContinue.Models;

public sealed class AppState
{
    public int ContinuationCount { get; set; }

    public Dictionary<string, DateTimeOffset> LastSentAt { get; set; } = [];

    public DateTimeOffset? ManualTriggerAt { get; set; }

    public List<SavedTrigger> PendingTriggers { get; set; } = [];

    public List<HandledNotice> HandledNotices { get; set; } = [];
}

public sealed class HandledNotice
{
    public string Key { get; set; } = "";

    public DateTimeOffset HandledAt { get; set; }
}
