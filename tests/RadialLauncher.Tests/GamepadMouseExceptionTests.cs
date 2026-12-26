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

public class TouchpadMouseSettingsTests
{
    [Fact]
    public void TouchpadMouseSettingsAreOffByDefaultKeptInRangeAndCopied()
    {
        var s = new AppSettings();
        Assert.False(s.EnableTouchpadMouse);
        s.TouchpadMouseSensitivity = 99; s.EnableTouchpadMouse = true;
        s.Normalize();
        Assert.Equal(5.0, s.TouchpadMouseSensitivity);
        var c = s.Clone();
        Assert.True(c.EnableTouchpadMouse);
        Assert.True(c.TouchpadTapToClick);
        Assert.True(c.TouchpadTwoFingerRightClick && c.TouchpadPressRightSide);
        Assert.Equal(5.0, c.TouchpadMouseSensitivity);
    }
}
