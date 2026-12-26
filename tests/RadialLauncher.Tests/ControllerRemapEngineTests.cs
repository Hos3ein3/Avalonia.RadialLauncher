using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using Xunit;

namespace RadialLauncher.Tests;

public class ControllerRemapEngineTests
{
    private sealed class FakeOut : ISyntheticInputService
    {
        public List<string> Log = new();
        public int MouseDx, MouseDy, Wheel;
        public void MoveMouseRelative(int dx, int dy) { MouseDx += dx; MouseDy += dy; }
        public void MouseButton(bool isRightButton, bool isDown) => Log.Add($"mouse{(isRightButton ? 1 : 0)}:{isDown}");
        public void MouseWheel(int delta) { Wheel += delta; Log.Add($"wheel:{delta}"); }
        public void SendKeyTap(string keyName) => Log.Add($"tap:{keyName}");
        public void SendText(string text) { }
        public void KeyEvent(string keyName, bool isDown) => Log.Add($"{keyName}:{(isDown ? "down" : "up")}");
        public void MouseButtonEx(int button, bool isDown) => Log.Add($"mouse{button}:{isDown}");
    }

    private static GamepadSnapshot Snap(string[]? buttons = null, double lx = 0, double ly = 0, double rx = 0, double ry = 0, double lt = 0, double rt = 0) =>
        new(new HashSet<string>(buttons ?? Array.Empty<string>()), lx, ly, rx, ry, lt, rt);

    private static (ControllerRemapEngine Engine, FakeOut Out, ControllerRemapProfile Profile) Make()
    {
        var o = new FakeOut();
        var p = new ControllerRemapProfile();
        var e = new ControllerRemapEngine(o) { Profile = p };
        return (e, o, p);
    }

    [Fact]
    public void ButtonHoldsAKeyWhileHeld()
    {
        var (e, o, p) = Make();
        p.Buttons["FaceBottom"] = new RemapBinding { Output = RemapOutput.Key, Key = "Space" };
        e.Process(Snap(new[] { "FaceBottom" }), 0.01);
        e.Process(Snap(new[] { "FaceBottom" }), 0.01);
        Assert.Equal(new[] { "Space:down" }, o.Log);
        e.Process(Snap(), 0.01);
        Assert.Equal(new[] { "Space:down", "Space:up" }, o.Log);
    }

    [Fact]
    public void ComboPressesModifiersFirstAndReleasesInReverse()
    {
        var (e, o, p) = Make();
        p.Buttons["FaceTop"] = new RemapBinding { Output = RemapOutput.Key, Key = "Ctrl+Shift+T" };
        e.Process(Snap(new[] { "FaceTop" }), 0.01);
        e.Process(Snap(), 0.01);
        Assert.Equal(new[] { "Ctrl:down", "Shift:down", "T:down", "T:up", "Shift:up", "Ctrl:up" }, o.Log);
    }

    [Fact]
    public void DefaultAndDisabledSendNothingAndUnmappedButtonsAreIgnored()
    {
        var (e, o, p) = Make();
        p.Buttons["LB"] = new RemapBinding { Output = RemapOutput.Disabled };
        e.Process(Snap(new[] { "LB", "RB" }), 0.01);
        e.Process(Snap(), 0.01);
        Assert.Empty(o.Log);
    }

    [Fact]
    public void MouseButtonsAndTriggersAsButtons()
    {
        var (e, o, p) = Make();
        p.Buttons["RT"] = new RemapBinding { Output = RemapOutput.MouseLeft };
        p.TriggerThresholdPercent = 40;
        e.Process(Snap(rt: 0.3), 0.01);
        Assert.Empty(o.Log);
        e.Process(Snap(rt: 0.6), 0.01);
        e.Process(Snap(rt: 0.0), 0.01);
        Assert.Equal(new[] { "mouse0:True", "mouse0:False" }, o.Log);
    }

