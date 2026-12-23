using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace WorkBuddyAutoContinue.Services;

public enum WakeTimerState
{
    Enabled,
    Disabled,
    Unavailable,
}

public sealed record WakeTimerStatus(WakeTimerState State, int AcIndex, int DcIndex, bool? OnAc)
{
    public bool NeedsAttention => State != WakeTimerState.Enabled;

    public bool CanAutoEnable => State == WakeTimerState.Disabled;
}

public sealed partial class WakeTimerPolicy
{
    private const string SubSleep = "238c9fa8-0aad-41ed-83f4-97be242c8f20";
    private const string AllowWakeTimers = "bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d";

    public WakeTimerStatus Query()
    {
        var indices = ReadIndices();
        if (indices is null)
        {
            return new WakeTimerStatus(WakeTimerState.Unavailable, 0, 0, ReadOnAcPower());
        }

        var (ac, dc) = indices.Value;
        var onAc = ReadOnAcPower();
        var enabled = onAc switch
        {
            true => ac == 1,
            false => dc == 1,
            null => ac == 1 && dc == 1,
        };

        return new WakeTimerStatus(enabled ? WakeTimerState.Enabled : WakeTimerState.Disabled, ac, dc, onAc);
    }

    public bool TryEnable()
    {
        RunPowerCfg($"/setacvalueindex SCHEME_CURRENT {SubSleep} {AllowWakeTimers} 1");
        RunPowerCfg($"/setdcvalueindex SCHEME_CURRENT {SubSleep} {AllowWakeTimers} 1");
        RunPowerCfg("/setactive SCHEME_CURRENT");
        return Query().State == WakeTimerState.Enabled;
    }

    public void OpenSystemSettings()
    {
        var status = Query();
        var startInfo = status.State == WakeTimerState.Unavailable
            ? new ProcessStartInfo("ms-settings:powersleep") { UseShellExecute = true }
            : new ProcessStartInfo("control.exe", "powercfg.cpl,,3") { UseShellExecute = true };
        Process.Start(startInfo);
    }

    internal static (int Ac, int Dc)? ParseIndices(string output)
    {
        var matches = IndexRegex().Matches(output);
        if (matches.Count < 2)
        {
            return null;
        }

        var ac = Convert.ToInt32(matches[^2].Groups[1].Value, 16);
        var dc = Convert.ToInt32(matches[^1].Groups[1].Value, 16);
        return (ac, dc);
    }

    private static (int Ac, int Dc)? ReadIndices()
    {
        var (exitCode, output) = RunPowerCfg("/q SCHEME_CURRENT SUB_SLEEP RTCWAKE");
        return exitCode == 0 ? ParseIndices(output) : null;
    }

    private static (int ExitCode, string Output) RunPowerCfg(string arguments)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("powercfg.exe", arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            },
        };

        process.Start();
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit(5000);
        return (process.HasExited ? process.ExitCode : -1, output);
    }

    private static bool? ReadOnAcPower()
    {
        if (!GetSystemPowerStatus(out var status))
        {
            return null;
        }

        return status.ACLineStatus switch
        {
            0 => false,
            1 => true,
            _ => null,
        };
    }

    [GeneratedRegex(@"0x([0-9A-Fa-f]{1,8})")]
    private static partial Regex IndexRegex();

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
}
