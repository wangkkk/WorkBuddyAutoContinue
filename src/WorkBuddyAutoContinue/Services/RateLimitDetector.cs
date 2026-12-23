using System.Globalization;
using System.Text.RegularExpressions;
using WorkBuddyAutoContinue.Models;

namespace WorkBuddyAutoContinue.Services;

public static partial class RateLimitDetector
{
    private static readonly TimeZoneInfo ChinaZone =
        TimeZoneInfo.CreateCustomTimeZone("China Standard Time", TimeSpan.FromHours(8), "China Standard Time", "China Standard Time");

    private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");

    private static readonly string[] MonthNameFormats =
    [
        "d MMM yyyy",
        "d MMMM yyyy",
        "MMM d, yyyy",
        "MMM d yyyy",
        "MMMM d, yyyy",
        "MMMM d yyyy",
    ];

    public static RateLimitNotice? Parse(string text, DateTimeOffset now, TimeZoneInfo? localZone = null) =>
        TryParse(Clean(text), now, localZone ?? TimeZoneInfo.Local, out var notice) ? notice : null;

    public static RateLimitNotice? Detect(IEnumerable<string> fragments, DateTimeOffset now, TimeZoneInfo? localZone = null)
    {
        var zone = localZone ?? TimeZoneInfo.Local;
        var texts = fragments.Select(Clean).Where(text => text.Length > 0).ToList();
        var matches = new List<RateLimitNotice>();

        for (var i = 0; i < texts.Count; i++)
        {
            if (TryParse(texts[i], now, zone, out var single))
            {
                matches.Add(single);
            }

            if (i + 1 < texts.Count && texts[i].Length + texts[i + 1].Length < 600 &&
                TryParse(texts[i] + " " + texts[i + 1], now, zone, out var pair))
            {
                matches.Add(pair);
            }

            if (i + 2 < texts.Count && texts[i].Length + texts[i + 1].Length + texts[i + 2].Length < 600 &&
                TryParse(texts[i] + " " + texts[i + 1] + " " + texts[i + 2], now, zone, out var triple))
            {
                matches.Add(triple);
            }
        }

        return matches.Count == 0 ? null : matches.MaxBy(notice => notice.ResetAt);
    }

    private static bool TryParse(string text, DateTimeOffset now, TimeZoneInfo localZone, out RateLimitNotice notice)
    {
        notice = null!;
        if (text.Length == 0 || !LimitSignalRegex().IsMatch(text) || !ResetSignalRegex().IsMatch(text))
        {
            return false;
        }

        var candidates = ExtractCandidates(text, now, localZone);
        if (candidates.Count == 0)
        {
            return false;
        }

        var resetKeywords = ResetKeywordRegex().Matches(text).Select(match => match.Index).ToList();
        var best = candidates[0];
        var bestDistance = int.MaxValue;

        foreach (var candidate in candidates)
        {
            var distance = resetKeywords.Count == 0
                ? candidate.Index
                : resetKeywords.Min(keywordIndex => Math.Abs(candidate.Index - keywordIndex));

            if (distance < bestDistance)
            {
                best = candidate;
                bestDistance = distance;
            }
        }

        notice = new RateLimitNotice(best.Value, text);
        return true;
    }

