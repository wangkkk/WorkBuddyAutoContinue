using FlaUI.UIA3;
using WorkBuddyAutoContinue.Models;

namespace WorkBuddyAutoContinue.Services;

public sealed class WorkBuddyUiAutomation : IWorkBuddyUi
{
    private readonly ContinuationSender _sender;
    private UIA3Automation? _automation;

    public WorkBuddyUiAutomation(LocalizationService localization)
    {
        _sender = new ContinuationSender(localization);
    }

    // Created lazily on the monitor loop thread; UIA COM objects stay on the thread that created them.
    private UIA3Automation Automation => _automation ??= new UIA3Automation();

    public IReadOnlyList<WorkBuddyWindow> FindWindows(TargetEdition target) => WorkBuddyWindowLocator.Find(target);

    public IReadOnlyList<string> ReadTexts(WorkBuddyWindow window) =>
        WorkBuddyAccessibilityReader.ReadTexts(Automation, window.Handle);

    public SendOutcome SendContinuation(WorkBuddyWindow window, string text) =>
        _sender.Send(Automation, window, text);

    public void Dispose()
    {
        _automation?.Dispose();
        _automation = null;
    }
}
