namespace RadialLauncher.Core.Models;

public enum MenuNodeType
{
    Category = 0,
    App = 1
}

public enum AppCommand
{
    Show = 0,
    Manage = 1,
    Help = 2
}

public enum HelpOsKind
{
    Windows = 0,
    Linux = 1,
    MacOS = 2
}

public enum MenuStyleMode
{
    Auto = 0,
    Radial = 1,
    Classic = 2,
    Windows8Tiles = 3,
    Spotlight = 4,
    DockBar = 5,
    Carousel = 6,
    PlayStation5 = 7,
    PlayStation4 = 8,
    PlayStation3 = 9,
    XboxOne = 10,
    Xbox360 = 11,
    XboxApp = 12,
    SteamBigPicture = 13,
    RockstarLauncher = 14,
    GogGalaxy = 15,
    EpicGames = 16,
    UbisoftConnect = 17,
    EaApp = 18,
    BattleNet = 19,
    /// <summary>Xbox Series X|S dashboard (2020 – present): black and green, square-ish tiles, a left-hand Guide.</summary>
    XboxSeriesX = 20,
    /// <summary>Nintendo Switch 2 HOME menu (2025): friendly flat light / dark look, portrait game tiles, round system icons along the bottom.</summary>
    NintendoSwitch2 = 21,
    /// <summary>Nintendo Switch HOME menu (2017-2024): flat, square game tiles, round system icons along the bottom, Basic White / Basic Black.</summary>
    NintendoSwitch = 22
}

public enum TileSize
{
    Auto = 0,
    Small = 1,
    Square = 2,
    Wide = 3
}

public enum ThemePreference
{
    FollowSystem = 0,
    Light = 1,
    Dark = 2
}

public enum LaunchType
{
    Executable = 0,
    Flatpak = 1,
    DesktopOrUrl = 2,
    MediaAction = 3,
    RunningApp = 4,
    KeyboardShortcut = 5,
    TimerAction = 6,
    FocusAction = 7,
    AudioDeviceAction = 8,
    DisplayAction = 9,
    /// <summary>Runs the text through the OS shell (sh -c / cmd /c): pipes, distrobox, brew, env vars, etc.</summary>
    ShellCommand = 10,
    /// <summary>Opens a web address in the default browser, or in the browser given in Arguments.</summary>
    OpenUrl = 11,
    /// <summary>Opens the built-in task manager (most consuming programs, End Task).</summary>
    OpenResourceMonitor = 12,
    EndTask = 13,
    /// <summary>Opens an image, sound or video from the Gallery in the built-in viewer / player.</summary>
    OpenGallery = 14,
    /// <summary>Switches to another user profile (Command = the user id).</summary>
    SwitchUser = 15,
    /// <summary>Activates a context-aware profile by hand (Command = the profile id, or empty for automatic).</summary>
    SwitchContextProfile = 16,
    /// <summary>Opens the themed "who is using this?" page.</summary>
    OpenProfilePicker = 17,
    /// <summary>Opens a web page in the built-in browser (or the browser chosen in Features &amp; System). Empty = the home page.</summary>
    OpenBrowser = 18
}

public enum MediaAction
{
    PlayPause = 0,
    NextTrack = 1,
    PreviousTrack = 2,
    VolumeUp = 3,
    VolumeDown = 4,
    Mute = 5,
    /// <summary>Jump back 10 seconds in the player that is playing.</summary>
    SeekBack10 = 6,
    /// <summary>Jump forward 10 seconds in the player that is playing.</summary>
    SeekForward10 = 7
}

public enum ScreenCorner
{
    TopLeft = 0,
    TopRight = 1,
    BottomLeft = 2,
    BottomRight = 3
}

public enum ProfileTriggerType
{
    Manual = 0,
    ProcessRunning = 1,
    GamepadConnected = 2,
    TimeRange = 3,
    ExternalDisplay = 4
}

public enum ScreenPreference
{
    PointerScreen = 0,
    PrimaryScreen = 1,
    SpecificScreen = 2
}
