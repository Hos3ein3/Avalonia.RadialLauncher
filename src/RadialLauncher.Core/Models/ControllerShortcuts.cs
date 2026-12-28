namespace RadialLauncher.Core.Models;

/// <summary>How a controller button is used to start a shortcut.</summary>
public enum ShortcutGesture { DoublePress = 0, LongPress = 1 }

/// <summary>What a controller shortcut does (the choices of the list in Settings → Controller and in the quick settings).</summary>
public enum ShortcutAction
{
    None = 0,
    ShowDesktop = 1,
    SwitchWindow = 2,
    CloseWindow = 3,
    MinimizeWindow = 4,
    Screenshot = 5,
    LockScreen = 6,
    OpenMenu = 7,
    ToggleKeyboard = 8,
    ToggleGamepadMouse = 9,
    PlayPause = 10,
    VolumeUp = 11,
    VolumeDown = 12,
    Mute = 13
}

/// <summary>One shortcut: a double press or a long press of a button runs an action. The button is a logical key (FaceBottom, Start, Back, LB ...).</summary>
public sealed class ControllerShortcut
{
    public string Button { get; set; } = "Start";
    public ShortcutGesture Gesture { get; set; } = ShortcutGesture.DoublePress;
    public ShortcutAction Action { get; set; } = ShortcutAction.ShowDesktop;

    public ControllerShortcut Clone() => (ControllerShortcut)MemberwiseClone();
}

public static class ControllerShortcuts
{
    public static IReadOnlyList<ShortcutAction> Actions { get; } = Enum.GetValues<ShortcutAction>().Where(a => a != ShortcutAction.None).ToList();
    public static IReadOnlyList<ShortcutGesture> Gestures { get; } = Enum.GetValues<ShortcutGesture>().ToList();

    public static string Name(ShortcutAction a) => a switch
    {
        ShortcutAction.ShowDesktop => "Hide all windows / bring them back",
        ShortcutAction.SwitchWindow => "Next window (Alt+Tab)",
        ShortcutAction.CloseWindow => "Close the window",
        ShortcutAction.MinimizeWindow => "Minimize the window",
        ShortcutAction.Screenshot => "Screenshot",
        ShortcutAction.LockScreen => "Lock the screen",
        ShortcutAction.OpenMenu => "Open the RadialLauncher menu",
        ShortcutAction.ToggleKeyboard => "Open / close the on-screen keyboard",
        ShortcutAction.ToggleGamepadMouse => "Controller mouse on / off",
        ShortcutAction.PlayPause => "Play / pause the music",
        ShortcutAction.VolumeUp => "Volume up",
        ShortcutAction.VolumeDown => "Volume down",
        ShortcutAction.Mute => "Mute",
        _ => "Nothing"
    };

    public static string Name(ShortcutGesture g) => g == ShortcutGesture.DoublePress ? "Double press" : "Hold";

    /// <summary>What a fresh install has: a double press of Options / Menu hides all windows, and brings them back the next time.</summary>
    public static List<ControllerShortcut> Defaults() => new() { new ControllerShortcut { Button = "Start", Gesture = ShortcutGesture.DoublePress, Action = ShortcutAction.ShowDesktop } };
}
