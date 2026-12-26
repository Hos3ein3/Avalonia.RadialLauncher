using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class ThemeMediaTests
{
    private static readonly Func<string, bool> Exists = _ => true;

    [Fact]
    public void WithNothingChosenTheGeneralSettingsApply()
    {
        var s = new AppSettings { EnableSplashAnimation = true, SplashAnimationId = "app", EnableSplashSound = true, ShowLoadingScreen = true, LoadingScreenSeconds = 20, EnableMenuBackgroundSound = true, MenuBackgroundSoundPath = "bg.mp3" };
        var fx = ThemeMediaResolver.Resolve(s, MenuStyleMode.PlayStation5, Exists);
        Assert.Equal(EffectiveStartupKind.Animation, fx.Startup);
        Assert.Equal("app", fx.AnimationId);
        Assert.Equal(EffectiveSoundKind.Random, fx.StartupSound);
        Assert.True(fx.LoadingEnabled);
        Assert.Equal(20, fx.LoadingSeconds);
        Assert.Equal("bg.mp3", fx.BackgroundSoundPath);
    }

    [Fact]
    public void AThemesOwnChoicesWinAndOtherThemesAreUntouched()
    {
        var s = new AppSettings { EnableSplashAnimation = true, EnableSplashSound = true, ShowLoadingScreen = true, EnableMenuBackgroundSound = true, MenuBackgroundSoundPath = "bg.mp3" };
        s.ThemeMedia["PlayStation5"] = new ThemeMediaSettings
        {
            Startup = ThemeStartupKind.Video, StartupVideoPath = "intro.mp4",
            StartupSound = ThemeSoundKind.File, StartupSoundPath = "boot.wav",
            Loading = ThemeToggle.Off,
            BackgroundSound = ThemeSoundKind.File, BackgroundSoundPath = "ps5.mp3"
        };
        var ps5 = ThemeMediaResolver.Resolve(s, MenuStyleMode.PlayStation5, Exists);
        Assert.Equal(EffectiveStartupKind.Video, ps5.Startup);
        Assert.Equal("intro.mp4", ps5.VideoPath);
        Assert.Equal(EffectiveSoundKind.File, ps5.StartupSound);
        Assert.False(ps5.LoadingEnabled);
        Assert.Equal("ps5.mp3", ps5.BackgroundSoundPath);

        var xbox = ThemeMediaResolver.Resolve(s, MenuStyleMode.XboxOne, Exists);
        Assert.Equal(EffectiveStartupKind.Animation, xbox.Startup);
        Assert.True(xbox.LoadingEnabled);
        Assert.Equal("bg.mp3", xbox.BackgroundSoundPath);
    }

    [Fact]
    public void ThemesCanTurnThingsOffAndAnAnimationDefaultsToTheThemesOwn()
    {
        var s = new AppSettings { EnableSplashVideo = true, SplashVideoPath = "general.mp4", EnableSplashSound = true, EnableMenuBackgroundSound = true, MenuBackgroundSoundPath = "bg.mp3" };
        s.ThemeMedia["Radial"] = new ThemeMediaSettings { Startup = ThemeStartupKind.None, StartupSound = ThemeSoundKind.None, BackgroundSound = ThemeSoundKind.None };
        var none = ThemeMediaResolver.Resolve(s, MenuStyleMode.Radial, Exists);
        Assert.Equal(EffectiveStartupKind.None, none.Startup);
        Assert.Equal(EffectiveSoundKind.None, none.StartupSound);
        Assert.Equal(string.Empty, none.BackgroundSoundPath);

        s.ThemeMedia["Radial"] = new ThemeMediaSettings { Startup = ThemeStartupKind.Animation };
        Assert.Equal(SplashAnimations.ThemeId, ThemeMediaResolver.Resolve(s, MenuStyleMode.Radial, Exists).AnimationId);
    }

    [Fact]
    public void AMissingFileFallsBackToTheGeneralChoiceAndOldConsoleSettingsStillWork()
    {
        var s = new AppSettings { EnableSplashVideo = true };
        var old = s.ConsoleStyleFor(MenuStyleMode.PlayStation4);
        old.StartupVideoPath = "old-ps4.mp4";
        old.BackgroundSoundPath = "old-ps4.mp3";
        s.ConsoleStyles[ConsoleStyles.Key(MenuStyleMode.PlayStation4)] = old;
        var fx = ThemeMediaResolver.Resolve(s, MenuStyleMode.PlayStation4, Exists);
        Assert.Equal("old-ps4.mp4", fx.VideoPath);
        Assert.Equal("old-ps4.mp3", fx.BackgroundSoundPath);

        s.ThemeMedia["PlayStation4"] = new ThemeMediaSettings { Startup = ThemeStartupKind.Video, StartupVideoPath = "gone.mp4" };
        var missing = ThemeMediaResolver.Resolve(s, MenuStyleMode.PlayStation4, f => f != "gone.mp4");
        Assert.Equal("old-ps4.mp4", missing.VideoPath);
    }

    [Fact]
    public void OnlyThemesWithChangesAreSavedAndTheyClone()
    {
        var s = new AppSettings();
        s.ThemeMedia["Radial"] = new ThemeMediaSettings { Loading = ThemeToggle.On, LoadingSeconds = 500 };
        var copy = s.Clone();
        copy.Normalize();
        Assert.NotSame(s.ThemeMedia["Radial"], copy.ThemeMedia["Radial"]);
        Assert.Equal(120, copy.ThemeMedia["Radial"].LoadingSeconds);
        Assert.True(new ThemeMediaSettings().IsDefault);
    }

    [AvaloniaFact]
    public void ThePanelEditsOneThemeWithTheController()
    {
        var store = new Dictionary<string, ThemeMediaSettings>();
        var panel = new ThemeMediaPanel();
        var changed = 0;
        panel.Changed += () => changed++;
        panel.Load(store, null, () => new AppSettings(), MenuStyleMode.PlayStation5);
        var win = new Window { Width = 900, Height = 1000, Content = panel };
        DialogOverlay.Register(win, always: true);
        win.Show();
        for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }

        panel.LoadingBox.SelectedIndex = 1;                 // "No loading screen" for this theme
        panel.StartupBox.SelectedIndex = 4;                 // built-in animation
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeToggle.Off, store["PlayStation5"].Loading);
        Assert.Equal(ThemeStartupKind.Animation, store["PlayStation5"].Startup);
        Assert.True(changed >= 2);
        Assert.False(store.ContainsKey("XboxOne"));         // other themes untouched

        panel.ResetButton.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");           // A resets this theme to "use general"
        Assert.False(store.ContainsKey("PlayStation5"));
        win.Close();
    }
}
