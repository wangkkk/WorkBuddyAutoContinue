using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using WorkBuddyAutoContinue.Models;

namespace WorkBuddyAutoContinue.Services;

internal static class WorkBuddyWindowLocator
{
    private const string MainWindowClass = "Chrome_WidgetWin_1";
    private const int GwOwner = 4;

    private static readonly (string ProcessName, WorkBuddyEdition Edition)[] KnownProcesses =
    [
        ("WorkBuddy-app", WorkBuddyEdition.China),
        ("WorkBuddy", WorkBuddyEdition.China),
        ("WorkBuddyAI-app", WorkBuddyEdition.International),
        ("WorkBuddyAI", WorkBuddyEdition.International),
    ];

    public static IReadOnlyList<WorkBuddyWindow> Find(TargetEdition target)
    {
        var processes = new Dictionary<int, (string ProcessName, WorkBuddyEdition Edition)>();
        foreach (var (processName, edition) in KnownProcesses)
        {
            if (!Matches(target, edition))
            {
                continue;
            }

            foreach (var process in Process.GetProcessesByName(processName))
            {
                processes[process.Id] = (processName, edition);
                process.Dispose();
            }
        }

        if (processes.Count == 0)
        {
            return [];
        }

        var windows = new List<WorkBuddyWindow>();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle) || GetWindow(handle, GwOwner) != IntPtr.Zero)
            {
                return true;
            }

            GetWindowThreadProcessId(handle, out var processId);
            if (!processes.TryGetValue((int)processId, out var process) || GetClassName(handle, out var className) is false || className != MainWindowClass)
            {
                return true;
            }

            var title = GetWindowText(handle);
            if (string.IsNullOrWhiteSpace(title))
            {
                return true;
            }

            windows.Add(new WorkBuddyWindow(handle, (int)processId, process.ProcessName, process.Edition, title, IsIconic(handle)));
            return true;
        }, IntPtr.Zero);

        return windows;
    }

    private static bool Matches(TargetEdition target, WorkBuddyEdition edition) => target switch
    {
        TargetEdition.Both => true,
        TargetEdition.China => edition == WorkBuddyEdition.China,
        TargetEdition.International => edition == WorkBuddyEdition.International,
        _ => false,
    };

    private static bool GetClassName(IntPtr handle, out string className)
    {
        var buffer = new StringBuilder(128);
        var length = GetClassNameW(handle, buffer, buffer.Capacity);
        className = length > 0 ? buffer.ToString(0, length) : "";
        return length > 0;
    }

    private static string GetWindowText(IntPtr handle)
    {
        var buffer = new StringBuilder(512);
        var length = GetWindowTextW(handle, buffer, buffer.Capacity);
        return length > 0 ? buffer.ToString(0, length) : "";
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr handle, int command);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr handle, StringBuilder buffer, int capacity);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr handle, StringBuilder buffer, int capacity);
}
