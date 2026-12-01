using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Svg.Skia;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// Button prompt pictures (Gamepad-Prompt-Asset-Pack in Assets/Controllers) for the controller that is actually in use,
/// so the menu hints show the real button instead of a letter.
/// </summary>
internal static class ControllerPromptIcons
{
    private static readonly string PackRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "Controllers", "Gamepad-Prompt-Asset-Pack");
    private static readonly Dictionary<string, IImage?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Returns the prompt picture for a logical button key (FaceBottom, LB, Start ...), or null when the pack has none.</summary>
    public static IImage? Get(ControllerButtonLabels.Family family, string psModel, string buttonKey)
    {
        var file = ResolveFile(family, psModel, buttonKey);
        if (file is null)
            return null;

        var full = Path.Combine(PackRoot, file);
        if (Cache.TryGetValue(full, out var cached))
            return cached;

        IImage? image = null;
        try
        {
            if (File.Exists(full))
            {
                var source = SvgSource.Load(full);
                image = source is null ? null : new SvgImage { Source = source };
            }
        }
        catch
        {
            image = null;
        }

        Cache[full] = image;
        return image;
    }

    /// <summary>Relative path (inside the pack) of the prompt for this button on this controller family.</summary>
    internal static string? ResolveFile(ControllerButtonLabels.Family family, string psModel, string key)
    {
        string Shared(string name) => Path.Combine("Shared", $"shared-{name}.svg");
        string Ps(string name) => Path.Combine("PlayStation", name);

        // Shapes common to every family.
        var common = key switch
        {
            "DpadUp" => Shared("D-PAD Up"),
            "DpadDown" => Shared("D-PA Down"),
            "DpadLeft" => Shared("D-PAD Left"),
            "DpadRight" => Shared("D-PAD Right"),
            "L3" => Shared("Left Stick Click"),
            "R3" => Shared("Right Stick Click"),
            _ => null
        };

        switch (family)
        {
            case ControllerButtonLabels.Family.PlayStation:
                return key switch
                {
                    "FaceBottom" => Ps("ps-Cross-Color.svg"),
                    "FaceRight" => Ps("ps-Circle-Color.svg"),
                    "FaceLeft" => Ps("ps-Square-Color.svg"),
                    "FaceTop" => Ps("ps-Triangle-Color.svg"),
                    "LB" => Shared("L1"),
                    "RB" => Shared("R1"),
                    "LT" => Shared("L2"),
                    "RT" => Shared("R2"),
                    "Back" => psModel == "PS5" ? Ps("ps5-Create.svg") : psModel == "PS3" ? Ps("ps3-Select.svg") : Ps("ps4-Share.svg"),
                    "Start" => psModel == "PS5" ? Ps("ps5-Option.svg") : psModel == "PS3" ? Ps("ps3-Start.svg") : Ps("ps4-Option.svg"),
                    "Guide" => Ps("ps-Guide.svg"),
                    _ => common
                };

            case ControllerButtonLabels.Family.Nintendo:
                return key switch
                {
                    // Switch layout: the bottom button is B and the right button is A.
                    "FaceBottom" => Shared("B-Color"),
                    "FaceRight" => Shared("A-Color"),
                    "FaceLeft" => Shared("Y-Color"),
                    "FaceTop" => Shared("X-Color"),
                    "LB" => Path.Combine("Nintendo", "nintendo-L.svg"),
                    "RB" => Path.Combine("Nintendo", "nintendo-R.svg"),
                    "LT" => Path.Combine("Nintendo", "nintendo-ZL.svg"),
                    "RT" => Path.Combine("Nintendo", "nintendo-ZR.svg"),
                    "Back" => Path.Combine("Nintendo", "nintendo-Minus.svg"),
                    "Start" => Path.Combine("Nintendo", "nintendo-Plus.svg"),
                    "Guide" => Path.Combine("Nintendo", "nintendoswitch-Guide.svg"),
                    "L3" => Path.Combine("Nintendo", "nintendo-L Click.svg"),
                    "R3" => Path.Combine("Nintendo", "nintendo-R Click.svg"),
                    _ => common
                };

            case ControllerButtonLabels.Family.SteamDeck:
                return key switch
                {
                    "FaceBottom" => Shared("A-Color"),
                    "FaceRight" => Shared("B-Color"),
                    "FaceLeft" => Shared("X-Color"),
                    "FaceTop" => Shared("Y-Color"),
                    "LB" => Shared("L1"),
                    "RB" => Shared("R1"),
                    "LT" => Shared("L2"),
                    "RT" => Shared("R2"),
                    "Back" => Shared("Select"),
                    "Start" => Shared("Start"),
                    "Guide" => Path.Combine("Steam", "steam-Guide.svg"),
                    _ => common
                };

            default: // Xbox and generic pads
                return key switch
                {
                    "FaceBottom" => Shared("A-Color"),
                    "FaceRight" => Shared("B-Color"),
                    "FaceLeft" => Shared("X-Color"),
                    "FaceTop" => Shared("Y-Color"),
                    "LB" => Shared("Left Bumper"),
                    "RB" => Shared("Right Bumper"),
                    "LT" => Shared("Left Trigger"),
                    "RT" => Shared("Right Trigger"),
                    "Back" => Path.Combine("Xbox", "xbox-View.svg"),
                    "Start" => Path.Combine("Xbox", "xbox-Menu.svg"),
                    "Guide" => Path.Combine("Xbox", "xbox-Guide.svg"),
                    _ => common
                };
        }
    }

    /// <summary>Which controller family / PlayStation generation is in use, from the connected pads (falling back to the chosen profile).</summary>
    public static (ControllerButtonLabels.Family Family, string PsModel) Detect(string? profileKey, IReadOnlyList<RadialLauncher.Core.Interfaces.ControllerBatteryInfo>? controllers)
    {
        var names = (controllers ?? []).Select(c => c.Name ?? string.Empty).ToList();
        bool Any(params string[] needles) => names.Any(n => needles.Any(x => n.Contains(x, StringComparison.OrdinalIgnoreCase)));

        if (Any("dualsense", "ps5")) return (ControllerButtonLabels.Family.PlayStation, "PS5");
        if (Any("dualshock 3", "ps3", "sixaxis")) return (ControllerButtonLabels.Family.PlayStation, "PS3");
        if (Any("dualshock", "ps4", "playstation", "sony", "wireless controller")) return (ControllerButtonLabels.Family.PlayStation, "PS4");
        if (Any("nintendo", "switch", "joy-con", "joycon", "pro controller")) return (ControllerButtonLabels.Family.Nintendo, string.Empty);
        if (Any("steam deck", "steam controller", "valve", "neptune")) return (ControllerButtonLabels.Family.SteamDeck, string.Empty);
        if (Any("xbox", "x-box", "microsoft")) return (ControllerButtonLabels.Family.Xbox, string.Empty);

        var fromProfile = ControllerButtonLabels.FamilyOf(profileKey);
        var psModel = (profileKey ?? string.Empty).ToUpperInvariant() switch
        {
            var k when k.StartsWith("PS5") => "PS5",
            var k when k.StartsWith("PS3") => "PS3",
            _ => "PS4"
        };
        return (fromProfile, psModel);
    }
}
