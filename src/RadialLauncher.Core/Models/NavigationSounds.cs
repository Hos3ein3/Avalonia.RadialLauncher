namespace RadialLauncher.Core.Models;

public sealed record NavigationSoundProfile(string Id, string Name, string Description);

/// <summary>The sounds played when moving between icons (hover) and choosing one (click). One profile is chosen per theme.</summary>
public static class NavigationSounds
{
    public const string Off = "off";

    public static IReadOnlyList<NavigationSoundProfile> All { get; } = new List<NavigationSoundProfile>
    {
        new("soft", "Soft beep", "A short, quiet beep (the original sound)."),
        new("tick", "Tick", "A crisp mechanical tick, like a keyboard."),
        new("pop", "Bubble pop", "A rounded pop that rises in pitch."),
        new("bell", "Glass bell", "A light, clear chime."),
        new("blip", "Retro blip", "An 8-bit arcade blip."),
        new("wood", "Wood block", "A warm, dry knock."),
        new("ps", "PlayStation style", "An airy two-note shimmer."),
        new("xbox", "Xbox style", "A low, soft thump with a rising confirm."),
        new(Off, "Silent", "No navigation sound in this theme."),
    };

    public static NavigationSoundProfile Find(string? id) =>
        All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    public static bool IsKnown(string? id) => All.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>What a theme sounds like until the user picks something: consoles and launchers get a matching sound, the other menus the soft beep.</summary>
    public static string DefaultFor(MenuStyleMode style) => style switch
    {
        MenuStyleMode.PlayStation5 or MenuStyleMode.PlayStation4 or MenuStyleMode.PlayStation3 => "ps",
        MenuStyleMode.XboxOne or MenuStyleMode.Xbox360 or MenuStyleMode.XboxApp or MenuStyleMode.XboxSeriesX => "xbox",
        MenuStyleMode.NintendoSwitch2 or MenuStyleMode.NintendoSwitch => "soft",
        _ when ConsoleStyles.IsLauncher(style) => "tick",
        _ => "soft"
    };
}
