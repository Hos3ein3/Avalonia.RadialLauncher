using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class GameControllerProfileTests
{
    private static GameControllerProfile Profile(string processes, bool enabled = true) =>
        new() { Name = "Game", ProcessNames = processes, Enabled = enabled };

    [Fact]
    public void FindActive_MatchesIgnoringCaseAndExeSuffix()
    {
        var p = Profile("TLOU-II.exe, other");
        Assert.Same(p, GameControllerProfile.FindActive([p], ["tlou-ii", "explorer"]));
    }

    [Fact]
    public void FindActive_ReturnsNullWhenGameNotRunningOrProfileDisabled()
    {
        Assert.Null(GameControllerProfile.FindActive([Profile("tlou-ii")], ["explorer"]));
        Assert.Null(GameControllerProfile.FindActive([Profile("tlou-ii", enabled: false)], ["tlou-ii"]));
    }

    [Fact]
    public void FindActive_MatchesLinuxTruncatedProcessNames()
    {
        var p = Profile("TheLastOfUsPartII.exe");
        Assert.Same(p, GameControllerProfile.FindActive([p], ["TheLastOfUsPart"])); // 15 characters
    }

    [Fact]
    public void Clone_CopiesOverrides()
    {
        var p = Profile("a");
        p.Overrides["Touchpad"] = ControllerAction.None;
        var copy = p.Clone();
        p.Overrides["Touchpad"] = ControllerAction.Confirm;
        Assert.Equal(ControllerAction.None, copy.Overrides["Touchpad"]);
    }
}
