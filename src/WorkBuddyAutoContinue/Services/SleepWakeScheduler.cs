using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WorkBuddyAutoContinue.Services;

public sealed class SleepWakeScheduler : IWakeScheduler, IDisposable
{
    private readonly object _gate = new();
    private IntPtr _timer;

    public string? LastError { get; private set; }

    public bool Arm(DateTimeOffset targetAt)
    {
        lock (_gate)
        {
            if (_timer == IntPtr.Zero)
            {
                _timer = CreateWaitableTimerW(IntPtr.Zero, false, null);
                if (_timer == IntPtr.Zero)
                {
                    LastError = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return false;
                }
            }

            CancelWaitableTimer(_timer);
            var remaining = targetAt - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                LastError = null;
                return true;
            }

            // Negative due time means relative; fResume=TRUE is what wakes the machine from sleep.
            var dueTime = -remaining.Ticks;
            if (!SetWaitableTimer(_timer, ref dueTime, 0, IntPtr.Zero, IntPtr.Zero, true))
            {
                LastError = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                return false;
            }

            LastError = null;
            return true;
        }
    }

    public void Cancel()
    {
        lock (_gate)
        {
            if (_timer != IntPtr.Zero)
            {
                CancelWaitableTimer(_timer);
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_timer != IntPtr.Zero)
            {
                CancelWaitableTimer(_timer);
                CloseHandle(_timer);
                _timer = IntPtr.Zero;
            }
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWaitableTimerW(IntPtr lpTimerAttributes, [MarshalAs(UnmanagedType.Bool)] bool bManualReset, string? lpTimerName);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWaitableTimer(
        IntPtr hTimer,
        [In] ref long pDueTime,
        int lPeriod,
        IntPtr pfnCompletionRoutine,
        IntPtr lpArgToCompletionRoutine,
        [MarshalAs(UnmanagedType.Bool)] bool fResume);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CancelWaitableTimer(IntPtr hTimer);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);
}
