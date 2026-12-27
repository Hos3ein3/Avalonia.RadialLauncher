using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// What a page says about the input in use, so it never names a button that is not there: while a controller is in use the buttons are the
/// ones of THAT controller (A / B / X / Y on an Xbox pad, Cross / Circle / Square / Triangle on a PlayStation pad), on the keyboard and mouse
/// they are keys (Enter, Esc ...). A theme's own default (PlayStation for the PS5 pages, Xbox for the Xbox pages) is used only until a controller
/// has been seen, for the pictures; the TEXT of a prompt follows the real device.
/// </summary>
public static class InputPrompts
{
    /// <summary>True while a controller (not the keyboard or mouse) is what the user last used.</summary>
    public static bool ControllerInUse => InputDeviceTracker.CurrentDevice != InputDeviceKind.KeyboardMouse;

    /// <summary>The family and PlayStation model whose button pictures to show: the connected controller's while one is in use, else the theme's own.</summary>
    public static (ControllerButtonLabels.Family Family, string Model) Resolve(ControllerButtonLabels.Family themeFamily, string themeModel) =>
        ControllerInUse ? (InputDeviceTracker.CurrentFamily, InputDeviceTracker.CurrentPsModel) : (themeFamily, themeModel);

    /// <summary>The name of a logical button on a controller family: "A" or "Cross" for FaceBottom, "View" or "Create" for Back ...</summary>
    public static string PadName(ControllerButtonLabels.Family family, string key) => family == ControllerButtonLabels.Family.PlayStation
        ? key switch
        {
            "FaceBottom" => "Cross", "FaceRight" => "Circle", "FaceLeft" => "Square", "FaceTop" => "Triangle",
            "LB" => "L1", "RB" => "R1", "LT" => "L2", "RT" => "R2",
            "Back" => "Create", "Start" => "Options", "Guide" => "PS", "L3" => "Left stick click", "R3" => "Right stick click",
            "Dpad" => "D-pad", "DpadUp" => "D-pad Up", "DpadDown" => "D-pad Down", "DpadLeft" => "D-pad Left", "DpadRight" => "D-pad Right",
            "Touchpad" => "Touchpad", _ => key
        }
        : key switch
        {
            "FaceBottom" => "A", "FaceRight" => "B", "FaceLeft" => "X", "FaceTop" => "Y",
            "LB" => "LB", "RB" => "RB", "LT" => "LT", "RT" => "RT",
            "Back" => "View", "Start" => "Menu", "Guide" => "Xbox", "L3" => "Left stick click", "R3" => "Right stick click",
            "Dpad" => "D-pad", "DpadUp" => "D-pad Up", "DpadDown" => "D-pad Down", "DpadLeft" => "D-pad Left", "DpadRight" => "D-pad Right",
            "Touchpad" => "Share", _ => key
        };

    /// <summary>The key of the keyboard that does what a controller button does in these pages.</summary>
    public static string KeyName(string key) => key switch
    {
        "FaceBottom" => "Enter", "FaceRight" => "Esc", "FaceLeft" => "F3", "FaceTop" => "F5",
        "LB" => "PgUp", "RB" => "PgDn", "Start" => "F2", "Back" => "G", _ => key
    };

    /// <summary>"Enter" on the keyboard, the real button's name on a controller.</summary>
    public static string Name(string key) => ControllerInUse ? PadName(InputDeviceTracker.CurrentFamily, key) : KeyName(key);

    /// <summary>"Press Enter to ..." or "Press A to ...": the verb phrase is added by the caller.</summary>
    public static string Press(string key) => "Press " + Name(key);
}
