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

public class StartupAnimationQuickSettingTests
{
    [Fact]
    public void ScreenAndVideoOffersAStartupAnimationChoiceKeepsTheSoundAndNoLongerOffersTheImageOrVideo()
    {
        var s = new AppSettings { EnableSplashImage = true, EnableSplashVideo = true, EnableSplashAnimation = false, EnableSplashSound = true };
        var model = new RadialLauncher.App.Views.QuickSettingsModel(s, new RadialLauncher.App.Views.PS5.Ps5SettingsHost());
        var cats0 = model.BuildCategories();
        var rows = cats0.First(c => c.Name == "Theme").Rows;            // the startup animation lives under Theme
        Assert.DoesNotContain(rows, r => r.Label.Contains("splash image", StringComparison.OrdinalIgnoreCase) || r.Label.Contains("video", StringComparison.OrdinalIgnoreCase) && r.Label.Contains("Play a video", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(rows, r => r.Label == "Play music on startup");        // the startup sound stays, now in the Sound page
        var choice = Assert.IsType<RadialLauncher.App.Views.QuickSettingsModel.Choice>(Assert.Single(rows, r => r.Label == "Startup animation"));
        Assert.Equal("Off", choice.Options[0]);
        Assert.Contains(choice.Options, o => o == "Nintendo Switch") ;
        Assert.Equal(0, choice.Get());

        var switchIndex = choice.Options.ToList().IndexOf("Nintendo Switch 2");
        choice.Set(switchIndex);
        Assert.True(s.EnableSplashAnimation);
        Assert.Equal("switch2", s.SplashAnimationId);
        Assert.False(s.EnableSplashImage);                       // the animation is what plays
        Assert.False(s.EnableSplashVideo);
        Assert.True(s.EnableSplashSound);
        Assert.Equal(switchIndex, choice.Get());

        choice.Set(1);                                           // "Theme"
        Assert.Equal(SplashAnimations.ThemeId, s.SplashAnimationId);
        choice.Set(0);
        Assert.False(s.EnableSplashAnimation);
    }
}

public class RandomAnimationAndSoundTests
{
    [Fact]
    public void RandomIsAChoiceForTheStartupAnimationTheLoadingAnimationAndTheMusic()
    {
        Assert.Contains(SplashAnimations.LoadingChoices, c => c.Id == SplashAnimations.RandomId);
        // the animation: "random" turns into one of the real animations each time
        var seen = Enumerable.Range(0, 80).Select(_ => ThemeMediaResolver.ConcreteAnimation(SplashAnimations.RandomId, MenuStyleMode.PlayStation5)).ToHashSet();
        Assert.True(seen.Count > 1);
        Assert.All(seen, id => Assert.Contains(SplashAnimations.All, a => a.Id == id));
        var s = new AppSettings { EnableSplashAnimation = true, SplashAnimationId = SplashAnimations.RandomId };
        Assert.Equal(EffectiveStartupKind.Animation, ThemeMediaResolver.Resolve(s, MenuStyleMode.NintendoSwitch).Startup);
        // the sound: a random sound for the startup, a random file for the menu music
        s.ThemeMedia["NintendoSwitch"] = new ThemeMediaSettings { StartupSound = ThemeSoundKind.Random, BackgroundSound = ThemeSoundKind.Random };
        var fx = ThemeMediaResolver.Resolve(s, MenuStyleMode.NintendoSwitch, _ => true);
        Assert.Equal(EffectiveSoundKind.Random, fx.StartupSound);
        Assert.True(fx.BackgroundRandom);
        Assert.Equal(string.Empty, fx.BackgroundSoundPath);
    }

    [Fact]
    public void TheQuickSettingsOfferRandomAndEditTheThemesMedia()
    {
        var s = new AppSettings();
        var model = new RadialLauncher.App.Views.QuickSettingsModel(s, new RadialLauncher.App.Views.PS5.Ps5SettingsHost());
        var cats = model.BuildCategories();
        var sound = cats.First(c => c.Name == "Theme").Rows.OfType<RadialLauncher.App.Views.QuickSettingsModel.Choice>().ToList();
        var bg = sound.First(r => r.Label == "Background music while the menu is open");
        var startup = sound.First(r => r.Label == "Play music on startup");
        Assert.Equal(new[] { "Off", "System general", "Theme related", "Random" }, bg.Options);
        Assert.Equal(new[] { "Off", "System general", "Theme related", "Random" }, startup.Options);
        bg.Set(3); startup.Set(3);
        // (the theme in use is a static shared by parallel tests, so look at the entries, not at one key)
        Assert.Contains(s.ThemeMedia.Values, m => m.BackgroundSound == ThemeSoundKind.Random);
        Assert.Contains(s.ThemeMedia.Values, m => m.StartupSound == ThemeSoundKind.Random);

        var screen = cats.First(c => c.Name == "Theme").Rows;
        Assert.DoesNotContain(cats.First(c => c.Name == "Screen and Video").Rows, r => r.Label.Contains("loading screen", StringComparison.OrdinalIgnoreCase));        // one choice now: Loading animation (Off first)
        var loading = screen.OfType<RadialLauncher.App.Views.QuickSettingsModel.Choice>().First(r => r.Label == "Loading animation");
        Assert.Equal("Off", loading.Options[0]);
        Assert.Contains(loading.Options, o => o.StartsWith("Random"));
        loading.Set(loading.Options.ToList().FindIndex(o => o.StartsWith("Random")));
        Assert.Contains(s.ThemeMedia.Values, m => m.LoadingAnimationId == SplashAnimations.RandomId && m.Loading == ThemeToggle.On);
        loading.Set(0);
        Assert.Contains(s.ThemeMedia.Values, m => m.Loading == ThemeToggle.Off);
        var startupAnim = screen.OfType<RadialLauncher.App.Views.QuickSettingsModel.Choice>().First(r => r.Label == "Startup animation");
        Assert.Contains(startupAnim.Options, o => o.StartsWith("Random"));
    }
}

public class NintendoSplashTests
{
    /// <summary>The Switch and Switch 2 animations: frames through the whole animation in the dark and in the light theme (shots for the eyes, plus the brand name and a lit frame).</summary>
    [AvaloniaTheory]
    [InlineData("switch", ThemePreference.Dark)]
    [InlineData("switch", ThemePreference.Light)]
    [InlineData("switch2", ThemePreference.Dark)]
    [InlineData("switch2", ThemePreference.Light)]
    public void TheNintendoAnimationsPlayThroughInBothThemes(string id, ThemePreference pref)
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        var settings = new AppSettings { Theme = pref };
        var info = SplashAnimations.Find(id);
        Assert.Equal(id == "switch" ? MenuStyleMode.NintendoSwitch : MenuStyleMode.NintendoSwitch2, info.Style);       // attached to its theme
        foreach (var p in new[] { 0.12, 0.3, 0.45, 0.58, 0.7, 0.85, 1.0 })
        {
            var control = new SplashAnimationControl(id, settings) { AutoPlay = false, Progress = p };
            var window = new Avalonia.Controls.Window { Width = 1280, Height = 720, Content = control };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            if (!string.IsNullOrEmpty(dir))
                frame!.Save(Path.Combine(dir, $"splash-{id}-{pref}-{(int)(p * 100):D3}.png"));
            window.Close();
        }
    }
}

public class LoadingChoiceTests
{
    [Fact]
    public void LoadingChoicesStartWithThemeAndFallBackToIt()
    {
        Assert.Equal(SplashAnimations.ThemeId, SplashAnimations.LoadingChoices[0].Id);
        Assert.Equal(2 + SplashAnimations.All.Count, SplashAnimations.LoadingChoices.Count);            // Theme, Random, then every animation
        Assert.Equal("steam", SplashAnimations.FindLoading("steam").Id);
        Assert.Equal(SplashAnimations.ThemeId, SplashAnimations.FindLoading("nope").Id);
        Assert.Equal(SplashAnimations.ThemeId, new AppSettings().LoadingScreenAnimationId);
        Assert.Equal("ps3", new AppSettings { LoadingScreenAnimationId = "ps3" }.Clone().LoadingScreenAnimationId);
    }
}