    private static List<TimeCandidate> ExtractCandidates(string text, DateTimeOffset now, TimeZoneInfo localZone)
    {
        var candidates = new List<TimeCandidate>();
        var zone = CjkRegex().IsMatch(text) ? ChinaZone : localZone;

        foreach (Match match in ChineseAbsoluteRegex().Matches(text))
        {
            if (TryBuild(
                    match.Groups["y"].Value,
                    match.Groups["mo"].Value,
                    match.Groups["d"].Value,
                    match.Groups["h"].Value,
                    match.Groups["mi"].Value,
                    OptionalSeconds(match),
                    zone,
                    out var value))
            {
                candidates.Add(new TimeCandidate(match.Index, value));
            }
        }

        foreach (Match match in DayFirstRegex().Matches(text))
        {
            if (TryParseDayFirst(match, localZone, out var value))
            {
                candidates.Add(new TimeCandidate(match.Index, value));
            }
        }

        foreach (Match match in MonthNameRegex().Matches(text))
        {
            if (TryParseMonthName(match, localZone, out var value))
            {
                candidates.Add(new TimeCandidate(match.Index, value));
            }
        }

        foreach (Match match in ChineseRelativeDayRegex().Matches(text))
        {
            if (TryParseChineseRelativeDay(match, now, localZone, out var value))
            {
                candidates.Add(new TimeCandidate(match.Index, value));
            }
        }

        foreach (Match match in EnglishRelativeDayRegex().Matches(text))
        {
            if (TryParseEnglishRelativeDay(match, now, localZone, out var value))
            {
                candidates.Add(new TimeCandidate(match.Index, value));
            }
        }

        foreach (Match match in DurationAfterRegex().Matches(text))
        {
            if (TryParseDuration(match, now, out var value))
            {
                candidates.Add(new TimeCandidate(match.Index, value));
            }
        }

        foreach (Match match in DurationInRegex().Matches(text))
        {
            if (TryParseDuration(match, now, out var value))
            {
                candidates.Add(new TimeCandidate(match.Index, value));
            }
        }

        return candidates;
    }

    private static bool TryParseDayFirst(Match match, TimeZoneInfo zone, out DateTimeOffset value)
    {
        value = default;
        if (!TryBuild(
                match.Groups["y"].Value,
                match.Groups["mo"].Value,
                match.Groups["d"].Value,
                match.Groups["h"].Value,
                match.Groups["mi"].Value,
                OptionalSeconds(match),
                zone,
                out value))
        {
            return false;
        }

        return ApplyAmPm(match.Groups["ampm"].Value, ref value);
    }

    private static bool TryParseMonthName(Match match, TimeZoneInfo zone, out DateTimeOffset value)
    {
        value = default;
        var dateText = match.Groups["date"].Value;
        if (!DateTime.TryParseExact(dateText, MonthNameFormats, EnglishCulture, DateTimeStyles.AllowWhiteSpaces, out var date))
        {
            return false;
        }

        if (!int.TryParse(match.Groups["h"].Value, out var hour) ||
            !int.TryParse(match.Groups["mi"].Value, out var minute) ||
            !TryParseSeconds(match, out var second))
        {
            return false;
        }

        if (!ApplyAmPmToHour(match.Groups["ampm"].Value, ref hour) || !IsValidTime(hour, minute, second))
        {
            return false;
        }

        return TryCreateLocal(date.Year, date.Month, date.Day, hour, minute, second, zone, out value);
    }

    private static bool TryParseChineseRelativeDay(Match match, DateTimeOffset now, TimeZoneInfo zone, out DateTimeOffset value)
    {
        value = default;
        var dayText = match.Groups["day"].Value;
        var period = dayText is "今晚" or "明晚" ? "晚上" : match.Groups["period"].Value;
        var dayOffset = dayText switch
        {
            "明天" or "明晚" => 1,
            "后天" => 2,
            _ => 0,
        };

        if (!int.TryParse(match.Groups["h"].Value, out var hour) ||
            !int.TryParse(match.Groups["mi"].Value, out var minute) ||
            !TryParseSeconds(match, out var second))
        {
            return false;
        }

        if (period is "下午" or "晚上" && hour < 12)
        {
            hour += 12;
        }
        else if (period == "中午" && hour < 11)
        {
            hour += 12;
        }

        if (!IsValidTime(hour, minute, second))
        {
            return false;
        }

        var nowLocal = TimeZoneInfo.ConvertTime(now, zone);
        var local = nowLocal.Date.AddDays(dayOffset).AddHours(hour).AddMinutes(minute).AddSeconds(second);
        return TryCreateLocal(local.Year, local.Month, local.Day, hour, minute, second, zone, out value);
    }

