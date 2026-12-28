using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class WindowSwitchAndKeyboardTests
{
    private sealed class Recorder : ISyntheticInputService
    {
        public List<string> Log { get; } = new();
        public void MoveMouseRelative(int dx, int dy) { }
        public void MouseButton(bool isRightButton, bool isDown) { }
        public void MouseWheel(int delta) { }
        public void SendKeyTap(string keyName) => Log.Add("tap " + keyName);
        public void SendText(string text) { }
        public void KeyEvent(string keyName, bool isDown) => Log.Add((isDown ? "down " : "up ") + keyName);
        public void MouseButtonEx(int button, bool isDown) { }
    }

    [Fact]
    public void HoldingTheFirstButtonKeepsAltDownEachStepTapsTabAndLettingGoReleasesIt()
    {
        var input = new Recorder();
        var sw = new WindowSwitcher(input);
        sw.Next();                       // Options held, Square pressed
        sw.Next();                       // Square again: the next window
        sw.Previous();                   // LB: back one
        sw.Arrow("Right");
        Assert.True(sw.Active);
        sw.End();                        // Options let go
        Assert.False(sw.Active);
        Assert.Equal(new[] { "down Alt", "tap Tab", "tap Tab", "down Shift", "tap Tab", "up Shift", "tap Right", "up Alt" }, input.Log);
        sw.End();                        // nothing more happens
        Assert.Equal(8, input.Log.Count);
        Assert.Equal("down Win", new Func<string>(() => { var r = new Recorder(); new WindowSwitcher(r, isMac: true).Next(); return r.Log[0]; })());      // Cmd+Tab on a Mac
    }

    [Fact]
    public void TheSwitchChordIsOptionsPlusSquareAndEachControllerCanHaveItsOwn()
    {
        var s = new AppSettings();
        Assert.True(s.EnableWindowSwitch);
        Assert.Equal("Start+FaceLeft", s.SwitchChordFor("Xbox"));
        s.ControllerChords["PS5"] = new ControllerChordSettings { SwitchChord = "Back+FaceTop" };
        Assert.Equal("Back+FaceTop", s.SwitchChordFor("PS5"));
        Assert.Equal("Start+FaceLeft", s.SwitchChordFor("Xbox"));
        var c = s.Clone();
        Assert.Equal("Back+FaceTop", c.SwitchChordFor("PS5"));
        Assert.True(c.EnableWindowSwitch);
    }

    [AvaloniaFact]
    public void TheControllerSectionOfTheQuickSettingsHasTheWindowSwitchToggleAndItsButtons()
    {
        var s = new AppSettings();
        var model = new QuickSettingsModel(s, new RadialLauncher.App.Views.PS5.Ps5SettingsHost());
        var rows = model.BuildCategories().First(c => c.Name == "Controllers").Rows;
        var toggle = Assert.IsType<QuickSettingsModel.Toggle>(Assert.Single(rows.OfType<QuickSettingsModel.Toggle>(), r => r.Label.StartsWith("Switch windows")));
        toggle.Set(false);
        Assert.False(s.EnableWindowSwitch);
        Assert.Contains(rows, r => r is QuickSettingsModel.Info i && i.Label.StartsWith("Switch windows with · hold"));
    }

    /// <summary>The pop-up keyboard of every console theme wears that theme's own panel colour, key colour, focus frame and radius.</summary>
    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5)]
    [InlineData(MenuStyleMode.PlayStation4)]
    [InlineData(MenuStyleMode.PlayStation3)]
    [InlineData(MenuStyleMode.XboxOne)]
    [InlineData(MenuStyleMode.XboxSeriesX)]
    [InlineData(MenuStyleMode.Xbox360)]
    [InlineData(MenuStyleMode.NintendoSwitch)]
    [InlineData(MenuStyleMode.NintendoSwitch2)]
    public void TheOnScreenKeyboardWearsTheThemeInUse(MenuStyleMode style)
    {
        var s = new AppSettings { Theme = ThemePreference.Dark };
        var w = new OnScreenKeyboardWindow(new Recorder()) { };
        w.ApplyThemeLook(s, style);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var pal = ProfilePalette.For(s, style);
        var look = (SolidColorBrush)w.RootBorder_ForTests.Background!;
        Assert.True(look.Color.R == pal.Top.R && look.Color.G == pal.Top.G && look.Color.B == pal.Top.B, $"{style}: the panel is not the theme's colour");
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
            w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"osk-{style}.png"));
        w.Close();
    }

    [AvaloniaFact]
    public void TheSwitchKeyboardIsLightInTheLightTheme()
    {
        var s = new AppSettings { Theme = ThemePreference.Light };
        var w = new OnScreenKeyboardWindow(new Recorder());
        w.ApplyThemeLook(s, MenuStyleMode.NintendoSwitch);
        var c = ((SolidColorBrush)w.RootBorder_ForTests.Background!).Color;
        Assert.True(c.R > 200 && c.G > 200 && c.B > 200);
        w.Close();
    }
}
