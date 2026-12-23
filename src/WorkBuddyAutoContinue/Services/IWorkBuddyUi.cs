using WorkBuddyAutoContinue.Models;

namespace WorkBuddyAutoContinue.Services;

public interface IWorkBuddyUi : IDisposable
{
    IReadOnlyList<WorkBuddyWindow> FindWindows(TargetEdition target);

    IReadOnlyList<string> ReadTexts(WorkBuddyWindow window);

    SendOutcome SendContinuation(WorkBuddyWindow window, string text);
}
