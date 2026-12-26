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

public class MenuNavigationGlyphTests
{
    [Avalonia.Headless.XUnit.AvaloniaFact]
    public void MovingThroughAMenuWithTheControllerKeepsTheControllerPictures()
    {
        var config = new RadialLauncher.Core.Models.MenuConfig { Settings = new RadialLauncher.Core.Models.AppSettings { MenuStyle = RadialLauncher.Core.Models.MenuStyleMode.PlayStation5 } };
        config.Root.Children.Add(new RadialLauncher.Core.Models.MenuNode { Name = "A", Type = RadialLauncher.Core.Models.MenuNodeType.Category });
        config.Root.Children.Add(new RadialLauncher.Core.Models.MenuNode { Name = "B", Type = RadialLauncher.Core.Models.MenuNodeType.Category });
        var vm = new RadialLauncher.App.ViewModels.RadialMenuViewModel();
        vm.LoadConfig(config);
        var window = new RadialLauncher.App.Views.ConsoleMenuWindow(vm, RadialLauncher.Core.Models.MenuStyleMode.PlayStation5) { Width = 1200, Height = 700 };
        window.PrepareAndShow();
        for (var i = 0; i < 3; i++) { System.Threading.Thread.Sleep(50); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }

        InputDeviceTracker.LastGamepadActivityUtc = DateTime.MinValue;
        InputDeviceTracker.NotifyGamepad("PS5");
        Assert.Equal(InputDeviceKind.PlayStation, InputDeviceTracker.CurrentDevice);
        RadialLauncher.App.Services.MenuControllerInput.Send(window, config.Settings, RadialLauncher.App.Services.MenuNavAction.Right);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(InputDeviceKind.PlayStation, InputDeviceTracker.CurrentDevice);      // the key made for the controller is not the keyboard
        window.Close();
    }
}
