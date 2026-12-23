using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class ConsoleStylesTests
{
    [Fact]
    public void EveryConsoleStyleHasAValidDefaultPalette()
    {
        Assert.Equal(5, ConsoleStyles.Consoles.Count);
        Assert.Equal(13, ConsoleStyles.All.Count);
        foreach (var style in ConsoleStyles.All)
        {
            var p = ConsoleStyles.Default(style);
            foreach (var hex in new[] { p.BackgroundTop, p.BackgroundBottom, p.Accent, p.Card, p.Text })
                Assert.True(Avalonia.Media.Color.TryParse(hex, out _), $"{style}: '{hex}' is not a colour");
            Assert.InRange(p.TileSizePx, 72, 280);
            Assert.InRange(p.CornerRadiusPx, 0, 40);
        }
    }

    [Fact]
    public void SettingsUseTheConsoleDefaultUntilChanged()
    {
        var s = new AppSettings();
        Assert.True(s.ConsoleStyleFor(MenuStyleMode.Xbox360).SameAs(ConsoleStyles.Default(MenuStyleMode.Xbox360)));

        var custom = ConsoleStyles.Default(MenuStyleMode.Xbox360);
        custom.Accent = "#FF00FF";
        s.ConsoleStyles[ConsoleStyles.Key(MenuStyleMode.Xbox360)] = custom;

        Assert.Equal("#FF00FF", s.ConsoleStyleFor(MenuStyleMode.Xbox360).Accent);
        Assert.Equal("#FF00FF", s.Clone().ConsoleStyleFor(MenuStyleMode.Xbox360).Accent);
        Assert.False(custom.SameAs(ConsoleStyles.Default(MenuStyleMode.Xbox360)));
    }

    [Fact]
    public void ConsoleStylesAreTheOnlyOnesFlaggedAsConsole()
    {
        Assert.True(ConsoleStyles.IsConsole(MenuStyleMode.PlayStation5));
        Assert.False(ConsoleStyles.IsConsole(MenuStyleMode.Carousel));
        Assert.False(ConsoleStyles.IsConsole(MenuStyleMode.Radial));
    }

    [Fact]
    public void ThemeSoundAndVideoCountAsCustomisationAndSurviveClone()
    {
        var s = new AppSettings { EnableMenuBackgroundSound = true, MenuBackgroundSoundPath = "/x/a.mp3" };
        var custom = ConsoleStyles.Default(MenuStyleMode.PlayStation5);
        custom.BackgroundSoundPath = "/x/ps5.mp3";
        custom.StartupVideoPath = "/x/ps5.mp4";
        Assert.False(custom.SameAs(ConsoleStyles.Default(MenuStyleMode.PlayStation5)));

        s.ConsoleStyles[ConsoleStyles.Key(MenuStyleMode.PlayStation5)] = custom;
        var clone = s.Clone();
        Assert.Equal("/x/ps5.mp3", clone.ConsoleStyleFor(MenuStyleMode.PlayStation5).BackgroundSoundPath);
        Assert.Equal("/x/ps5.mp4", clone.ConsoleStyleFor(MenuStyleMode.PlayStation5).StartupVideoPath);
        Assert.True(clone.EnableMenuBackgroundSound);
        Assert.Equal("/x/a.mp3", clone.MenuBackgroundSoundPath);
    }
}
