namespace RadialLauncher.Core.Models;

/// <summary>One reading of a controller: which buttons are down and how far the sticks / triggers are pushed. Y grows downwards.</summary>
public sealed record GamepadSnapshot(IReadOnlySet<string> Buttons, double LX, double LY, double RX, double RY, double LT, double RT);

public enum RemapOutput
{
    /// <summary>Leave the button alone (it keeps its normal behaviour).</summary>
    Default = 0,
    /// <summary>Swallow the button: nothing is sent.</summary>
    Disabled,
    /// <summary>Press a key or a combination such as Ctrl+Shift+T.</summary>
    Key,
    MouseLeft,
    MouseRight,
    MouseMiddle,
    WheelUp,
    WheelDown,
    /// <summary>Switch to the next controller profile.</summary>
    NextProfile,
    PreviousProfile
}

public sealed class RemapBinding
{
    public RemapOutput Output { get; set; } = RemapOutput.Default;
    /// <summary>Key name or combination ("Space", "Ctrl+C", "Shift+Tab") when <see cref="Output"/> is Key.</summary>
    public string Key { get; set; } = string.Empty;
    /// <summary>Press and release again and again while the button is held.</summary>
    public bool Turbo { get; set; }
    public int TurboPerSecond { get; set; } = 10;
    /// <summary>Press once to hold, press again to release.</summary>
    public bool Toggle { get; set; }

    public RemapBinding Clone() => (RemapBinding)MemberwiseClone();

    public bool IsDefault => Output == RemapOutput.Default;

    public string Describe() => Output switch
    {
        RemapOutput.Default => "Default",
        RemapOutput.Disabled => "Disabled",
        RemapOutput.Key => (string.IsNullOrWhiteSpace(Key) ? "Key" : Key) + Flags(),
        RemapOutput.MouseLeft => "Left click" + Flags(),
        RemapOutput.MouseRight => "Right click" + Flags(),
        RemapOutput.MouseMiddle => "Middle click" + Flags(),
        RemapOutput.WheelUp => "Wheel up",
        RemapOutput.WheelDown => "Wheel down",
        RemapOutput.NextProfile => "Next profile",
        RemapOutput.PreviousProfile => "Previous profile",
        _ => Output.ToString()
    };

    private string Flags() => (Turbo ? $" (turbo {TurboPerSecond}/s)" : string.Empty) + (Toggle ? " (toggle)" : string.Empty);
}

public enum StickMode
{
    /// <summary>The stick is not touched.</summary>
    Default = 0,
    Disabled,
    Mouse,
    Wasd,
    Arrows,
    Scroll
}

public enum ResponseCurve
{
    Linear = 0,
    EnhancedPrecision,
    Quadratic,
    Cubic,
    EaseOut
}

public sealed class StickRemap
{
    public StickMode Mode { get; set; } = StickMode.Default;
    /// <summary>Radius around the centre that is ignored, 0-90 %.</summary>
    public int DeadZonePercent { get; set; } = 12;
    /// <summary>Speed multiplier for mouse / scroll output, 10-500 %.</summary>
    public int SensitivityPercent { get; set; } = 100;
    public ResponseCurve Curve { get; set; } = ResponseCurve.Linear;
    public bool InvertY { get; set; }
    public bool InvertX { get; set; }

    public StickRemap Clone() => (StickRemap)MemberwiseClone();
}

public enum LightbarMode
{
    /// <summary>Do not touch the light bar.</summary>
    Default = 0,
    Static,
    Rainbow,
    /// <summary>Green when full, through yellow to red when low.</summary>
    Battery,
    Off
}

public sealed class LightbarRemap
{
    public LightbarMode Mode { get; set; } = LightbarMode.Default;
    public string Color { get; set; } = "#2D7DFF";
    public LightbarRemap Clone() => (LightbarRemap)MemberwiseClone();
}

