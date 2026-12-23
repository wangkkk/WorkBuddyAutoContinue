using WorkBuddyAutoContinue.Services;
using Xunit;

namespace WorkBuddyAutoContinue.Tests;

public sealed class WakeTimerPolicyTests
{
    [Fact]
    public void ParsesChinesePowerCfgOutput()
    {
        const string output = """
            电源方案 GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (平衡)
              GUID 别名: SCHEME_BALANCED
              子组 GUID: 238c9fa8-0aad-41ed-83f4-97be242c8f20  (睡眠)
                GUID 别名: SUB_SLEEP
                电源设置 GUID: bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d  (允许使用唤醒定时器)
                  GUID 别名: RTCWAKE
                  可能的设置索引: 000
                  可能的设置友好名称: 禁用
                  可能的设置索引: 001
                  可能的设置友好名称: 启用
                  可能的设置索引: 002
                  可能的设置友好名称: 仅限重要的唤醒计算器
                当前交流电源设置索引: 0x00000001
                当前直流电源设置索引: 0x00000000
            """;

        Assert.Equal((1, 0), WakeTimerPolicy.ParseIndices(output));
    }

    [Fact]
    public void ParsesEnglishPowerCfgOutput()
    {
        const string output = """
            Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)
              Subgroup GUID: 238c9fa8-0aad-41ed-83f4-97be242c8f20  (Sleep)
                Power Setting GUID: bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d  (Allow wake timers)
                  Current AC Power Setting Index: 0x00000002
                  Current DC Power Setting Index: 0x00000001
            """;

        Assert.Equal((2, 1), WakeTimerPolicy.ParseIndices(output));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Invalid Parameters -- Try \"/?\" for help")]
    [InlineData("Power Setting GUID: bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d  (Allow wake timers)")]
    public void ReturnsNullWhenSettingIsMissing(string output)
    {
        Assert.Null(WakeTimerPolicy.ParseIndices(output));
    }
}
