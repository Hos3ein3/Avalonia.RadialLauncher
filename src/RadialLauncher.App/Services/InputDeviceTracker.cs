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

    /// <summary>Shown in every menu: who is using the launcher and which game profile is active (empty when none).</summary>
    public static string ActiveUserName { get; set; } = string.Empty;
    public static string ActiveGameProfileName { get; set; } = string.Empty;
    /// <summary>Name of the context-aware profile in effect (night time, game running ...); empty when none.</summary>
    public static string ActiveContextProfileName { get; set; } = string.Empty;

    /// <summary>Controller family and PlayStation generation of the pad in use (drives the button pictures in the menus).</summary>
    public static ControllerButtonLabels.Family CurrentFamily { get; private set; } = ControllerButtonLabels.Family.Xbox;
    public static string CurrentPsModel { get; private set; } = "PS4";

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
        var (family, psModel) = ControllerPromptIcons.Detect(activeProfileKey, controllers);
        var changed = CurrentDevice != next || CurrentFamily != family || CurrentPsModel != psModel;
        CurrentFamily = family;
        CurrentPsModel = psModel;
        if (changed)
        {
            CurrentDevice = next;
            DeviceChanged?.Invoke(CurrentDevice);
        }
    }
}
