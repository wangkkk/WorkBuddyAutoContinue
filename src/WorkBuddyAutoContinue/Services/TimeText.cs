using System.Globalization;

namespace WorkBuddyAutoContinue.Services;

public static class TimeText
{
    public static string Short(DateTimeOffset value)
    {
        var local = value.ToLocalTime();
        return local.Year == DateTimeOffset.Now.Year
            ? local.ToString("MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    }

    public static string Full(DateTimeOffset value) =>
        value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    public static string Clock(DateTimeOffset value) =>
        value.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    public static string FormatCountdown(TimeSpan remaining, string dayUnit)
    {
        if (remaining <= TimeSpan.Zero)
        {
            remaining = TimeSpan.Zero;
        }

        var totalHours = (int)remaining.TotalHours;
        return totalHours >= 24
            ? $"{totalHours / 24}{dayUnit} {totalHours % 24:00}:{remaining.Minutes:00}:{remaining.Seconds:00}"
            : $"{totalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}";
    }
}
