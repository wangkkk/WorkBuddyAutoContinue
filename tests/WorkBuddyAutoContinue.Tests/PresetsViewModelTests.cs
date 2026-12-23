using WorkBuddyAutoContinue.ViewModels;
using Xunit;

namespace WorkBuddyAutoContinue.Tests;

public sealed class PresetsViewModelTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 8, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void NextPresetTextUpdatesWhenPresetIsRemoved()
    {
        using var harness = new ServiceHarness(Start);
        harness.Settings.SetPresets(["预设一", "预设二"]);
        var viewModel = new PresetsViewModel(harness.Settings, harness.Loc, harness.Service, () => { });
        viewModel.ApplySnapshot(2);
        Assert.Equal("下一条沿用预设 #2（最后一条）", viewModel.NextPresetText);

        viewModel.Remove(viewModel.Presets[1]);

        Assert.Equal("下一条沿用预设 #1（最后一条）", viewModel.NextPresetText);
    }

    [Fact]
    public void NextPresetTextUpdatesWhenPresetsAreReorderedOrAdded()
    {
        using var harness = new ServiceHarness(Start);
        var viewModel = new PresetsViewModel(harness.Settings, harness.Loc, harness.Service, () => { });
        viewModel.ApplySnapshot(3);
        Assert.Equal("下一条沿用预设 #3（最后一条）", viewModel.NextPresetText);

        viewModel.AddCommand.Execute(null);

        Assert.Equal("下一条使用预设 #4", viewModel.NextPresetText);

        viewModel.MoveUp(viewModel.Presets[3]);

        Assert.Equal("下一条使用预设 #4", viewModel.NextPresetText);
    }

    [Fact]
    public void AlwaysUseFirstPresetChangesNextPresetTextAndSaves()
    {
        using var harness = new ServiceHarness(Start);
        var saved = 0;
        var viewModel = new PresetsViewModel(harness.Settings, harness.Loc, harness.Service, () => saved++);
        viewModel.ApplySnapshot(1);
        Assert.True(viewModel.ShowClampHint);

        viewModel.AlwaysUseFirstPreset = true;

        Assert.True(harness.Settings.AlwaysUseFirstPreset);
        Assert.False(viewModel.ShowClampHint);
        Assert.Equal("下一条使用预设 #1（始终使用第一条）", viewModel.NextPresetText);
        Assert.Equal(1, saved);

        harness.Loc.SetLanguage("en-US");
        Assert.Equal("Next uses preset #1 (always first)", viewModel.NextPresetText);
    }
}
