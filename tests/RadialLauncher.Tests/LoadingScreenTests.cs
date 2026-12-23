using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class LoadingScreenTests
{
    [Theory]
    [InlineData("C:\\Games\\Foo\\foo.exe", "foo")]
    [InlineData("\"C:\\Program Files\\Bar App\\bar.exe\" --x", "bar")]
    [InlineData("/usr/bin/firefox", "firefox")]
    [InlineData("steam://rungameid/10", null)]
    public void FindsTheExeNameToWatchFor(string command, string? expected) =>
        Assert.Equal(expected, AppAppearanceWatcher.ExeNameFrom(command));

    [AvaloniaFact]
    public void BackspaceDismissesTheLoadingScreen()
    {
        var settings = new AppSettings { MenuStyle = MenuStyleMode.PlayStation5 };
        var window = new LoadingScreenWindow(settings, "Test app");
        var dismissed = false;
        window.Dismissed += () => dismissed = true;
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
        {
            System.Threading.Thread.Sleep(900);
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir, "loading-ps5.png"));
        }

        window.KeyPress(Key.Back, RawInputModifiers.None, PhysicalKey.Backspace, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(dismissed);
        Assert.False(window.IsVisible);
    }

    [Fact]
    public async Task WatcherGivesUpAfterTheTimeout()
    {
        var found = await AppAppearanceWatcher.WaitAsync(AppAppearanceWatcher.Baseline(), "definitely-not-running-xyz", TimeSpan.FromSeconds(1.2), CancellationToken.None);
        Assert.False(found);
    }

    [Fact]
    public async Task WatcherStopsWhenCancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(300);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await AppAppearanceWatcher.WaitAsync(AppAppearanceWatcher.Baseline(), "zzz", TimeSpan.FromSeconds(30), cts.Token);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));
    }
}
