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
        Assert.Equal(SplashAnimations.AppId, ThemeMediaResolver.Resolve(s, MenuStyleMode.Radial, Exists).AnimationId);     // the theme's own = the unique one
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

    [Fact]
    public void TheDefaultAnimationIsTheConsolesOwnAndTheUniqueOneForEveryOtherTheme()
    {
        var s = new AppSettings { EnableSplashAnimation = true, ShowLoadingScreen = true };
        Assert.Equal(SplashAnimations.ThemeId, s.SplashAnimationId);          // default
        Assert.Equal("ps5", ThemeMediaResolver.Resolve(s, MenuStyleMode.PlayStation5, Exists).AnimationId);
        Assert.Equal("xbox360", ThemeMediaResolver.Resolve(s, MenuStyleMode.Xbox360, Exists).AnimationId);
        Assert.Equal("steam", ThemeMediaResolver.Resolve(s, MenuStyleMode.SteamBigPicture, Exists).AnimationId);
        Assert.Equal(SplashAnimations.AppId, ThemeMediaResolver.Resolve(s, MenuStyleMode.Radial, Exists).AnimationId);
        Assert.Equal(SplashAnimations.AppId, ThemeMediaResolver.Resolve(s, MenuStyleMode.Classic, Exists).AnimationId);

        s.SplashAnimationId = "ps3";                                          // an explicit general choice still applies to every theme
        Assert.Equal("ps3", ThemeMediaResolver.Resolve(s, MenuStyleMode.Radial, Exists).AnimationId);
    }

    [AvaloniaFact]
    public void EachThemeSectionIsFixedToItsThemeAndExplainsWhatItDoesNow()
    {
        var store = new Dictionary<string, ThemeMediaSettings>();
        var panel = new ThemeMediaPanel { StyleKeys = "Radial" };
        panel.Load(store, null, () => new AppSettings { EnableSplashAnimation = true }, MenuStyleMode.PlayStation5);
        var win = new Window { Width = 900, Height = 1000, Content = panel };
        win.Show();
        Dispatcher.UIThread.RunJobs();
        var texts = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
        Assert.Contains(texts, t => t.Contains("Startup, loading & sounds for Radial"));
        Assert.Contains(texts, t => t.Contains("RadialLauncher (unique)"));         // the default for a non-console theme
        Assert.False(((Control)panel.ThemeBox.Parent!).IsVisible);                    // one fixed theme: no theme picker

        panel.StartupBox.SelectedIndex = 1;                                           // this theme: nothing at startup
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ThemeStartupKind.None, store["Radial"].Startup);
        Assert.False(store.ContainsKey("PlayStation5"));
        win.Close();
    }

    [Fact]
    public void TheMusicChoicesOfTheQuickSettingsAreTheThemeMediaOfTheMainSettings()
    {
        var general = "general-bg.mp3";
        var s = new AppSettings { EnableMenuBackgroundSound = false, MenuBackgroundSoundPath = general, EnableSplashSound = false };
        bool Exists(string p) => true;
        // Off: nothing plays
        s.ThemeMedia["NintendoSwitch"] = new ThemeMediaSettings { BackgroundSound = ThemeSoundKind.None, StartupSound = ThemeSoundKind.None };
        var off = ThemeMediaResolver.Resolve(s, MenuStyleMode.NintendoSwitch, Exists);
        Assert.Equal(string.Empty, off.BackgroundSoundPath);
        Assert.Equal(EffectiveSoundKind.None, off.StartupSound);
        // System general: the general music and sound play although their switches are off
        s.ThemeMedia["NintendoSwitch"] = new ThemeMediaSettings { BackgroundSound = ThemeSoundKind.General, StartupSound = ThemeSoundKind.General };
        var gen = ThemeMediaResolver.Resolve(s, MenuStyleMode.NintendoSwitch, Exists);
        Assert.Equal(general, gen.BackgroundSoundPath);
        Assert.Equal(EffectiveSoundKind.Random, gen.StartupSound);
        // Theme related: the theme's own file (uploaded in Settings → Themes); with no file of its own nothing plays - never the general one
        s.ThemeMedia["NintendoSwitch"] = new ThemeMediaSettings { BackgroundSound = ThemeSoundKind.File, BackgroundSoundPath = "switch.mp3", StartupSound = ThemeSoundKind.File, StartupSoundPath = "boot.mp3" };
        var own = ThemeMediaResolver.Resolve(s, MenuStyleMode.NintendoSwitch, Exists);
        Assert.Equal("switch.mp3", own.BackgroundSoundPath);
        Assert.Equal("boot.mp3", own.StartupSoundPath);
        s.ThemeMedia["NintendoSwitch"] = new ThemeMediaSettings { BackgroundSound = ThemeSoundKind.File, StartupSound = ThemeSoundKind.File };
        var none = ThemeMediaResolver.Resolve(s, MenuStyleMode.NintendoSwitch, p => false);
        Assert.Equal(string.Empty, none.BackgroundSoundPath);
        Assert.Equal(EffectiveSoundKind.None, none.StartupSound);
    }

    [Fact]
    public void TheLoadingScreenSwitchOfTheQuickSettingsIsTheThemesLoadingChoice()
    {
        var s = new AppSettings { ShowLoadingScreen = false };
        Assert.False(ThemeMediaResolver.Resolve(s, MenuStyleMode.NintendoSwitch2).LoadingEnabled);
        s.ThemeMedia["NintendoSwitch2"] = new ThemeMediaSettings { Loading = ThemeToggle.On };
        Assert.True(ThemeMediaResolver.Resolve(s, MenuStyleMode.NintendoSwitch2).LoadingEnabled);       // on for this theme whatever the general switch says
        Assert.False(ThemeMediaResolver.Resolve(s, MenuStyleMode.NintendoSwitch).LoadingEnabled);       // the other themes keep the general setting
    }
}
