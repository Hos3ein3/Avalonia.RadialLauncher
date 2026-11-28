using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

public enum InputDeviceKind
{
    KeyboardMouse,
    Xbox,
    PlayStation
}

public static class InputDeviceTracker
{
    public static InputDeviceKind CurrentDevice { get; private set; } = InputDeviceKind.KeyboardMouse;
    public static IBatteryStatusService? BatteryService { get; set; }
    public static AppSettings? LatestSettings { get; set; }

    public static event Action<InputDeviceKind>? DeviceChanged;

    public static void NotifyKeyboardOrMouse()
    {
        if (CurrentDevice != InputDeviceKind.KeyboardMouse)
        {
            CurrentDevice = InputDeviceKind.KeyboardMouse;
            DeviceChanged?.Invoke(CurrentDevice);
        }
    }

    public static void NotifyGamepad(string? activeProfileKey, IReadOnlyList<ControllerBatteryInfo>? controllers = null)
    {
        bool isPs = activeProfileKey is "PS5" or "PS4" or "PS3" ||
                    (controllers?.Any(c =>
                        c.Name.Contains("DualSense", StringComparison.OrdinalIgnoreCase) ||
                        c.Name.Contains("DualShock", StringComparison.OrdinalIgnoreCase) ||
                        c.Name.Contains("Sony", StringComparison.OrdinalIgnoreCase) ||
                        c.Name.Contains("PS", StringComparison.OrdinalIgnoreCase)) ?? false);

        var next = isPs ? InputDeviceKind.PlayStation : InputDeviceKind.Xbox;
        if (CurrentDevice != next)
        {
            CurrentDevice = next;
            DeviceChanged?.Invoke(CurrentDevice);
        }
    }
}
