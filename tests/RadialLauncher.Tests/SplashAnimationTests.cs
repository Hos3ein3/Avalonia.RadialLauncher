using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class SplashAnimationTests
{
    [Fact]
    public void CatalogHasAppAnimationAndOnePerStyle()
    {
        Assert.Equal(SplashAnimations.AppId, SplashAnimations.All[0].Id);
        Assert.Equal(1 + ConsoleStyles.All.Count, SplashAnimations.All.Count);
        foreach (var style in ConsoleStyles.All)
            Assert.Contains(SplashAnimations.All, a => a.Style == style);
        Assert.Equal(SplashAnimations.All.Count, SplashAnimations.All.Select(a => a.Id).Distinct().Count());
        Assert.Equal(SplashAnimations.AppId, SplashAnimations.Find("nope").Id);
    }

    [Fact]
    public void SettingsKeepSplashAnimationChoice()
    {
        var s = new AppSettings { EnableSplashAnimation = true, SplashAnimationId = "steam" };
        var c = s.Clone();
        Assert.True(c.EnableSplashAnimation);
        Assert.Equal("steam", c.SplashAnimationId);
    }

    [AvaloniaFact]
    public void EveryAnimationRendersAtSeveralMoments()
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        foreach (var info in SplashAnimations.All)
        {
            foreach (var p in new[] { 0.0, 0.3, 0.6, 0.95, 1.0 })
            {
                var control = new SplashAnimationControl(info.Id) { AutoPlay = false, Progress = p };
                var window = new Avalonia.Controls.Window { Width = 640, Height = 360, Content = control };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                if (!string.IsNullOrEmpty(dir) && Math.Abs(p - 0.6) < 0.01)
                    frame!.Save(Path.Combine(dir, $"splash-{info.Id}.png"));
                window.Close();
            }
        }
    }
}

public class LoadingChoiceTests
{
    [Fact]
    public void LoadingChoicesStartWithThemeAndFallBackToIt()
    {
        Assert.Equal(SplashAnimations.ThemeId, SplashAnimations.LoadingChoices[0].Id);
        Assert.Equal(1 + SplashAnimations.All.Count, SplashAnimations.LoadingChoices.Count);
        Assert.Equal("steam", SplashAnimations.FindLoading("steam").Id);
        Assert.Equal(SplashAnimations.ThemeId, SplashAnimations.FindLoading("nope").Id);
        Assert.Equal(SplashAnimations.ThemeId, new AppSettings().LoadingScreenAnimationId);
        Assert.Equal("ps3", new AppSettings { LoadingScreenAnimationId = "ps3" }.Clone().LoadingScreenAnimationId);
    }
}
