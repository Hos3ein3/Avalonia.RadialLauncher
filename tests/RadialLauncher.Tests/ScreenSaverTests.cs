using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class ScreenSaverTests
{
    [Fact]
    public void IdleNeedsBothTheLauncherAndTheOperatingSystemToBeIdle()
    {
        Assert.True(ScreenSaverService.IsIdleEnough(700, 700, 10));
        Assert.False(ScreenSaverService.IsIdleEnough(30, 700, 10));      // mouse moved recently
        Assert.False(ScreenSaverService.IsIdleEnough(700, 30, 10));      // controller used recently
        Assert.True(ScreenSaverService.IsIdleEnough(null, 700, 10));     // OS idle time unknown: controller / launcher only
    }

    [Fact]
    public void MacIdleTimeIsParsedFromIoreg()
    {
        Assert.Equal(12.5, ScreenSaverService.ParseMacIdle("    | \"HIDIdleTime\" = 12500000000\n"));
        Assert.Null(ScreenSaverService.ParseMacIdle("nothing here"));
    }

    [Fact]
    public void SettingsAreClampedAndCloned()
    {
        var s = new ScreenSaverSettings { IdleMinutes = 0, SlideSeconds = 1, DimPercent = 500, AnimationId = " " };
        s.Normalize();
        Assert.Equal(10, s.IdleMinutes);
        Assert.Equal(2, s.SlideSeconds);
        Assert.Equal(80, s.DimPercent);
        Assert.Equal("starfield", s.AnimationId);
        Assert.NotSame(s, s.Clone());
        Assert.Equal("starfield", ScreenSaverAnimations.Find("nope").Id);
    }

    [AvaloniaFact]
    public void ControllerButtonEndsTheScreenSaver()
    {
        var app = new AppSettings();
        app.ScreenSaver.Enabled = true;
        app.ScreenSaver.Mode = ScreenSaverMode.Animation;
        var w = ScreenSaverWindow.Start(app, null);
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
        Assert.True(w.IsVisible);
        SplashSkipHub.SkipAll();                    // what AppCoordinator does for any controller button
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void SettingsPanelIsOperableWithTheController()
    {
        var settings = new ScreenSaverSettings();
        var panel = new ScreenSaverPanel();
        var changed = 0;
        panel.Changed += () => changed++;
        panel.Load(settings, null);
        var win = new Window { Width = 800, Height = 900, Content = panel };
        DialogOverlay.Register(win, always: true);
        win.Show();
        for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }

        panel.EnabledBox.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");           // A toggles
        Assert.True(settings.Enabled);

        panel.Minutes.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("DpadRight");            // right raises the number
        Assert.Equal(11, settings.IdleMinutes);

        panel.Shuffle.Focus(Avalonia.Input.NavigationMethod.Directional);
        var before = settings.Shuffle;
        DialogOverlay.HandleButton("FaceBottom");
        Assert.NotEqual(before, settings.Shuffle);
        Assert.True(changed >= 3);
        win.Close();
    }
}

public class UploadedMediaPathTests
{
    [Fact]
    public void AMissingSavedPathIsFoundAgainByFileNameInTheUserFolder()
    {
        var dir = SplashAssetsService.GetUserAssetsDirectory(null);
        Directory.CreateDirectory(dir);
        var name = $"resolve-test-{Guid.NewGuid():N}.mp3";
        var real = Path.Combine(dir, name);
        File.WriteAllText(real, "x");
        try
        {
            Assert.Equal(real, SplashAssetsService.ResolveUserFile(Path.Combine("/gone/old/install/Assets/myMedia", name)));
            Assert.Equal(string.Empty, SplashAssetsService.ResolveUserFile(""));
        }
        finally { File.Delete(real); }
    }
}