    [Fact]
    public void TurboPulsesWhileHeld()
    {
        var (e, o, p) = Make();
        p.Buttons["FaceLeft"] = new RemapBinding { Output = RemapOutput.Key, Key = "X", Turbo = true, TurboPerSecond = 10 };
        for (var i = 0; i < 40; i++)
            e.Process(Snap(new[] { "FaceLeft" }), 0.02);        // 0.8 s held
        e.Process(Snap(), 0.02);
        var downs = o.Log.Count(l => l == "X:down");
        Assert.InRange(downs, 6, 10);
        Assert.Equal("X:up", o.Log[^1]);
    }

    [Fact]
    public void ToggleKeepsTheKeyDownUntilThePressedAgain()
    {
        var (e, o, p) = Make();
        p.Buttons["L3"] = new RemapBinding { Output = RemapOutput.Key, Key = "Shift", Toggle = true };
        e.Process(Snap(new[] { "L3" }), 0.01);
        e.Process(Snap(), 0.01);
        Assert.Equal(new[] { "Shift:down" }, o.Log);
        e.Process(Snap(new[] { "L3" }), 0.01);
        e.Process(Snap(), 0.01);
        Assert.Equal(new[] { "Shift:down", "Shift:up" }, o.Log);
    }

    [Fact]
    public void ShiftLayerUsesTheSecondSetOfBindings()
    {
        var (e, o, p) = Make();
        p.ShiftButton = "LB";
        p.Buttons["FaceBottom"] = new RemapBinding { Output = RemapOutput.Key, Key = "A" };
        p.ShiftButtons["FaceBottom"] = new RemapBinding { Output = RemapOutput.Key, Key = "B" };
        e.Process(Snap(new[] { "LB", "FaceBottom" }), 0.01);
        e.Process(Snap(), 0.01);
        Assert.Equal(new[] { "B:down", "B:up" }, o.Log);
    }

    [Fact]
    public void StickAsMouseMovesWithDeadZoneAndSpeed()
    {
        var (e, o, p) = Make();
        p.LeftStick = new StickRemap { Mode = StickMode.Mouse, DeadZonePercent = 20, SensitivityPercent = 100 };
        p.MouseSpeedPixelsPerSecond = 1000;
        for (var i = 0; i < 10; i++)
            e.Process(Snap(lx: 0.1), 0.01);               // inside the dead zone
        Assert.Equal(0, o.MouseDx);
        for (var i = 0; i < 100; i++)
            e.Process(Snap(lx: 1.0, ly: 0), 0.01);        // 1 s at full tilt
        Assert.InRange(o.MouseDx, 950, 1050);
        Assert.Equal(0, o.MouseDy);
    }

    [Fact]
    public void StickAsWasdHoldsAndReleasesKeys()
    {
        var (e, o, p) = Make();
        p.LeftStick = new StickRemap { Mode = StickMode.Wasd, DeadZonePercent = 20 };
        e.Process(Snap(ly: -1), 0.01);
        Assert.Contains("W:down", o.Log);
        e.Process(Snap(ly: 0), 0.01);
        Assert.Contains("W:up", o.Log);
    }

    [Fact]
    public void StickDirectionCanBeBoundLikeAButton()
    {
        var (e, o, p) = Make();
        p.Buttons["RStickRight"] = new RemapBinding { Output = RemapOutput.Key, Key = "E" };
        e.Process(Snap(rx: 0.9), 0.01);
        e.Process(Snap(), 0.01);
        Assert.Equal(new[] { "E:down", "E:up" }, o.Log);
    }

    [Fact]
    public void NextProfileRaisesAnEvent()
    {
        var (e, _, p) = Make();
        p.Buttons["Guide"] = new RemapBinding { Output = RemapOutput.NextProfile };
        var steps = new List<int>();
        e.ProfileStep += steps.Add;
        e.Process(Snap(new[] { "Guide" }), 0.01);
        Assert.Equal(new[] { 1 }, steps);
    }

