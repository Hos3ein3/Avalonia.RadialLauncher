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

    /// <summary>Name of the controller that is actually connected (empty when none, or when the system does not give a name).</summary>
    public static string ConnectedControllerName { get; set; } = string.Empty;
    /// <summary>Your controllers with their names, colours and battery, for the menus' status line (empty when switched off).</summary>
    public static IReadOnlyList<ControllerStatus> ControllerStatuses { get; set; } = Array.Empty<ControllerStatus>();

    /// <summary>Profile of the controller mapper in use, and the smart menu profile (empty when default / off).</summary>
    public static string ActiveMapperProfileName { get; set; } = string.Empty;
    public static string ActiveMenuProfileName { get; set; } = string.Empty;

    /// <summary>
    /// When a menu opens: if a controller is connected (even one plugged in after the app started) its buttons are shown, with
    /// the pictures of that controller. A key press afterwards switches back to keyboard hints, as before.
    /// </summary>
    public static void SyncConnected(bool connected, string? profileKey, IReadOnlyList<ControllerBatteryInfo>? controllers)
    {
        ConnectedControllerName = controllers is { Count: > 0 } ? controllers[0].Name : string.Empty;
        if (connected || controllers is { Count: > 0 })
            NotifyGamepad(profileKey, controllers);
    }

    /// <summary>Controller family and PlayStation generation of the pad in use (drives the button pictures in the menus).</summary>
    public static ControllerButtonLabels.Family CurrentFamily { get; private set; } = ControllerButtonLabels.Family.Xbox;
    public static string CurrentPsModel { get; private set; } = "PS4";

    public static event Action<InputDeviceKind>? DeviceChanged;

    /// <summary>Raised around key events the launcher makes itself for the controller (so they do not count as the keyboard).</summary>
    public static int SyntheticDepth { get; set; }
    /// <summary>When a controller button was last pressed: keys / clicks right after it come from the controller's own mapping, not from a person at the keyboard.</summary>
    public static DateTime LastGamepadActivityUtc { get; set; } = DateTime.MinValue;

    public static void NotifyKeyboardOrMouse()
    {
        if (SyntheticDepth > 0 || (DateTime.UtcNow - LastGamepadActivityUtc).TotalMilliseconds < 700)
            return;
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
