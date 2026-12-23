using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class ConsoleStylesTests
{
    [Fact]
    public void EveryConsoleStyleHasAValidDefaultPalette()
    {
        Assert.Equal(5, ConsoleStyles.All.Count);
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
}