/// <summary>A DS4Windows-style profile: what every button, stick and trigger does while it is active.</summary>
public sealed class ControllerRemapProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New profile";

    /// <summary>Button id (FaceBottom, LB, DpadUp, LT, LStickUp ...) → what it does.</summary>
    public Dictionary<string, RemapBinding> Buttons { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Hold this button to switch every other button to <see cref="ShiftButtons"/> (a second layer). Empty = no shift layer.</summary>
    public string ShiftButton { get; set; } = string.Empty;
    public Dictionary<string, RemapBinding> ShiftButtons { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public StickRemap LeftStick { get; set; } = new();
    public StickRemap RightStick { get; set; } = new() { DeadZonePercent = 10 };

    /// <summary>How far a trigger is pulled before it counts as pressed (LT / RT buttons), 5-95 %.</summary>
    public int TriggerThresholdPercent { get; set; } = 50;

    /// <summary>Mouse speed in pixels per second at full stick and 100 % sensitivity.</summary>
    public int MouseSpeedPixelsPerSecond { get; set; } = 1100;

    public LightbarRemap Lightbar { get; set; } = new();

    /// <summary>Programs (process names such as "eldenring") that switch to this profile while they are in front.</summary>
    public List<string> Programs { get; set; } = new();

    public bool IsBuiltIn { get; set; }

    public ControllerRemapProfile Clone() => new()
    {
        Id = Id,
        Name = Name,
        Buttons = Buttons.ToDictionary(k => k.Key, k => k.Value.Clone(), StringComparer.OrdinalIgnoreCase),
        ShiftButton = ShiftButton,
        ShiftButtons = ShiftButtons.ToDictionary(k => k.Key, k => k.Value.Clone(), StringComparer.OrdinalIgnoreCase),
        LeftStick = LeftStick.Clone(),
        RightStick = RightStick.Clone(),
        TriggerThresholdPercent = TriggerThresholdPercent,
        MouseSpeedPixelsPerSecond = MouseSpeedPixelsPerSecond,
        Lightbar = Lightbar.Clone(),
        Programs = new List<string>(Programs),
        IsBuiltIn = IsBuiltIn
    };
}

public sealed class ControllerRemapSettings
{
    /// <summary>Master switch. Off by default, so it never fights Steam Input or DS4Windows unless you ask for it.</summary>
    public bool Enabled { get; set; }
    public Guid DefaultProfileId { get; set; }
    public List<ControllerRemapProfile> Profiles { get; set; } = new();
    /// <summary>Switch profile by the program in front (see each profile's program list).</summary>
    public bool AutoSwitch { get; set; } = true;
    /// <summary>The mapper stays quiet while one of the launcher's own menus is open, so navigating the menu does not type keys.</summary>
    public bool PauseWhileMenuOpen { get; set; } = true;
    /// <summary>Which controller picture the editor shows (a ControllerMapView id such as "dualsense"); empty = detect.</summary>
    public string DiagramController { get; set; } = string.Empty;

    /// <summary>Strips folders and ".exe" so "C:\\Games\\EldenRing\\eldenring.exe" and "eldenring" are the same program.</summary>
    public static string NormalizeProgram(string program)
    {
        var n = (program ?? string.Empty).Trim();
        var slash = n.LastIndexOfAny(new[] { '/', '\\' });
        if (slash >= 0) n = n[(slash + 1)..];
        return n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n[..^4] : n;
    }

    /// <summary>
    /// Which profile applies: the one a profile-switch button chose (until another program comes to the front), otherwise the profile
    /// listing the program in front, otherwise (when the front program is unknown) one whose program is running, otherwise the default.
    /// </summary>
    public ControllerRemapProfile ResolveProfile(Guid? manualId, string? foregroundProgram, Func<string, bool>? isRunning)
    {
        if (manualId is { } id && Profiles.FirstOrDefault(p => p.Id == id) is { } manual)
            return manual;

        if (AutoSwitch)
        {
            if (!string.IsNullOrWhiteSpace(foregroundProgram))
            {
                var fg = NormalizeProgram(foregroundProgram);
                var hit = Profiles.FirstOrDefault(p => p.Programs.Any(x => string.Equals(NormalizeProgram(x), fg, StringComparison.OrdinalIgnoreCase)));
                if (hit is not null)
                    return hit;
            }
            else if (isRunning is not null)
            {
                var running = Profiles.FirstOrDefault(p => p.Programs.Any(x => isRunning(NormalizeProgram(x))));
                if (running is not null)
                    return running;
            }
        }

        return DefaultProfile ?? new ControllerRemapProfile();
    }

    public ControllerRemapProfile? DefaultProfile => Profiles.FirstOrDefault(p => p.Id == DefaultProfileId) ?? Profiles.FirstOrDefault();

    public void EnsureDefaults()
    {
        Profiles ??= new List<ControllerRemapProfile>();
        if (Profiles.Count == 0)
        {
            Profiles.AddRange(ControllerRemapDefaults.CreateProfiles());
            DefaultProfileId = Profiles[0].Id;
        }

        foreach (var p in Profiles)
        {
            p.Buttons ??= new(StringComparer.OrdinalIgnoreCase);
            p.ShiftButtons ??= new(StringComparer.OrdinalIgnoreCase);
            p.LeftStick ??= new();
            p.RightStick ??= new();
            p.Lightbar ??= new();
            p.Programs ??= new();
            p.Buttons = new Dictionary<string, RemapBinding>(p.Buttons, StringComparer.OrdinalIgnoreCase);
            p.ShiftButtons = new Dictionary<string, RemapBinding>(p.ShiftButtons, StringComparer.OrdinalIgnoreCase);
            p.TriggerThresholdPercent = Math.Clamp(p.TriggerThresholdPercent, 5, 95);
            p.MouseSpeedPixelsPerSecond = Math.Clamp(p.MouseSpeedPixelsPerSecond, 100, 6000);
        }

        if (Profiles.All(p => p.Id != DefaultProfileId))
            DefaultProfileId = Profiles[0].Id;
    }

    public ControllerRemapSettings Clone() => new()
    {
        Enabled = Enabled,
        DefaultProfileId = DefaultProfileId,
        Profiles = Profiles.Select(p => p.Clone()).ToList(),
        AutoSwitch = AutoSwitch,
        PauseWhileMenuOpen = PauseWhileMenuOpen,
        DiagramController = DiagramController
    };
}

/// <summary>The profiles every installation starts with.</summary>
public static class ControllerRemapDefaults
{
    public static readonly string[] AllButtons =
    [
        "FaceBottom", "FaceRight", "FaceLeft", "FaceTop", "LB", "RB", "LT", "RT", "Back", "Start", "Guide",
        "DpadUp", "DpadDown", "DpadLeft", "DpadRight", "L3", "R3", "Touchpad",
        "LStickUp", "LStickDown", "LStickLeft", "LStickRight", "RStickUp", "RStickDown", "RStickLeft", "RStickRight"
    ];

    private static RemapBinding Key(string key) => new() { Output = RemapOutput.Key, Key = key };
    private static RemapBinding Mouse(RemapOutput o) => new() { Output = o };

    public static List<ControllerRemapProfile> CreateProfiles() =>
    [
        new ControllerRemapProfile
        {
            Id = Guid.Parse("c0000000-0000-0000-0000-000000000001"),
            Name = "Default (no changes)",
            IsBuiltIn = true
        },
        new ControllerRemapProfile
        {
            Id = Guid.Parse("c0000000-0000-0000-0000-000000000002"),
            Name = "Desktop: controller as mouse and keyboard",
            IsBuiltIn = true,
            LeftStick = new StickRemap { Mode = StickMode.Mouse, DeadZonePercent = 14, SensitivityPercent = 100, Curve = ResponseCurve.EnhancedPrecision },
            RightStick = new StickRemap { Mode = StickMode.Scroll, DeadZonePercent = 20, SensitivityPercent = 100 },
            Buttons =
            {
                ["FaceBottom"] = Mouse(RemapOutput.MouseLeft),
                ["FaceRight"] = Mouse(RemapOutput.MouseRight),
                ["FaceLeft"] = Key("Enter"),
                ["FaceTop"] = Key("Escape"),
                ["LB"] = Key("PageUp"),
                ["RB"] = Key("PageDown"),
                ["L3"] = Mouse(RemapOutput.MouseMiddle),
                ["Start"] = Key("Enter"),
                ["Back"] = Key("Escape"),
                ["DpadUp"] = Key("Up"),
                ["DpadDown"] = Key("Down"),
                ["DpadLeft"] = Key("Left"),
                ["DpadRight"] = Key("Right"),
                ["LT"] = Key("Backspace"),
                ["RT"] = Key("Tab")
            }
        },
        new ControllerRemapProfile
        {
            Id = Guid.Parse("c0000000-0000-0000-0000-000000000003"),
            Name = "Keyboard game: WASD + mouse look",
            IsBuiltIn = true,
            LeftStick = new StickRemap { Mode = StickMode.Wasd, DeadZonePercent = 25 },
            RightStick = new StickRemap { Mode = StickMode.Mouse, DeadZonePercent = 8, SensitivityPercent = 120, Curve = ResponseCurve.Quadratic },
            Buttons =
            {
                ["FaceBottom"] = Key("Space"),
                ["FaceRight"] = Key("C"),
                ["FaceLeft"] = Key("E"),
                ["FaceTop"] = Key("Q"),
                ["LB"] = Key("Shift"),
                ["RB"] = Key("R"),
                ["LT"] = Mouse(RemapOutput.MouseRight),
                ["RT"] = Mouse(RemapOutput.MouseLeft),
                ["L3"] = Key("Ctrl"),
                ["R3"] = Key("F"),
                ["Start"] = Key("Escape"),
                ["Back"] = Key("Tab"),
                ["DpadUp"] = Key("1"),
                ["DpadRight"] = Key("2"),
                ["DpadDown"] = Key("3"),
                ["DpadLeft"] = Key("4")
            }
        }
    ];
}
