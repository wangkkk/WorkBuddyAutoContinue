using WorkBuddyAutoContinue.Models;
using WorkBuddyAutoContinue.Services;

namespace WorkBuddyAutoContinue.ViewModels;

internal static class PresetText
{
    public static string Next(LocalizationService localization, AppSettings settings, int continuationCount, int presetCount)
    {
        if (presetCount == 0)
        {
            return "";
        }

        if (settings.AlwaysUseFirstPreset)
        {
            return localization["Presets.NextLabelFirst"];
        }

        var index = Math.Min(continuationCount, presetCount - 1);
        var clamped = continuationCount >= presetCount;
        return localization.Format(clamped ? "Presets.NextLabelClamped" : "Presets.NextLabel", index + 1);
    }

    public static string Next(LocalizationService localization, AppSettings settings, int continuationCount) =>
        Next(localization, settings, continuationCount, settings.GetPresetsSnapshot().Length);
}
