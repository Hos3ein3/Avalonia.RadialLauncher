namespace RadialLauncher.Core.Models;

public enum ControllerAction
{
    None = 0,
    NavigateUp = 1,
    NavigateDown = 2,
    NavigateLeft = 3,
    NavigateRight = 4,
    Confirm = 5,
    Back = 6,
    NextPage = 7,
    PreviousPage = 8,
    OpenMenu = 9,
    CloseMenu = 10,
    SwitchTab = 11
}

public static class ControllerProfileDefaults
{
    public static readonly IReadOnlyList<(string Key, string DisplayName)> CustomControllerOptions =
    [
        ("PS4", "PS4 (DualShock 4)"),
        ("PS5", "PS5 (DualSense)"),
        ("XboxSeries", "Xbox Series X|S"),
        ("XboxOne", "Xbox One"),
        ("Xbox360", "Xbox 360"),
        ("PS3", "PS3 (DualShock 3)"),
        ("SwitchPro", "Nintendo Switch Pro"),
        ("SwitchJoycons", "Nintendo Switch Joy-Cons"),
        ("SteamDeck", "Steam Deck"),
        ("SteamController1", "Steam Controller"),
        ("ArcadeStick", "Arcade Stick"),
        ("Custom", "Simple Gamepad (Custom)")
    ];

    public static Dictionary<string, ControllerAction> CreateDefaultMappings() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["DpadUp"] = ControllerAction.NavigateUp,
        ["DpadDown"] = ControllerAction.NavigateDown,
        ["DpadLeft"] = ControllerAction.NavigateLeft,
        ["DpadRight"] = ControllerAction.NavigateRight,
        ["FaceBottom"] = ControllerAction.Confirm,
        ["FaceRight"] = ControllerAction.Back,
        ["FaceLeft"] = ControllerAction.None,
        ["FaceTop"] = ControllerAction.None,
        ["LB"] = ControllerAction.PreviousPage,
        ["RB"] = ControllerAction.NextPage,
        ["LT"] = ControllerAction.None,
        ["RT"] = ControllerAction.None,
        ["Back"] = ControllerAction.Back,
        ["Start"] = ControllerAction.OpenMenu,
        ["Guide"] = ControllerAction.OpenMenu,
        ["L3"] = ControllerAction.None,
        ["R3"] = ControllerAction.None
    };

    public static Dictionary<string, Dictionary<string, ControllerAction>> CloneProfiles(
        Dictionary<string, Dictionary<string, ControllerAction>>? source)
    {
        var result = new Dictionary<string, Dictionary<string, ControllerAction>>(StringComparer.OrdinalIgnoreCase);
        if (source is null)
            return result;

        foreach (var (profileKey, map) in source)
        {
            result[profileKey] = map is not null
                ? new Dictionary<string, ControllerAction>(map, StringComparer.OrdinalIgnoreCase)
                : CreateDefaultMappings();
        }

        return result;
    }
}
