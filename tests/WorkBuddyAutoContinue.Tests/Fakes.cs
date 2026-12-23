using WorkBuddyAutoContinue.Models;
using WorkBuddyAutoContinue.Services;

namespace WorkBuddyAutoContinue.Tests;

internal sealed class FakeWorkBuddyUi : IWorkBuddyUi
{
    public List<WorkBuddyWindow> Windows { get; } = [];

    public Dictionary<IntPtr, List<string>> Texts { get; } = [];

    public List<(WorkBuddyWindow Window, string Text)> Sent { get; } = [];

    public Func<WorkBuddyWindow, string, SendOutcome>? OnSend { get; set; }

    public IReadOnlyList<WorkBuddyWindow> FindWindows(TargetEdition target) => Windows
        .Where(window => target == TargetEdition.Both
                         || target == TargetEdition.China && window.Edition == WorkBuddyEdition.China
                         || target == TargetEdition.International && window.Edition == WorkBuddyEdition.International)
        .ToList();

    public IReadOnlyList<string> ReadTexts(WorkBuddyWindow window) =>
        Texts.TryGetValue(window.Handle, out var texts) ? texts : [];

    public SendOutcome SendContinuation(WorkBuddyWindow window, string text)
    {
        Sent.Add((window, text));
        return OnSend?.Invoke(window, text) ?? new SendOutcome(true, "ok");
    }

    public void Dispose()
    {
    }
}

internal sealed class FakeWakeScheduler : IWakeScheduler
{
    public DateTimeOffset? ArmedAt { get; private set; }

    public int ArmCount { get; private set; }

    public int CancelCount { get; private set; }

    public bool FailArm { get; set; }

    public string? LastError { get; private set; }

    public bool Arm(DateTimeOffset targetAt)
    {
        if (FailArm)
        {
            LastError = "simulated failure";
            return false;
        }

        ArmedAt = targetAt;
        ArmCount++;
        LastError = null;
        return true;
    }

    public void Cancel()
    {
        ArmedAt = null;
        CancelCount++;
    }
}

internal sealed class ServiceHarness : IDisposable
{
    public ServiceHarness(DateTimeOffset start, AppState? state = null, bool wake = true, string? directory = null)
    {
        Now = start;
        Directory = directory ?? Path.Combine(Path.GetTempPath(), "wbac-tests-" + Guid.NewGuid().ToString("N"));
        Loc.SetLanguage("zh-CN", raiseEvents: false);
        StateStore = new StateStore(Directory);
        State = state ?? new AppState();
        Settings.WakeFromSleep = wake;
        Settings.Presets = ["预设一", "预设二", "预设三"];
        var log = new AppLog(Loc, null);
        Service = new AutoContinueService(Ui, Wake, Settings, State, StateStore, log, Loc, () => Now);
    }

    public FakeWorkBuddyUi Ui { get; } = new();

    public FakeWakeScheduler Wake { get; } = new();

    public AppSettings Settings { get; } = new()
    {
        StartMonitoringOnLaunch = false,
        TargetEdition = TargetEdition.Both,
        TriggerOffsetSeconds = 5,
        CooldownSeconds = 120,
        WakeFromSleep = true,
        Language = "zh-CN",
    };

    public AppState State { get; }

    public StateStore StateStore { get; }

    public LocalizationService Loc { get; } = new();

    public AutoContinueService Service { get; }

    public string Directory { get; }

    public DateTimeOffset Now { get; set; }

    public void Dispose()
    {
        Service.Dispose();
        try
        {
            System.IO.Directory.Delete(Directory, true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
