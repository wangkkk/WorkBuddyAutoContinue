using WorkBuddyAutoContinue.Models;
using Xunit;

namespace WorkBuddyAutoContinue.Tests;

public sealed class AutoContinueServiceTests
{
    private static readonly TimeSpan ChinaOffset = TimeSpan.FromHours(8);
    private static readonly DateTimeOffset Morning = new(2026, 12, 21, 8, 0, 0, ChinaOffset);

    [Fact]
    public void SchedulesAfterResetPlusOffsetAndSendsExactlyOnce()
    {
        using var harness = new ServiceHarness(Morning);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var resetAt = Morning.AddHours(1.5);
        SetNotice(harness, window, resetAt);

        harness.Service.Tick();

        var scheduled = harness.Service.GetSnapshot();
        Assert.Single(scheduled.Pending);
        Assert.Equal(resetAt.AddSeconds(5), scheduled.NextTrigger!.TargetAt);
        Assert.Equal(resetAt.AddSeconds(5), harness.Wake.ArmedAt);
        Assert.Empty(harness.Ui.Sent);

        harness.Now = resetAt.AddSeconds(4);
        harness.Service.Tick();
        Assert.Empty(harness.Ui.Sent);

        harness.Now = resetAt.AddSeconds(5);
        harness.Service.Tick();
        var sent = Assert.Single(harness.Ui.Sent);
        Assert.Equal("预设一", sent.Text);
        Assert.Equal(1, harness.Service.GetSnapshot().ContinuationCount);
        Assert.Empty(harness.Service.GetSnapshot().Pending);
        Assert.Null(harness.Wake.ArmedAt);

        harness.Now = resetAt.AddSeconds(6);
        harness.Service.Tick();
        harness.Now = resetAt.AddMinutes(5);
        harness.Service.Tick();
        Assert.Single(harness.Ui.Sent);
    }

    [Fact]
    public void PersistedHandledNoticeIsNotSentAgainAfterRestart()
    {
        using var harness = new ServiceHarness(Morning);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var resetAt = Morning.AddHours(1.5);
        SetNotice(harness, window, resetAt);

        harness.Service.Tick();
        harness.Now = resetAt.AddSeconds(5);
        harness.Service.Tick();
        Assert.Single(harness.Ui.Sent);

        var reloadedState = harness.StateStore.Load();
        using var restarted = new ServiceHarness(harness.Now.AddSeconds(30), reloadedState, directory: harness.Directory);
        var restartedWindow = AddWindow(restarted, WorkBuddyEdition.China);
        SetNotice(restarted, restartedWindow, resetAt);

        restarted.Service.Tick();

        Assert.Empty(restarted.Ui.Sent);
        Assert.Empty(restarted.Service.GetSnapshot().Pending);
    }

    [Fact]
    public void AdvancesPresetsAndReusesTheLastOne()
    {
        using var harness = new ServiceHarness(Morning);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var start = Morning;

        for (var hit = 0; hit < 4; hit++)
        {
            var resetAt = start.AddHours(hit + 1);
            SetNotice(harness, window, resetAt);
            harness.Now = resetAt.AddMinutes(-1);
            harness.Service.Tick();
            harness.Now = resetAt.AddSeconds(5);
            harness.Service.Tick();
        }

        Assert.Equal(["预设一", "预设二", "预设三", "预设三"], harness.Ui.Sent.Select(item => item.Text));
        Assert.Equal(4, harness.Service.GetSnapshot().ContinuationCount);
    }

    [Fact]
    public void AlwaysUseFirstPresetSendsFirstPromptEveryTime()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Settings.AlwaysUseFirstPreset = true;
        var window = AddWindow(harness, WorkBuddyEdition.China);

        for (var hit = 0; hit < 3; hit++)
        {
            var resetAt = Morning.AddHours(hit + 1);
            SetNotice(harness, window, resetAt);
            harness.Now = resetAt.AddMinutes(-1);
            harness.Service.Tick();
            harness.Now = resetAt.AddSeconds(5);
            harness.Service.Tick();
        }

