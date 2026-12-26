namespace RadialLauncher.Core.Models;

/// <summary>Button names for the "Controller menu chord" picker, written the way each controller family labels them.</summary>
public static class ControllerButtonLabels
{
    public const string NoneLabel = "None";

    /// <summary>Buttons that can take part in the open-menu chord, in display order.</summary>
    public static readonly IReadOnlyList<string> ChordButtonKeys =
    [
        "Back", "Start", "Guide", "LB", "RB", "LT", "RT", "L3", "R3",
        "FaceBottom", "FaceRight", "FaceLeft", "FaceTop",
        "DpadUp", "DpadDown", "DpadLeft", "DpadRight"
    ];

    /// <summary>Everything a game profile can override: the chord buttons plus touchpad and the eight stick directions.</summary>
    public static readonly IReadOnlyList<string> OverridableKeys =
        ChordButtonKeys.Concat(new[]
        {
            "Touchpad", "Misc1", "LStickUp", "LStickDown", "LStickLeft", "LStickRight", "RStickUp", "RStickDown", "RStickLeft", "RStickRight"
        }).ToList();

    public enum Family { Xbox, PlayStation, Nintendo, SteamDeck }

    public static Family FamilyOf(string? profileKey)
    {
        var k = profileKey ?? string.Empty;
        if (k.StartsWith("PS", StringComparison.OrdinalIgnoreCase)) return Family.PlayStation;
        if (k.StartsWith("Switch", StringComparison.OrdinalIgnoreCase)) return Family.Nintendo;
        if (k.StartsWith("Steam", StringComparison.OrdinalIgnoreCase)) return Family.SteamDeck;
        return Family.Xbox;
    }

    public static string LabelFor(string key, Family family) => (family, key) switch
    {
        (Family.PlayStation, "Misc1") => "Mic mute",
        (_, "Misc1") => "Share button",
        (_, "Touchpad") => "Touchpad",
        (_, "LStickUp") => "Left stick up",
        (_, "LStickDown") => "Left stick down",
        (_, "LStickLeft") => "Left stick left",
        (_, "LStickRight") => "Left stick right",
        (_, "RStickUp") => "Right stick up",
        (_, "RStickDown") => "Right stick down",
        (_, "RStickLeft") => "Right stick left",
        (_, "RStickRight") => "Right stick right",
        (_, "DpadUp") => "D-pad Up",
        (_, "DpadDown") => "D-pad Down",
        (_, "DpadLeft") => "D-pad Left",
        (_, "DpadRight") => "D-pad Right",
        (_, "L3") => "Left stick click (L3)",
        (_, "R3") => "Right stick click (R3)",

        (Family.PlayStation, "FaceBottom") => "Cross",
        (Family.PlayStation, "FaceRight") => "Circle",
        (Family.PlayStation, "FaceLeft") => "Square",
        (Family.PlayStation, "FaceTop") => "Triangle",
        (Family.PlayStation, "LB") => "L1",
        (Family.PlayStation, "RB") => "R1",
        (Family.PlayStation, "LT") => "L2",
        (Family.PlayStation, "RT") => "R2",
        (Family.PlayStation, "Back") => "Share / Create",
        (Family.PlayStation, "Start") => "Options",
        (Family.PlayStation, "Guide") => "PS button",

        (Family.Nintendo, "FaceBottom") => "B",
        (Family.Nintendo, "FaceRight") => "A",
        (Family.Nintendo, "FaceLeft") => "Y",
        (Family.Nintendo, "FaceTop") => "X",
        (Family.Nintendo, "LB") => "L",
        (Family.Nintendo, "RB") => "R",
        (Family.Nintendo, "LT") => "ZL",
        (Family.Nintendo, "RT") => "ZR",
        (Family.Nintendo, "Back") => "Minus",
        (Family.Nintendo, "Start") => "Plus",
        (Family.Nintendo, "Guide") => "Home",

        (Family.SteamDeck, "FaceBottom") => "A",
        (Family.SteamDeck, "FaceRight") => "B",
        (Family.SteamDeck, "FaceLeft") => "X",
        (Family.SteamDeck, "FaceTop") => "Y",
        (Family.SteamDeck, "LB") => "L1",
        (Family.SteamDeck, "RB") => "R1",
        (Family.SteamDeck, "LT") => "L2",
        (Family.SteamDeck, "RT") => "R2",
        (Family.SteamDeck, "Back") => "View",
        (Family.SteamDeck, "Start") => "Menu",
        (Family.SteamDeck, "Guide") => "Steam button",

        (_, "FaceBottom") => "A",
        (_, "FaceRight") => "B",
        (_, "FaceLeft") => "X",
        (_, "FaceTop") => "Y",
        (_, "LB") => "LB",
        (_, "RB") => "RB",
        (_, "LT") => "LT",
        (_, "RT") => "RT",
        (_, "Back") => "View (Back)",
        (_, "Start") => "Menu (Start)",
        (_, "Guide") => "Xbox button",
        _ => key
    };

    public static IReadOnlyList<string> OptionsFor(string? profileKey)
    {
        var family = FamilyOf(profileKey);
        return new[] { NoneLabel }.Concat(ChordButtonKeys.Select(k => LabelFor(k, family))).ToList();
    }

    /// <summary>Button key for a label (empty string for "None" / unknown).</summary>
    public static string KeyFor(string? label, string? profileKey)
    {
        if (string.IsNullOrWhiteSpace(label) || label == NoneLabel)
            return string.Empty;
        var family = FamilyOf(profileKey);
        return ChordButtonKeys.FirstOrDefault(k => LabelFor(k, family) == label) ?? string.Empty;
    }

    public static string LabelOfKey(string? key, string? profileKey) =>
        string.IsNullOrWhiteSpace(key) ? NoneLabel : LabelFor(key.Trim(), FamilyOf(profileKey));

    /// <summary>Splits a stored chord such as "Back+Start" into its (up to two) button keys.</summary>
    public static (string First, string Second) SplitChord(string? chord)
    {
        var parts = (chord ?? string.Empty).Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return (parts.Length > 0 ? parts[0] : string.Empty, parts.Length > 1 ? parts[1] : string.Empty);
    }

    public static string JoinChord(string first, string second) =>
        string.Join("+", new[] { first, second }.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.OrdinalIgnoreCase));
}
