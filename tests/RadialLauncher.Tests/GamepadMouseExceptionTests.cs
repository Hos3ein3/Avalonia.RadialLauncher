using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class GamepadMouseExceptionTests
{
    [Fact]
    public void ProgramsOnTheExceptionListAreMatchedWithoutExeOrCase()
    {
        var s = new AppSettings { GamepadMouseExceptPrograms = "steam, SteamWebHelper.exe;\nretroarch" };
        Assert.True(s.IsGamepadMouseExcepted("Steam.exe"));
        Assert.True(s.IsGamepadMouseExcepted("steamwebhelper"));
        Assert.True(s.IsGamepadMouseExcepted("RetroArch"));
        Assert.False(s.IsGamepadMouseExcepted("chrome"));
        Assert.False(s.IsGamepadMouseExcepted(null));
        Assert.False(new AppSettings { GamepadMouseExceptPrograms = "" }.IsGamepadMouseExcepted("steam"));
    }

    [Fact]
    public void TheStatusLineSizeIsKeptInRangeAndCopied()
    {
        var s = new AppSettings { StatusLineScalePercent = 0 };
        s.Normalize();
        Assert.Equal(100, s.StatusLineScalePercent);
        Assert.Equal(160, new AppSettings { StatusLineScalePercent = 160 }.Clone().StatusLineScalePercent);
    }
}
