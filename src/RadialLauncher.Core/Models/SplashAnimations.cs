namespace RadialLauncher.Core.Models;

/// <summary>An entry of the "Show animation" splash list: one for the app plus one per console / launcher style.</summary>
public sealed record SplashAnimationInfo(string Id, string Name, string Description, MenuStyleMode? Style);

public static class SplashAnimations
{
    public const string AppId = "app";
    public const string ThemeId = "theme";
    /// <summary>"Random": a different animation every time (picked when it is about to play).</summary>
    public const string RandomId = "random";

    /// <summary>One of the animations, chosen at random (never the "theme" / "random" entries themselves).</summary>
    public static string PickRandom() => All[Random.Shared.Next(All.Count)].Id;

    /// <summary>Loading-screen / startup choices: "Theme" first (follows the menu style), then "Random", then every animation.</summary>
    public static IReadOnlyList<SplashAnimationInfo> LoadingChoices =>
        new[]
        {
            new SplashAnimationInfo(ThemeId, "Theme (matches the current menu theme)", "Uses the animation of the console / launcher style that is active, and the RadialLauncher animation for the other menus.", null),
            new SplashAnimationInfo(RandomId, "Random (a different one each time)", "Plays one of the animations at random every time.", null)
        }.Concat(All).ToList();

    /// <summary>The animation that belongs to a theme: a console / launcher's own, or the RadialLauncher one for every other menu.</summary>
    public static SplashAnimationInfo ForStyle(MenuStyleMode style) =>
        All.FirstOrDefault(a => a.Style == style)
        ?? All[0];

    public static SplashAnimationInfo FindLoading(string? id) =>
        LoadingChoices.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)) ?? LoadingChoices[0];

    public static IReadOnlyList<SplashAnimationInfo> All { get; } = new List<SplashAnimationInfo>
    {
        new(AppId, "RadialLauncher (unique)", "Menu items fly out of the centre and lock into the radial ring.", null),
        new("ps5", "PlayStation 5", "Floating light particles and the four symbols glowing in on a deep blue gradient.", MenuStyleMode.PlayStation5),
        new("ps4", "PlayStation 4", "Slow diagonal light streaks over the classic blue background.", MenuStyleMode.PlayStation4),
        new("ps3", "PlayStation 3", "The flowing XMB waves with drifting sparks.", MenuStyleMode.PlayStation3),
        new("xboxone", "Xbox One", "A green light sweep reveals the sphere.", MenuStyleMode.XboxOne),
        new("xboxseries", "Xbox Series X|S", "The green light sweep reveals the sphere (the Series X boot).", MenuStyleMode.XboxSeriesX),
        new("xbox360", "Xbox 360", "Glowing green orbs spin into the four-ring blade orb.", MenuStyleMode.Xbox360),
        new("switch", "Nintendo Switch", "The red and blue Joy-Con click onto the console and a soft flash follows.", MenuStyleMode.NintendoSwitch),
        new("switch2", "Nintendo Switch 2", "A red and a blue Joy-Con slide in from the sides and click together into a cyan glow.", MenuStyleMode.NintendoSwitch2),
        new("xboxapp", "Xbox app", "The green circle is drawn stroke by stroke.", MenuStyleMode.XboxApp),
        new("steam", "Steam Big Picture", "A spinning loading ring with a piston dot.", MenuStyleMode.SteamBigPicture),
        new("rockstar", "Rockstar Games", "A bold yellow star slams in between sliding black bars.", MenuStyleMode.RockstarLauncher),
        new("gog", "GOG Galaxy", "Orbiting dots form a purple galaxy.", MenuStyleMode.GogGalaxy),
        new("epic", "Epic Games", "A shield outline is traced and filled.", MenuStyleMode.EpicGames),
        new("ubisoft", "Ubisoft Connect", "A blue spiral swirl draws itself.", MenuStyleMode.UbisoftConnect),
        new("ea", "EA app", "A rounded badge with diagonal slashes slides in.", MenuStyleMode.EaApp),
        new("battlenet", "Battle.net", "A glowing vortex spins up.", MenuStyleMode.BattleNet)
    };

    public static SplashAnimationInfo Find(string? id) =>
        All.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
}
