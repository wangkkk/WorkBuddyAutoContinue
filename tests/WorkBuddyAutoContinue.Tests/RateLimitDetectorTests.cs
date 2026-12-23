using WorkBuddyAutoContinue.Services;
using Xunit;

namespace WorkBuddyAutoContinue.Tests;

public sealed class RateLimitDetectorTests
{
    private static readonly TimeSpan ChinaOffset = TimeSpan.FromHours(8);
    private static readonly TimeZoneInfo LocalZone = TimeZoneInfo.CreateCustomTimeZone("Test+8", ChinaOffset, "Test+8", "Test+8");
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 8, 0, 0, ChinaOffset);

    [Theory]
    [InlineData("您使用 DeepSeek-V4 模型的免费额度已超出频率限制，可在 2026-12-22 09:30:00 重置后继续使用。您可以消耗积分继续使用该模型，或切换至其他模型。")]
    [InlineData("您使用 GLM 模型的用量已超出频率限制，可在 2026-12-22 09:30:00 重置后继续使用。")]
    [InlineData("当前免费使用量已超出频率限制，可在2026-12-22 09:30:00重置后使用。您可消耗积分继续使用或切换至其他模型。")]
    [InlineData("当前使用量已超出频率限制，可在2026-12-22 09:30:00重置后使用。")]
    [InlineData("您的使用量将在 2026-12-22 09:30:00 重置。请稍后再试，或切换到其他模型继续使用")]
    [InlineData("当前已达到频控限制，使用该模型将收费，将在2026-12-22 09:30:00时恢复免费服务。")]
    public void ParsesChineseResetMessages(string text)
    {
        var notice = RateLimitDetector.Parse(text, Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 0, ChinaOffset), notice.ResetAt);
    }

    [Theory]
    [InlineData("Your free usage of DeepSeek-V4 has exceeded the rate limit and can reset at 22/12/2026, 09:30:00. You can spend credits to keep using this model or switch to another model.")]
    [InlineData("Your usage of GLM has exceeded the rate limit and can reset at 22/12/2026, 09:30:00. You can switch to another model first.")]
    [InlineData("Your usage has exceeded the rate limit and can reset at 22/12/2026, 09:30:00. You can switch to another model first.")]
    [InlineData("Your usage will reset at 22/12/2026, 09:30:00. Please try again later, or switch to another model to continue")]
    [InlineData("The rate limit has been reached. Using this model will incur charges. Free service will resume at 22/12/2026, 09:30:00.")]
    public void ParsesEnglishResetMessages(string text)
    {
        var notice = RateLimitDetector.Parse(text, Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 0, ChinaOffset), notice.ResetAt);
    }

    [Fact]
    public void ParsesEnglishTitleAndMessageInSeparateUiTexts()
    {
        string[] fragments =
        [
            "Usage exceeds the rate limit for the current model",
            "Your usage will reset at 22/12/2026, 09:30:00. Please try again later, or switch to another model to continue",
        ];

        var notice = RateLimitDetector.Detect(fragments, Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 0, ChinaOffset), notice.ResetAt);
    }

    [Fact]
    public void ParsesChineseTitleAndMessageSeparatedByAnotherText()
    {
        string[] fragments =
        [
            "使用量超过当前模型的频率限制",
            "查看详情",
            "您的使用量将在 2026-12-22 09:30:00 重置。请稍后再试，或切换到其他模型继续使用",
        ];

        var notice = RateLimitDetector.Detect(fragments, Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 0, ChinaOffset), notice.ResetAt);
    }

    [Fact]
    public void ChineseAbsoluteTimeIsShanghaiWallClockRegardlessOfLocalZone()
    {
        var utc = TimeZoneInfo.Utc;
        var text = "您的使用量将在 2026-12-22 09:30:00 重置。";

        var notice = RateLimitDetector.Parse(text, Now, utc);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 0, ChinaOffset), notice.ResetAt);
    }

    [Fact]
    public void ParsesChineseTimeWithoutSeconds()
    {
        var notice = RateLimitDetector.Parse("您的使用量将在 2026-12-22 09:30 重置。", Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 0, ChinaOffset), notice.ResetAt);
    }

    [Fact]
    public void ParsesChineseRelativeDay()
    {
        var notice = RateLimitDetector.Parse("您的使用量将在 明天早上 9:30 重置。", Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 0, ChinaOffset), notice.ResetAt);
    }

    [Fact]
    public void ParsesChineseEveningRelativeDay()
    {
        var notice = RateLimitDetector.Parse("您的使用量将在 明晚 9:30 重置。", Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 21, 30, 0, ChinaOffset), notice.ResetAt);
    }

    [Fact]
    public void ParsesChineseDuration()
    {
        var notice = RateLimitDetector.Parse("当前使用量已超出频率限制，可在30分钟后重置后使用。", Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(Now.AddMinutes(30), notice.ResetAt);
    }

    [Fact]
    public void ParsesEnglishMonthNameWithAmPm()
    {
        var notice = RateLimitDetector.Parse("Your usage will reset at December 22, 2026 at 9:30 AM.", Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 0, ChinaOffset), notice.ResetAt);
    }

    [Fact]
    public void ParsesEnglishMonthNameWithSeconds()
    {
        var notice = RateLimitDetector.Parse("Your usage has exceeded the rate limit and can reset at 22 Dec 2026, 09:30:45.", Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 45, ChinaOffset), notice.ResetAt);
    }

    [Fact]
    public void ParsesEnglishRelativeDuration()
    {
        var notice = RateLimitDetector.Parse("Your usage will reset in 30 minutes.", Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(Now.AddMinutes(30), notice.ResetAt);
    }

    [Theory]
    [InlineData("Session Limit Reached")]
    [InlineData("Next quota refresh: 22/12/2026, 09:30:00")]
    [InlineData("Reset time: 22/12/2026, 09:30:00")]
    [InlineData("当前模型用量已达今日上限，请切换模型或稍后重试。")]
    [InlineData("该模型已到达使用限额，请切换其他模型或联系企业管理员调整额度。")]
    [InlineData("The meeting is at 22/12/2026, 09:30:00")]
    [InlineData("您的使用量已超出频率限制，请稍后重试。")]
    public void IgnoresTextsWithoutRateLimitResetNotice(string text)
    {
        Assert.Null(RateLimitDetector.Parse(text, Now, LocalZone));
    }

    [Fact]
    public void PicksLatestResetWhenSeveralNoticesAreVisible()
    {
        string[] fragments =
        [
            "您的使用量将在 2026-12-21 09:00:00 重置。",
            "您的使用量将在 2026-12-22 09:30:00 重置。",
        ];

        var notice = RateLimitDetector.Detect(fragments, Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 0, ChinaOffset), notice.ResetAt);
    }

    [Fact]
    public void ChoosesTimeClosestToResetKeyword()
    {
        var text = "Your usage has exceeded the rate limit since 20/12/2026, 08:00:00 and can reset at 22/12/2026, 09:30:00.";

        var notice = RateLimitDetector.Parse(text, Now, LocalZone);

        Assert.NotNull(notice);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 9, 30, 0, ChinaOffset), notice.ResetAt);
    }
}
