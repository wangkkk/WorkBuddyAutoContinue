using WorkBuddyAutoContinue.Services;
using Xunit;

namespace WorkBuddyAutoContinue.Tests;

public sealed class PlaceholderTests
{
    [Theory]
    [InlineData("\uFEFF\nWhat can I help you with today? Type @ to add context or / to use skills and commands.")]
    [InlineData("\uFEFF\n今天帮你做些什么？@ 添加上下文，/调用技能与指令")]
    [InlineData("\uFEFF\nAsk anything. Use @ to add context and / for skills and commands.")]
    [InlineData("Ask anything. Use @ to add context and / for skills and commands.")]
    [InlineData("Type a message...")]
    [InlineData("输入消息...")]
    public void RecognizesChromiumPlaceholderValues(string value) =>
        Assert.True(WorkBuddyAccessibilityReader.LooksLikePlaceholder(value));

    [Theory]
    [InlineData("请继续完成未完成的任务。")]
    [InlineData("Please resume the unfinished tasks.")]
    [InlineData("")]
    public void DoesNotTreatRealInputAsPlaceholder(string value) =>
        Assert.False(WorkBuddyAccessibilityReader.LooksLikePlaceholder(value));
}
