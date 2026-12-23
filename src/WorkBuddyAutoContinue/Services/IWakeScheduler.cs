namespace WorkBuddyAutoContinue.Services;

public interface IWakeScheduler
{
    string? LastError { get; }

    bool Arm(DateTimeOffset targetAt);

    void Cancel();
}