        Assert.Equal(["预设一", "预设一", "预设一"], harness.Ui.Sent.Select(item => item.Text));
        Assert.Equal(3, harness.Service.GetSnapshot().ContinuationCount);
    }

    [Fact]
    public void AlwaysUseFirstPresetAppliesToManualTrigger()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Settings.AlwaysUseFirstPreset = true;
        harness.State.ContinuationCount = 2;
        AddWindow(harness, WorkBuddyEdition.China);
        var manualAt = Morning.AddHours(1);
        Assert.True(harness.Service.ScheduleManual(manualAt));

        harness.Now = manualAt;
        harness.Service.Tick();

        var sent = Assert.Single(harness.Ui.Sent);
        Assert.Equal("预设一", sent.Text);
        Assert.Equal(3, harness.Service.GetSnapshot().ContinuationCount);
    }

    [Fact]
    public void NoticeAlreadyExpiredWhenFirstSeenIsIgnored()
    {
        using var harness = new ServiceHarness(Morning.AddHours(2));
        var window = AddWindow(harness, WorkBuddyEdition.China);
        SetNotice(harness, window, Morning.AddHours(1.5));

        harness.Service.Tick();
        harness.Service.Tick();

        Assert.Empty(harness.Ui.Sent);
        Assert.Empty(harness.Service.GetSnapshot().Pending);
        Assert.Equal(1, harness.Service.GetSnapshot().HandledCount);
    }

    [Fact]
    public void CooldownSkipsSecondSendForSameEdition()
    {
        using var harness = new ServiceHarness(Morning);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var firstReset = Morning.AddHours(1.5);
        SetNotice(harness, window, firstReset);
        harness.Service.Tick();
        harness.Now = firstReset.AddSeconds(5);
        harness.Service.Tick();

        var secondReset = firstReset.AddMinutes(1);
        SetNotice(harness, window, secondReset);
        harness.Now = firstReset.AddSeconds(10);
        harness.Service.Tick();
        harness.Now = secondReset.AddSeconds(5);
        harness.Service.Tick();

        Assert.Single(harness.Ui.Sent);
        Assert.Empty(harness.Service.GetSnapshot().Pending);
        Assert.Equal(1, harness.Service.GetSnapshot().ContinuationCount);

        var thirdReset = secondReset.AddMinutes(2);
        SetNotice(harness, window, thirdReset);
        harness.Now = secondReset.AddSeconds(10);
        harness.Service.Tick();
        harness.Now = thirdReset.AddSeconds(5);
        harness.Service.Tick();

        Assert.Equal(2, harness.Ui.Sent.Count);
        Assert.Equal("预设二", harness.Ui.Sent[1].Text);
    }

    [Fact]
    public void MissingWindowAtTriggerTimeSkipsSendAndDoesNotRetry()
    {
        using var harness = new ServiceHarness(Morning);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var resetAt = Morning.AddHours(1.5);
        SetNotice(harness, window, resetAt);
        harness.Service.Tick();

        harness.Ui.Windows.Clear();
        harness.Ui.Texts.Clear();
        harness.Now = resetAt.AddSeconds(5);
        harness.Service.Tick();

        Assert.Empty(harness.Ui.Sent);
        Assert.Empty(harness.Service.GetSnapshot().Pending);
        Assert.Equal(1, harness.Service.GetSnapshot().HandledCount);

        AddWindow(harness, WorkBuddyEdition.China);
        harness.Now = resetAt.AddMinutes(1);
        harness.Service.Tick();

        Assert.Empty(harness.Ui.Sent);
    }

    [Fact]
    public void WakeSchedulerIsNotArmedWhenWakeFromSleepIsOff()
    {
        using var harness = new ServiceHarness(Morning, wake: false);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var resetAt = Morning.AddHours(1.5);
        SetNotice(harness, window, resetAt);

        harness.Service.Tick();

        Assert.Null(harness.Wake.ArmedAt);
        Assert.Single(harness.Service.GetSnapshot().Pending);

        harness.Now = resetAt.AddSeconds(5);
        harness.Service.Tick();
        Assert.Single(harness.Ui.Sent);
    }

    [Fact]
    public void FailedSendDoesNotAdvanceCounter()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Ui.OnSend = (_, _) => new SendOutcome(false, "blocked");
        var window = AddWindow(harness, WorkBuddyEdition.China);

        var firstReset = Morning.AddHours(1.5);
        SetNotice(harness, window, firstReset);
        harness.Service.Tick();
        harness.Now = firstReset.AddSeconds(5);
        harness.Service.Tick();

        Assert.Single(harness.Ui.Sent);
        Assert.Equal(0, harness.Service.GetSnapshot().ContinuationCount);

        harness.Ui.OnSend = null;
        var secondReset = firstReset.AddMinutes(5);
        SetNotice(harness, window, secondReset);
        harness.Now = firstReset.AddMinutes(1);
        harness.Service.Tick();
        harness.Now = secondReset.AddSeconds(5);
        harness.Service.Tick();

        Assert.Equal(2, harness.Ui.Sent.Count);
        Assert.Equal("预设一", harness.Ui.Sent[1].Text);
        Assert.Equal(1, harness.Service.GetSnapshot().ContinuationCount);
    }

    [Fact]
    public void EmptyPresetSkipsSend()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Settings.Presets = ["", "备用"];
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var resetAt = Morning.AddHours(1.5);
        SetNotice(harness, window, resetAt);

        harness.Service.Tick();
        harness.Now = resetAt.AddSeconds(5);
        harness.Service.Tick();

        Assert.Empty(harness.Ui.Sent);
        Assert.Equal(0, harness.Service.GetSnapshot().ContinuationCount);
    }

    [Fact]
    public void ChangingTargetEditionDropsPendingTriggersForOtherEdition()
    {
        using var harness = new ServiceHarness(Morning);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        SetNotice(harness, window, Morning.AddHours(1.5));
        harness.Service.Tick();
        Assert.Single(harness.Service.GetSnapshot().Pending);

        harness.Settings.TargetEdition = TargetEdition.International;
        harness.Service.ApplySettingsChanged();

        Assert.Empty(harness.Service.GetSnapshot().Pending);
        Assert.Null(harness.Wake.ArmedAt);
    }

    [Fact]
    public void BothEditionsCanBeScheduledTogether()
    {
        using var harness = new ServiceHarness(Morning);
        var china = AddWindow(harness, WorkBuddyEdition.China, 1);
        var international = AddWindow(harness, WorkBuddyEdition.International, 2);
        var resetAt = Morning.AddHours(1.5);
        SetNotice(harness, china, resetAt);
        SetNotice(harness, international, resetAt);

        harness.Service.Tick();

        Assert.Equal(2, harness.Service.GetSnapshot().Pending.Count);

        harness.Now = resetAt.AddSeconds(5);
        harness.Service.Tick();

        Assert.Equal(2, harness.Ui.Sent.Count);
        Assert.Equal(2, harness.Service.GetSnapshot().ContinuationCount);
    }

    [Fact]
    public void ManualTriggerSendsAtScheduledTimeWithoutLimitNotice()
    {
        using var harness = new ServiceHarness(Morning);
        AddWindow(harness, WorkBuddyEdition.China);
        var manualAt = Morning.AddHours(1);

        Assert.True(harness.Service.ScheduleManual(manualAt));

        var snapshot = harness.Service.GetSnapshot();
        Assert.Equal(manualAt, snapshot.ManualTriggerAt);
        Assert.Equal(manualAt, snapshot.NextTriggerAt);
        Assert.True(snapshot.NextIsManual);
        Assert.Equal(manualAt, harness.Wake.ArmedAt);
        Assert.Equal(manualAt, harness.StateStore.Load().ManualTriggerAt);

        harness.Now = manualAt.AddSeconds(-1);
        harness.Service.Tick();
        Assert.Empty(harness.Ui.Sent);

        harness.Now = manualAt;
        harness.Service.Tick();

        var sent = Assert.Single(harness.Ui.Sent);
        Assert.Equal("预设一", sent.Text);
        Assert.Equal(1, harness.Service.GetSnapshot().ContinuationCount);
        Assert.Null(harness.Service.GetSnapshot().ManualTriggerAt);
        Assert.Null(harness.Wake.ArmedAt);
        Assert.Null(harness.StateStore.Load().ManualTriggerAt);

        harness.Now = manualAt.AddMinutes(1);
        harness.Service.Tick();
        Assert.Single(harness.Ui.Sent);
    }

    [Fact]
    public void ManualAndAutoTriggersBothRun()
    {
        using var harness = new ServiceHarness(Morning);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var manualAt = Morning.AddHours(1);
        var resetAt = Morning.AddHours(2);
        SetNotice(harness, window, resetAt);
        harness.Service.Tick();

        Assert.True(harness.Service.ScheduleManual(manualAt));
        Assert.Equal(manualAt, harness.Wake.ArmedAt);
        Assert.Equal(manualAt, harness.Service.GetSnapshot().NextTriggerAt);
        Assert.True(harness.Service.GetSnapshot().NextIsManual);

        harness.Now = manualAt;
        harness.Service.Tick();

        var first = Assert.Single(harness.Ui.Sent);
        Assert.Equal("预设一", first.Text);
        Assert.Equal(resetAt.AddSeconds(5), harness.Wake.ArmedAt);
        Assert.Equal(resetAt.AddSeconds(5), harness.Service.GetSnapshot().NextTriggerAt);
        Assert.False(harness.Service.GetSnapshot().NextIsManual);

        harness.Now = resetAt.AddSeconds(5);
        harness.Service.Tick();

        Assert.Equal(["预设一", "预设二"], harness.Ui.Sent.Select(item => item.Text));
        Assert.Equal(2, harness.Service.GetSnapshot().ContinuationCount);
    }

    [Fact]
    public void AutoNoticeInsideManualIgnoreWindowIsIgnoredUntilManualEnds()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Settings.ManualIgnoreHours = 3;
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var manualAt = Morning.AddHours(1);
        var resetAt = Morning.AddHours(2);
        Assert.True(harness.Service.ScheduleManual(manualAt));
        SetNotice(harness, window, resetAt);

        harness.Service.Tick();
        harness.Service.Tick();

        Assert.Empty(harness.Service.GetSnapshot().Pending);
        Assert.Equal(0, harness.Service.GetSnapshot().HandledCount);

        harness.Now = manualAt;
        harness.Service.Tick();
        Assert.Single(harness.Ui.Sent);

        harness.Now = manualAt.AddMinutes(1);
        harness.Service.Tick();

        var pending = Assert.Single(harness.Service.GetSnapshot().Pending);
        Assert.Equal(resetAt.AddSeconds(5), pending.TargetAt);
    }

    [Fact]
    public void AutoNoticeAtManualIgnoreBoundaryIsIgnoredButOutsideIsKept()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Settings.ManualIgnoreHours = 2;
        var china = AddWindow(harness, WorkBuddyEdition.China, 1);
        var international = AddWindow(harness, WorkBuddyEdition.International, 2);
        var manualAt = Morning.AddHours(2);
        Assert.True(harness.Service.ScheduleManual(manualAt));
        SetNotice(harness, china, manualAt.AddHours(2));
        SetNotice(harness, international, manualAt.AddHours(2).AddSeconds(1));

        harness.Service.Tick();

        var pending = Assert.Single(harness.Service.GetSnapshot().Pending);
        Assert.Equal(WorkBuddyEdition.International, pending.Window.Edition);
    }

    [Fact]
    public void AutoNoticeBeforeManualTimeIsStillScheduled()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Settings.ManualIgnoreHours = 4;
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var resetAt = Morning.AddHours(1);
        SetNotice(harness, window, resetAt);
        Assert.True(harness.Service.ScheduleManual(Morning.AddHours(2)));

        harness.Service.Tick();

        var pending = Assert.Single(harness.Service.GetSnapshot().Pending);
        Assert.Equal(resetAt.AddSeconds(5), pending.TargetAt);
    }

    [Fact]
    public void SchedulingManualDropsPendingAutoInsideIgnoreWindow()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Settings.ManualIgnoreHours = 2;
        var window = AddWindow(harness, WorkBuddyEdition.China);
        SetNotice(harness, window, Morning.AddHours(2));
        harness.Service.Tick();
        Assert.Single(harness.Service.GetSnapshot().Pending);

        Assert.True(harness.Service.ScheduleManual(Morning.AddHours(1)));

        Assert.Empty(harness.Service.GetSnapshot().Pending);
        Assert.Equal(0, harness.Service.GetSnapshot().HandledCount);
        Assert.Equal(Morning.AddHours(1), harness.Service.GetSnapshot().NextTriggerAt);

        harness.Service.CancelManual();
        harness.Service.Tick();

        var pending = Assert.Single(harness.Service.GetSnapshot().Pending);
        Assert.Equal(Morning.AddHours(2).AddSeconds(5), pending.TargetAt);
    }

    [Fact]
    public void IncreasingIgnoreHoursDropsPendingInsideWindow()
    {
        using var harness = new ServiceHarness(Morning);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        SetNotice(harness, window, Morning.AddHours(2));
        Assert.True(harness.Service.ScheduleManual(Morning.AddHours(1)));
        harness.Service.Tick();
        Assert.Single(harness.Service.GetSnapshot().Pending);

        harness.Settings.ManualIgnoreHours = 3;
        harness.Service.ApplySettingsChanged();

        Assert.Empty(harness.Service.GetSnapshot().Pending);
        Assert.Equal(Morning.AddHours(1), harness.Service.GetSnapshot().ManualTriggerAt);
        Assert.Equal(Morning.AddHours(1), harness.Wake.ArmedAt);
    }

    [Fact]
    public void ManualTriggerRejectsTimeInThePast()
    {
        using var harness = new ServiceHarness(Morning);
        AddWindow(harness, WorkBuddyEdition.China);

        Assert.False(harness.Service.ScheduleManual(Morning));
        Assert.False(harness.Service.ScheduleManual(Morning.AddSeconds(-1)));
        Assert.Null(harness.Service.GetSnapshot().ManualTriggerAt);
        Assert.Null(harness.Wake.ArmedAt);
    }

    [Fact]
    public void ManualTriggerSendsToEveryTargetWindowAndCountsOnce()
    {
        using var harness = new ServiceHarness(Morning);
        AddWindow(harness, WorkBuddyEdition.China, 1);
        AddWindow(harness, WorkBuddyEdition.International, 2);
        var manualAt = Morning.AddHours(1);
        Assert.True(harness.Service.ScheduleManual(manualAt));

        harness.Now = manualAt;
        harness.Service.Tick();

        Assert.Equal(2, harness.Ui.Sent.Count);
        Assert.All(harness.Ui.Sent, item => Assert.Equal("预设一", item.Text));
        Assert.Equal(1, harness.Service.GetSnapshot().ContinuationCount);
        var state = harness.StateStore.Load();
        Assert.Equal(2, state.LastSentAt.Count);
    }

    [Fact]
    public void ManualAndAutoDueTogetherSendOnce()
    {
        using var harness = new ServiceHarness(Morning);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var resetAt = Morning.AddHours(1);
        var targetAt = resetAt.AddSeconds(5);
        SetNotice(harness, window, resetAt);
        harness.Service.Tick();
        Assert.True(harness.Service.ScheduleManual(targetAt));

        harness.Now = targetAt;
        harness.Service.Tick();

        var sent = Assert.Single(harness.Ui.Sent);
        Assert.Equal("预设一", sent.Text);
        Assert.Equal(1, harness.Service.GetSnapshot().ContinuationCount);
        Assert.Empty(harness.Service.GetSnapshot().Pending);
        Assert.Null(harness.Service.GetSnapshot().ManualTriggerAt);
    }

    [Fact]
    public void ManualTriggerWithNoWindowIsSkippedAndCleared()
    {
        using var harness = new ServiceHarness(Morning);
        var manualAt = Morning.AddHours(1);
        Assert.True(harness.Service.ScheduleManual(manualAt));

        harness.Now = manualAt;
        harness.Service.Tick();

        Assert.Empty(harness.Ui.Sent);
        Assert.Null(harness.Service.GetSnapshot().ManualTriggerAt);
        Assert.Equal(0, harness.Service.GetSnapshot().ContinuationCount);
    }

    [Fact]
    public void FailedManualSendDoesNotAdvanceCounter()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Ui.OnSend = (_, _) => new SendOutcome(false, "blocked");
        AddWindow(harness, WorkBuddyEdition.China);
        var manualAt = Morning.AddHours(1);
        Assert.True(harness.Service.ScheduleManual(manualAt));

        harness.Now = manualAt;
        harness.Service.Tick();

        Assert.Single(harness.Ui.Sent);
        Assert.Equal(0, harness.Service.GetSnapshot().ContinuationCount);
        Assert.Null(harness.Service.GetSnapshot().ManualTriggerAt);
    }

    [Fact]
    public async Task ExpiredManualTriggerIsDroppedOnStartWithPrompt()
    {
        using var harness = new ServiceHarness(Morning.AddHours(2));
        AddWindow(harness, WorkBuddyEdition.China);
        harness.State.ManualTriggerAt = Morning.AddHours(1);
        var prompts = new List<PromptRequest>();
        harness.Service.PromptRequested += prompts.Add;

        harness.Service.Start();
        await harness.Service.StopAsync();

        Assert.Empty(harness.Ui.Sent);
        Assert.Null(harness.StateStore.Load().ManualTriggerAt);
        var prompt = Assert.Single(prompts);
        Assert.Equal("Prompt.ExpiredManual", prompt.MessageKey);
    }

    [Fact]
    public void PendingTriggerSurvivesRestartAndFiresOnTime()
    {
        using var harness = new ServiceHarness(Morning);
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var resetAt = Morning.AddHours(1.5);
        SetNotice(harness, window, resetAt);
        harness.Service.Tick();
        Assert.Single(harness.StateStore.Load().PendingTriggers);

        var reloaded = harness.StateStore.Load();
        using var restarted = new ServiceHarness(Morning.AddMinutes(10), reloaded, directory: harness.Directory);
        AddWindow(restarted, WorkBuddyEdition.China);

        restarted.Service.Tick();
        Assert.Single(restarted.Service.GetSnapshot().Pending);
        Assert.Empty(restarted.Ui.Sent);
        Assert.Equal(resetAt.AddSeconds(5), restarted.Wake.ArmedAt);

        restarted.Now = resetAt.AddSeconds(5);
        restarted.Service.Tick();

        var sent = Assert.Single(restarted.Ui.Sent);
        Assert.Equal("预设一", sent.Text);
        Assert.Empty(restarted.StateStore.Load().PendingTriggers);
    }

    [Fact]
    public async Task ExpiredPendingTriggerOnStartIsNotified()
    {
        var state = new AppState
        {
            PendingTriggers =
            [
                new SavedTrigger
                {
                    Key = "China:123",
                    Edition = WorkBuddyEdition.China,
                    WindowHandle = 1,
                    ProcessId = 1001,
                    ProcessName = "WorkBuddy-app",
                    Title = "WorkBuddy",
                    ResetAt = Morning.AddHours(1),
                    Message = "notice",
                    TargetAt = Morning.AddHours(1).AddSeconds(5),
                    DetectedAt = Morning,
                },
            ],
        };
        using var harness = new ServiceHarness(Morning.AddHours(2), state);
        AddWindow(harness, WorkBuddyEdition.China);
        var prompts = new List<PromptRequest>();
        harness.Service.PromptRequested += prompts.Add;

        harness.Service.Start();
        await harness.Service.StopAsync();

        Assert.Empty(harness.Ui.Sent);
        var prompt = Assert.Single(prompts);
        Assert.Equal("Prompt.ExpiredAuto", prompt.MessageKey);
        Assert.Equal(1, harness.Service.GetSnapshot().HandledCount);
        Assert.Empty(harness.StateStore.Load().PendingTriggers);
    }

    [Fact]
    public void EmptyPresetRaisesPromptForManualAndAuto()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Settings.Presets = ["", "备用"];
        var window = AddWindow(harness, WorkBuddyEdition.China);
        var prompts = new List<PromptRequest>();
        harness.Service.PromptRequested += prompts.Add;

        var manualAt = Morning.AddHours(1);
        Assert.True(harness.Service.ScheduleManual(manualAt));
        harness.Now = manualAt;
        harness.Service.Tick();

        Assert.Empty(harness.Ui.Sent);
        var manualPrompt = Assert.Single(prompts);
        Assert.Equal("Prompt.EmptyPreset", manualPrompt.MessageKey);
        Assert.Equal(1, Assert.Single(manualPrompt.Args));
        Assert.Equal(0, harness.Service.GetSnapshot().ContinuationCount);

        prompts.Clear();
        var resetAt = Morning.AddHours(2);
        SetNotice(harness, window, resetAt);
        harness.Now = manualAt.AddMinutes(1);
        harness.Service.Tick();
        harness.Now = resetAt.AddSeconds(5);
        harness.Service.Tick();

        Assert.Empty(harness.Ui.Sent);
        var autoPrompt = Assert.Single(prompts);
        Assert.Equal("Prompt.EmptyPreset", autoPrompt.MessageKey);
        Assert.Equal(1, Assert.Single(autoPrompt.Args));
    }

    [Fact]
    public void NoPresetsAtAllRaisesEmptyPresetsPrompt()
    {
        using var harness = new ServiceHarness(Morning);
        harness.Settings.Presets = [];
        AddWindow(harness, WorkBuddyEdition.China);
        var prompts = new List<PromptRequest>();
        harness.Service.PromptRequested += prompts.Add;

        var manualAt = Morning.AddHours(1);
        Assert.True(harness.Service.ScheduleManual(manualAt));
        harness.Now = manualAt;
        harness.Service.Tick();

        Assert.Empty(harness.Ui.Sent);
        var prompt = Assert.Single(prompts);
        Assert.Equal("Prompt.EmptyPresets", prompt.MessageKey);
    }

    private static WorkBuddyWindow AddWindow(ServiceHarness harness, WorkBuddyEdition edition, int handle = 1)
    {
        var window = new WorkBuddyWindow(
            new IntPtr(handle),
            1000 + handle,
            edition == WorkBuddyEdition.China ? "WorkBuddy-app" : "WorkBuddyAI-app",
            edition,
            edition == WorkBuddyEdition.China ? "WorkBuddy" : "WorkBuddy AI",
            false);
        harness.Ui.Windows.Add(window);
        return window;
    }

    private static void SetNotice(ServiceHarness harness, WorkBuddyWindow window, DateTimeOffset resetAt)
    {
        var text = $"您使用 DeepSeek 模型的免费额度已超出频率限制，可在 {resetAt:yyyy-MM-dd HH:mm:ss} 重置后继续使用。";
        harness.Ui.Texts[window.Handle] = [text];
    }
}
