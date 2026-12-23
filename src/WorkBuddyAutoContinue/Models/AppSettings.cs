using System.Globalization;

namespace WorkBuddyAutoContinue.Models;

public sealed class AppSettings
{
    public bool StartMonitoringOnLaunch { get; set; } = true;

    public TargetEdition TargetEdition { get; set; } = TargetEdition.Both;

    public int TriggerOffsetSeconds { get; set; } = 5;

    public int CooldownSeconds { get; set; } = 120;

    public int ManualIgnoreHours { get; set; }

    public bool WakeFromSleep { get; set; } = true;

    public bool AlwaysUseFirstPreset { get; set; }

    public string Language { get; set; } = "";

    public List<string> Presets { get; set; } = [];

    public const int MinTriggerOffsetSeconds = 0;
    public const int MaxTriggerOffsetSeconds = 600;
    public const int MinCooldownSeconds = 30;
    public const int MaxCooldownSeconds = 3600;
    public const int MaxManualIgnoreHours = 168;

    private readonly object _presetsGate = new();

    public int PickPresetIndex(int continuationCount, int presetCount) =>
        AlwaysUseFirstPreset ? 0 : Math.Min(continuationCount, presetCount - 1);

    public string[] GetPresetsSnapshot()
    {
        lock (_presetsGate)
        {
            return [.. Presets];
        }
    }

    public void SetPresets(IEnumerable<string> presets)
    {
        lock (_presetsGate)
        {
            Presets = [.. presets];
        }
    }

    public void Normalize()
    {
        if (!Enum.IsDefined(TargetEdition))
        {
            TargetEdition = TargetEdition.Both;
        }

        TriggerOffsetSeconds = Math.Clamp(TriggerOffsetSeconds, MinTriggerOffsetSeconds, MaxTriggerOffsetSeconds);
        CooldownSeconds = Math.Clamp(CooldownSeconds, MinCooldownSeconds, MaxCooldownSeconds);
        ManualIgnoreHours = Math.Clamp(ManualIgnoreHours, 0, MaxManualIgnoreHours);

        if (string.IsNullOrWhiteSpace(Language))
        {
            Language = CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
                ? "zh-CN"
                : "en-US";
        }
        else if (Language is not ("zh-CN" or "en-US"))
        {
            Language = "zh-CN";
        }

        lock (_presetsGate)
        {
            if (Presets.Count == 0)
            {
                Presets = [.. DefaultPresets.For(Language)];
            }
        }
    }
}

public static class DefaultPresets
{
    private static readonly string[] Chinese =
    [
        "请继续完成未完成的任务。",
        "继续，接着刚才的进度往下做，不要重复已经完成的内容。",
        "请继续推进当前任务；如果已经全部完成，请检查结果并简要汇总。",
    ];

    private static readonly string[] English =
    [
        "Please resume the unfinished tasks.",
        "Continue from where you left off. Do not repeat work that is already done.",
        "Keep going with the current task. If everything is complete, review the result and summarize it briefly.",
    ];

    public static string[] For(string language) => language == "en-US" ? [.. English] : [.. Chinese];
}