    [Fact]
    public void ChangingTheProfileReleasesWhatWasHeld()
    {
        var (e, o, p) = Make();
        p.Buttons["FaceBottom"] = new RemapBinding { Output = RemapOutput.Key, Key = "Space" };
        e.Process(Snap(new[] { "FaceBottom" }), 0.01);
        e.Profile = new ControllerRemapProfile();
        Assert.Equal("Space:up", o.Log[^1]);
    }

    [Theory]
    [InlineData(ResponseCurve.Linear, 0.5, 0.5)]
    [InlineData(ResponseCurve.Quadratic, 0.5, 0.25)]
    [InlineData(ResponseCurve.Cubic, 0.5, 0.125)]
    [InlineData(ResponseCurve.EaseOut, 0.5, 0.75)]
    public void CurvesShapeTheStick(ResponseCurve curve, double input, double expected) =>
        Assert.Equal(expected, ControllerRemapEngine.Curve(curve, input), 3);

    [Fact]
    public void DefaultsAreValidAndRoundTrip()
    {
        var s = new ControllerRemapSettings();
        s.EnsureDefaults();
        Assert.True(s.Profiles.Count >= 3);
        Assert.Equal(s.Profiles[0].Id, s.DefaultProfileId);
        var clone = s.Clone();
        clone.Profiles[1].Buttons["FaceBottom"].Key = "Z";
        Assert.NotEqual("Z", s.Profiles[1].Buttons["FaceBottom"].Key);
        var json = System.Text.Json.JsonSerializer.Serialize(s);
        var back = System.Text.Json.JsonSerializer.Deserialize<ControllerRemapSettings>(json)!;
        back.EnsureDefaults();
        Assert.Equal(s.Profiles.Count, back.Profiles.Count);
    }

    private static ControllerRemapSettings TwoGames()
    {
        var s = new ControllerRemapSettings { Enabled = true };
        s.EnsureDefaults();
        s.Profiles.Add(new ControllerRemapProfile { Name = "Elden", Programs = { "C:\\Games\\eldenring.exe" } });
        s.Profiles.Add(new ControllerRemapProfile { Name = "Racing", Programs = { "forza" } });
        return s;
    }

    [Fact]
    public void ProfileFollowsTheProgramInFront()
    {
        var s = TwoGames();
        Assert.Equal("Elden", s.ResolveProfile(null, "eldenring", null).Name);
        Assert.Equal("Elden", s.ResolveProfile(null, "EldenRing.exe", null).Name);
        Assert.Equal("Racing", s.ResolveProfile(null, "forza", null).Name);
        Assert.Equal(s.DefaultProfile!.Name, s.ResolveProfile(null, "notepad", null).Name);
    }

    [Fact]
    public void UnknownFrontProgramFallsBackToWhatIsRunningThenDefault()
    {
        var s = TwoGames();
        Assert.Equal("Racing", s.ResolveProfile(null, null, n => n == "forza").Name);
        Assert.Equal(s.DefaultProfile!.Name, s.ResolveProfile(null, null, _ => false).Name);
    }

    [Fact]
    public void ManualChoiceWinsAndAutoSwitchCanBeOff()
    {
        var s = TwoGames();
        var racing = s.Profiles.First(p => p.Name == "Racing");
        Assert.Equal("Racing", s.ResolveProfile(racing.Id, "eldenring", null).Name);
        s.AutoSwitch = false;
        Assert.Equal(s.DefaultProfile!.Name, s.ResolveProfile(null, "eldenring", null).Name);
    }

    [Theory]
    [InlineData("C:\\Games\\Foo\\foo.exe", "foo")]
    [InlineData("/usr/bin/foo", "foo")]
    [InlineData("Foo.EXE", "Foo")]
    [InlineData("  foo ", "foo")]
    public void ProgramNamesAreNormalised(string input, string expected) =>
        Assert.Equal(expected, ControllerRemapSettings.NormalizeProgram(input));
}