    private static bool TryParseEnglishRelativeDay(Match match, DateTimeOffset now, TimeZoneInfo zone, out DateTimeOffset value)
    {
        value = default;
        if (!int.TryParse(match.Groups["h"].Value, out var hour) ||
            !int.TryParse(match.Groups["mi"].Value, out var minute) ||
            !TryParseSeconds(match, out var second))
        {
            return false;
        }

        if (!ApplyAmPmToHour(match.Groups["ampm"].Value, ref hour) || !IsValidTime(hour, minute, second))
        {
            return false;
        }

        var nowLocal = TimeZoneInfo.ConvertTime(now, zone);
        var date = nowLocal.Date.AddDays(match.Groups["day"].Value.Equals("tomorrow", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
        return TryCreateLocal(date.Year, date.Month, date.Day, hour, minute, second, zone, out value);
    }

    private static bool TryParseDuration(Match match, DateTimeOffset now, out DateTimeOffset value)
    {
        value = default;
        if (!long.TryParse(match.Groups["n"].Value, out var amount) || amount < 0 || amount > 100_000)
        {
            return false;
        }

        var unit = match.Groups["unit"].Value.ToLowerInvariant();
        var seconds = unit switch
        {
            _ when unit.StartsWith("秒", StringComparison.Ordinal) || unit.StartsWith("second", StringComparison.Ordinal) => amount,
            _ when unit.StartsWith("分", StringComparison.Ordinal) || unit.StartsWith("minute", StringComparison.Ordinal) => amount * 60,
            _ => amount * 3600,
        };

        if (seconds > (long)TimeSpan.FromDays(30).TotalSeconds)
        {
            return false;
        }

        value = now.AddSeconds(seconds);
        return true;
    }

    private static bool TryBuild(
        string yearText,
        string monthText,
        string dayText,
        string hourText,
        string minuteText,
        int second,
        TimeZoneInfo zone,
        out DateTimeOffset value)
    {
        value = default;
        if (!int.TryParse(yearText, out var year) ||
            !int.TryParse(monthText, out var month) ||
            !int.TryParse(dayText, out var day) ||
            !int.TryParse(hourText, out var hour) ||
            !int.TryParse(minuteText, out var minute) ||
            !IsValidTime(hour, minute, second))
        {
            return false;
        }

        return TryCreateLocal(year, month, day, hour, minute, second, zone, out value);
    }

    private static bool TryCreateLocal(int year, int month, int day, int hour, int minute, int second, TimeZoneInfo zone, out DateTimeOffset value)
    {
        value = default;
        try
        {
            var local = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
            value = new DateTimeOffset(local, zone.GetUtcOffset(local));
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static bool ApplyAmPm(string suffix, ref DateTimeOffset value)
    {
        if (string.IsNullOrEmpty(suffix))
        {
            return true;
        }

        var local = value.DateTime;
        var hour = local.Hour;
        if (!ApplyAmPmToHour(suffix, ref hour))
        {
            return false;
        }

        value = value.AddHours(hour - local.Hour);
        return true;
    }

    private static bool ApplyAmPmToHour(string suffix, ref int hour)
    {
        if (string.IsNullOrEmpty(suffix))
        {
            return hour <= 23;
        }

        if (hour is < 1 or > 12)
        {
            return false;
        }

        if (suffix.Equals("pm", StringComparison.OrdinalIgnoreCase) && hour < 12)
        {
            hour += 12;
        }
        else if (suffix.Equals("am", StringComparison.OrdinalIgnoreCase) && hour == 12)
        {
            hour = 0;
        }

        return true;
    }

    private static bool IsValidTime(int hour, int minute, int second) =>
        hour is >= 0 and <= 23 && minute is >= 0 and <= 59 && second is >= 0 and <= 59;

    private static int OptionalSeconds(Match match) =>
        match.Groups["s"].Success && int.TryParse(match.Groups["s"].Value, out var second) ? second : 0;

    private static bool TryParseSeconds(Match match, out int second)
    {
        second = 0;
        return !match.Groups["s"].Success || int.TryParse(match.Groups["s"].Value, out second);
    }

    private static string Clean(string text) =>
        text.Length == 0
            ? ""
            : WhitespaceRegex().Replace(text.Replace('\u00A0', ' ').Replace('\u202F', ' '), " ").Trim();

    private readonly record struct TimeCandidate(int Index, DateTimeOffset Value);

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"[\u4e00-\u9fff]")]
    private static partial Regex CjkRegex();

    [GeneratedRegex(@"频率限制|频控限制|使用量.{0,40}重置|用量.{0,40}重置|使用量已超出|免费使用量|免费额度|额度已超出|用量已超出|exceeded the rate limit|exceeds the rate limit|rate limit has been reached|has reached the rate limit|rate limit reached|usage will reset (?:at|in)|free service will resume at", RegexOptions.IgnoreCase)]
    private static partial Regex LimitSignalRegex();

    [GeneratedRegex(@"重置|恢复|解除|\breset(?:s|ting)?\b|\bresum(?:e|es|ing)\b|available again", RegexOptions.IgnoreCase)]
    private static partial Regex ResetSignalRegex();

    [GeneratedRegex(@"重置|恢复|解除|\breset|\bresum(?:e|es)?\b|available again", RegexOptions.IgnoreCase)]
    private static partial Regex ResetKeywordRegex();

    [GeneratedRegex(@"(?<y>\d{4})\s*[-/.年]\s*(?<mo>\d{1,2})\s*[-/.月]\s*(?<d>\d{1,2})\s*日?\s*[,，]?\s*(?<h>\d{1,2})\s*[:：]\s*(?<mi>\d{2})(?:\s*[:：]\s*(?<s>\d{2}))?")]
    private static partial Regex ChineseAbsoluteRegex();

    [GeneratedRegex(@"(?<d>\d{1,2})/(?<mo>\d{1,2})/(?<y>\d{4})(?:\s*,\s*|\s+)(?<h>\d{1,2})\s*:\s*(?<mi>\d{2})(?:\s*:\s*(?<s>\d{2}))?\s*(?<ampm>am|pm)?", RegexOptions.IgnoreCase)]
    private static partial Regex DayFirstRegex();

    [GeneratedRegex(@"(?<date>(?:\d{1,2}\s+[A-Za-z]{3,9}\s+\d{4}|[A-Za-z]{3,9}\s+\d{1,2},?\s+\d{4}))(?:\s*,\s*|\s+(?:at\s+)?)(?<h>\d{1,2})\s*:\s*(?<mi>\d{2})(?:\s*:\s*(?<s>\d{2}))?\s*(?<ampm>am|pm)?", RegexOptions.IgnoreCase)]
    private static partial Regex MonthNameRegex();

    [GeneratedRegex(@"(?<day>今天|明天|后天|今晚|明晚)\s*(?<period>早上|上午|中午|下午|晚上)?\s*(?<h>\d{1,2})\s*[:：]\s*(?<mi>\d{2})(?:\s*[:：]\s*(?<s>\d{2}))?")]
    private static partial Regex ChineseRelativeDayRegex();

    [GeneratedRegex(@"\b(?<day>today|tomorrow)(?:\s+at)?\s+(?<h>\d{1,2})\s*:\s*(?<mi>\d{2})(?:\s*:\s*(?<s>\d{2}))?\s*(?<ampm>am|pm)?", RegexOptions.IgnoreCase)]
    private static partial Regex EnglishRelativeDayRegex();

    [GeneratedRegex(@"(?<n>\d+)\s*(?<unit>秒钟?|秒|分钟|小时|seconds?|minutes?|hours?)\s*(?:later|from\s+now|后|之后)", RegexOptions.IgnoreCase)]
    private static partial Regex DurationAfterRegex();

    [GeneratedRegex(@"\bin\s+(?<n>\d+)\s*(?<unit>seconds?|minutes?|hours?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DurationInRegex();
}
