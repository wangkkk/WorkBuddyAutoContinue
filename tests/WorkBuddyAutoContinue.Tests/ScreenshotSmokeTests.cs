using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using WorkBuddyAutoContinue.Models;
using WorkBuddyAutoContinue.Services;
using WorkBuddyAutoContinue.ViewModels;
using WorkBuddyAutoContinue.Views;
using Xunit;

namespace WorkBuddyAutoContinue.Tests;

public sealed class ScreenshotSmokeTests
{
    [AvaloniaFact]
    public async Task CapturesEveryPageInBothLanguages()
    {
        var outputDirectory = Path.Combine(Path.GetTempPath(), "wbac-shots");
        Directory.CreateDirectory(outputDirectory);
        var dataDirectory = Path.Combine(outputDirectory, "data-" + Guid.NewGuid().ToString("N"));

        var localization = new LocalizationService();
        var settingsStore = new SettingsStore(dataDirectory);
        var settings = settingsStore.Load();
        settings.StartMonitoringOnLaunch = true;
        settings.Language = "zh-CN";
        localization.SetLanguage(settings.Language, raiseEvents: false);

        var stateStore = new StateStore(dataDirectory);
        var state = stateStore.Load();
        var log = new AppLog(localization, Path.Combine(dataDirectory, "logs"));
        var wakePolicy = new WakeTimerPolicy();
        var ui = new FakeWorkBuddyUi();
        var window = new WorkBuddyWindow(new IntPtr(1), 1234, "WorkBuddy-app", WorkBuddyEdition.China, "WorkBuddy", false);
        ui.Windows.Add(window);
        var resetAt = DateTimeOffset.UtcNow.AddHours(2).ToOffset(TimeSpan.FromHours(8));
        ui.Texts[window.Handle] =
        [
            $"您使用 DeepSeek-V4 模型的免费额度已超出频率限制，可在 {resetAt:yyyy-MM-dd HH:mm:ss} 重置后继续使用。您可以消耗积分继续使用该模型，或切换至其他模型。",
        ];

        var service = new AutoContinueService(ui, new FakeWakeScheduler(), settings, state, stateStore, log, localization);
        service.ScheduleManual(DateTimeOffset.Now.AddMinutes(35));
        var viewModel = new MainViewModel(service, settings, settingsStore, log, localization, wakePolicy);
        var mainWindow = new MainWindow { DataContext = viewModel };
        mainWindow.Show();
        Pump(2600);

        Capture(mainWindow, outputDirectory, "monitor-zh.png");

        viewModel.SetLanguageCommand.Execute("en-US");
        Pump(500);
        Capture(mainWindow, outputDirectory, "monitor-en-inplace.png");
        viewModel.SetLanguageCommand.Execute("zh-CN");
        Pump(500);

        viewModel.NavigateCommand.Execute("Presets");
        Pump(300);
        Capture(mainWindow, outputDirectory, "presets-zh.png");

        viewModel.NavigateCommand.Execute("Settings");
        Pump(300);
        Capture(mainWindow, outputDirectory, "settings-zh.png");

        viewModel.NavigateCommand.Execute("Logs");
        Pump(300);
        Capture(mainWindow, outputDirectory, "logs-zh.png");

        viewModel.SetLanguageCommand.Execute("en-US");
        Pump(400);
        viewModel.NavigateCommand.Execute("Monitor");
        Pump(700);
        Capture(mainWindow, outputDirectory, "monitor-en.png");

        viewModel.NavigateCommand.Execute("Presets");
        Pump(300);
        Capture(mainWindow, outputDirectory, "presets-en.png");

        viewModel.NavigateCommand.Execute("Settings");
        Pump(300);
        Capture(mainWindow, outputDirectory, "settings-en.png");

        settings.SetPresets([""]);
        service.ScheduleManual(DateTimeOffset.Now.AddSeconds(1));
        Pump(2300);
        Capture(mainWindow, outputDirectory, "dialog-en.png");
        Assert.True(viewModel.IsDialogOpen);
        viewModel.DismissDialogCommand.Execute(null);
        Assert.False(viewModel.IsDialogOpen);

        mainWindow.Close();
        await viewModel.ShutdownAsync();
        service.Dispose();
    }

    private static void Capture(MainWindow window, string directory, string fileName)
    {
        Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame.Save(Path.Combine(directory, fileName));
    }

    private static void Pump(int milliseconds)
    {
        var deadline = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(25);
        }

        Dispatcher.UIThread.RunJobs();
    }
}
