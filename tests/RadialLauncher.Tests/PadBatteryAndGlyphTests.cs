using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public class PadBatteryAndGlyphTests
{
    [Fact]
    public void LinuxPowerSupplyFillsInAPadWhoseChargeSdlCannotRead()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        var d = Directory.CreateDirectory(Path.Combine(root, "ps-controller-battery-aa:bb")).FullName;
        File.WriteAllText(Path.Combine(d, "capacity"), "64");
        File.WriteAllText(Path.Combine(d, "status"), "Charging");
        var list = new List<ControllerBatteryInfo> { new("DualSense Wireless Controller", null, true) };
        GamepadInputService.MergeLinuxPadBatteries(list, root);
        Assert.Equal(64, list[0].BatteryPercent);
        Assert.True(list[0].IsCharging);
        Directory.Delete(root, true);
    }

    [Fact]
    public void KeysTheLauncherMakesForTheControllerDoNotSwitchTheGlyphsToTheKeyboard()
    {
        InputDeviceTracker.NotifyGamepad("PS5");
        Assert.Equal(InputDeviceKind.PlayStation, InputDeviceTracker.CurrentDevice);
        InputDeviceTracker.LastGamepadActivityUtc = DateTime.UtcNow;
        InputDeviceTracker.NotifyKeyboardOrMouse();                    // the key the mapper / focus code sends right after a button
        Assert.Equal(InputDeviceKind.PlayStation, InputDeviceTracker.CurrentDevice);
        InputDeviceTracker.LastGamepadActivityUtc = DateTime.MinValue;
        InputDeviceTracker.NotifyKeyboardOrMouse();                    // a real key press later
        Assert.Equal(InputDeviceKind.KeyboardMouse, InputDeviceTracker.CurrentDevice);
    }
}
