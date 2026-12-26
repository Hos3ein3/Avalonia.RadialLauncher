namespace RadialLauncher.Core.Models;

/// <summary>Colours and sizes of one console-style menu (PlayStation 5 / 4 / 3, Xbox One / 360). Colours are #RRGGBB or #AARRGGBB.</summary>
public sealed class ConsoleStyleSettings
{
    public string BackgroundTop { get; set; } = "#000000";
    public string BackgroundBottom { get; set; } = "#000000";
    public string Accent { get; set; } = "#FFFFFF";
    public string Card { get; set; } = "#333333";
    public string Text { get; set; } = "#FFFFFF";
    public int CornerRadiusPx { get; set; } = 12;
    public int TileSizePx { get; set; } = 150;
    /// <summary>Video played full screen at startup while this theme is the menu style (empty = none).</summary>
    public string StartupVideoPath { get; set; } = string.Empty;
    /// <summary>Sound looped while this theme's menu is open (empty = none).</summary>
    public string BackgroundSoundPath { get; set; } = string.Empty;

    public ConsoleStyleSettings Clone() => (ConsoleStyleSettings)MemberwiseClone();

    public bool SameAs(ConsoleStyleSettings other) =>
        string.Equals(BackgroundTop, other.BackgroundTop, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(BackgroundBottom, other.BackgroundBottom, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Accent, other.Accent, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Card, other.Card, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Text, other.Text, StringComparison.OrdinalIgnoreCase) &&
        CornerRadiusPx == other.CornerRadiusPx &&
        TileSizePx == other.TileSizePx &&
        string.Equals(StartupVideoPath ?? string.Empty, other.StartupVideoPath ?? string.Empty, StringComparison.Ordinal) &&
        string.Equals(BackgroundSoundPath ?? string.Empty, other.BackgroundSoundPath ?? string.Empty, StringComparison.Ordinal);
}

/// <summary>Menu styles that imitate a games console dashboard or a game-store launcher.</summary>
public static class ConsoleStyles
{
    public static readonly IReadOnlyList<MenuStyleMode> Consoles =
    [
        MenuStyleMode.PlayStation5, MenuStyleMode.PlayStation4, MenuStyleMode.PlayStation3,
        MenuStyleMode.XboxOne, MenuStyleMode.Xbox360
    ];

    public static readonly IReadOnlyList<MenuStyleMode> Launchers =
    [
        MenuStyleMode.XboxApp, MenuStyleMode.SteamBigPicture, MenuStyleMode.RockstarLauncher, MenuStyleMode.GogGalaxy,
        MenuStyleMode.EpicGames, MenuStyleMode.UbisoftConnect, MenuStyleMode.EaApp, MenuStyleMode.BattleNet
    ];

    public static readonly IReadOnlyList<MenuStyleMode> All = Consoles.Concat(Launchers).ToList();

    public static bool IsConsole(MenuStyleMode style) => All.Contains(style);
    public static bool IsLauncher(MenuStyleMode style) => Launchers.Contains(style);

    public static string DisplayName(MenuStyleMode style) => style switch
    {
        MenuStyleMode.PlayStation5 => "PlayStation 5",
        MenuStyleMode.PlayStation4 => "PlayStation 4",
        MenuStyleMode.PlayStation3 => "PlayStation 3 (XMB)",
        MenuStyleMode.XboxOne => "Xbox One",
        MenuStyleMode.Xbox360 => "Xbox 360 (Dashboard)",
        MenuStyleMode.XboxApp => "Xbox app (Windows)",
        MenuStyleMode.SteamBigPicture => "Steam Big Picture",
        MenuStyleMode.RockstarLauncher => "Rockstar Games Launcher",
        MenuStyleMode.GogGalaxy => "GOG Galaxy",
        MenuStyleMode.EpicGames => "Epic Games Launcher",
        MenuStyleMode.UbisoftConnect => "Ubisoft Connect",
        MenuStyleMode.EaApp => "EA app",
        MenuStyleMode.BattleNet => "Battle.net (Blizzard)",
        _ => style.ToString()
    };

    public static string Key(MenuStyleMode style) => style.ToString();

    public static string Description(MenuStyleMode style) => style switch
    {
        MenuStyleMode.PlayStation5 => "PS5 home: small rounded tiles in a row at the top with the focused one enlarged, a big headline underneath and wide cards of the focused folder along the bottom.",
        MenuStyleMode.PlayStation4 => "PS4 home: blue background with soft swooshes, a status bar on top, a row of square tiles with a white frame on the focused one, its name beside it and the folder contents in a second row.",
        MenuStyleMode.PlayStation3 => "Cross Media Bar: category icons across the screen with the focused one enlarged and named, a vertical list through it, silky wave background. Pick a colour preset (blue, green, purple, red ...).",
        MenuStyleMode.XboxOne => "Xbox One home: dark space background, round buttons centred at the top, a row of tiles with a big green-framed focused tile and wide cards of its contents below.",
        MenuStyleMode.Xbox360 => "Xbox 360 dashboard (2012): large light lower-case category names across the top and a mosaic of flat green tiles - small ones around a big featured one - that slides sideways, on a grey background.",
        MenuStyleMode.XboxApp => "Xbox app for Windows: dark, green accent, a navigation sidebar and a grid of game posters.",
        MenuStyleMode.SteamBigPicture => "Big Picture mode: blue-grey, tabs along the top and a row of big capsules that glow when focused.",
        MenuStyleMode.RockstarLauncher => "Rockstar launcher: black with Rockstar yellow, uppercase tabs, tall game posters and a big yellow PLAY button.",
        MenuStyleMode.GogGalaxy => "GOG Galaxy: dark with purple accent, a game list on the left and a large detail view with a Play button.",
        MenuStyleMode.EpicGames => "Epic Games Launcher: near-black with Epic blue, a labelled sidebar, a wide featured banner on top and the apps as portrait posters in rows underneath.",
        MenuStyleMode.UbisoftConnect => "Ubisoft Connect: deep navy with Ubisoft blue, top navigation and a wall of wide game cards that scrolls down.",
        MenuStyleMode.EaApp => "EA app: charcoal with EA red, a slim sidebar and a large featured card with a Play button.",
        MenuStyleMode.BattleNet => "Battle.net: slate with Blizzard blue, tabs on top and one picture across the whole screen with a big Play button and the apps lying over its bottom edge.",
        _ => string.Empty
    };

    /// <summary>The look of the real product, used until the user changes something (and again after "Reset").</summary>
    public static ConsoleStyleSettings Default(MenuStyleMode style) => style switch
    {
        MenuStyleMode.PlayStation5 => new() { BackgroundTop = "#2B3E63", BackgroundBottom = "#0E1830", Accent = "#FFFFFF", Card = "#3C4F73", Text = "#FFFFFF", CornerRadiusPx = 14, TileSizePx = 170 },
        MenuStyleMode.PlayStation4 => new() { BackgroundTop = "#0F4DB5", BackgroundBottom = "#082C78", Accent = "#FFFFFF", Card = "#1456B8", Text = "#FFFFFF", CornerRadiusPx = 0, TileSizePx = 180 },
        MenuStyleMode.PlayStation3 => new() { BackgroundTop = "#4F98A4", BackgroundBottom = "#0E1750", Accent = "#BFE3FF", Card = "#33FFFFFF", Text = "#FFFFFF", CornerRadiusPx = 10, TileSizePx = 96 },
        MenuStyleMode.XboxOne => new() { BackgroundTop = "#17212C", BackgroundBottom = "#05070A", Accent = "#5BC236", Card = "#2A3541", Text = "#FFFFFF", CornerRadiusPx = 0, TileSizePx = 190 },
        MenuStyleMode.Xbox360 => new() { BackgroundTop = "#B4B6B8", BackgroundBottom = "#6E7072", Accent = "#FFFFFF", Card = "#1E9B1E", Text = "#FFFFFF", CornerRadiusPx = 0, TileSizePx = 150 },
        MenuStyleMode.XboxApp => new() { BackgroundTop = "#151515", BackgroundBottom = "#0B0B0B", Accent = "#107C10", Card = "#262626", Text = "#FFFFFF", CornerRadiusPx = 8, TileSizePx = 150 },
        MenuStyleMode.SteamBigPicture => new() { BackgroundTop = "#2A475E", BackgroundBottom = "#0E141B", Accent = "#66C0F4", Card = "#16202D", Text = "#E6EEF4", CornerRadiusPx = 3, TileSizePx = 210 },
        MenuStyleMode.RockstarLauncher => new() { BackgroundTop = "#111111", BackgroundBottom = "#000000", Accent = "#FCAF17", Card = "#1C1C1C", Text = "#FFFFFF", CornerRadiusPx = 0, TileSizePx = 230 },
        MenuStyleMode.GogGalaxy => new() { BackgroundTop = "#26262D", BackgroundBottom = "#17171C", Accent = "#A15CE6", Card = "#2F2F38", Text = "#F0F0F5", CornerRadiusPx = 6, TileSizePx = 130 },
        MenuStyleMode.EpicGames => new() { BackgroundTop = "#17171B", BackgroundBottom = "#0D0D10", Accent = "#0078F2", Card = "#25252B", Text = "#FFFFFF", CornerRadiusPx = 6, TileSizePx = 150 },
        MenuStyleMode.UbisoftConnect => new() { BackgroundTop = "#0F2142", BackgroundBottom = "#060D1C", Accent = "#0070FF", Card = "#16294A", Text = "#FFFFFF", CornerRadiusPx = 6, TileSizePx = 200 },
        MenuStyleMode.EaApp => new() { BackgroundTop = "#232323", BackgroundBottom = "#101010", Accent = "#FF4747", Card = "#2E2E2E", Text = "#FFFFFF", CornerRadiusPx = 12, TileSizePx = 130 },
        MenuStyleMode.BattleNet => new() { BackgroundTop = "#1B2029", BackgroundBottom = "#0A0C10", Accent = "#00AEFF", Card = "#222833", Text = "#E6EEF5", CornerRadiusPx = 3, TileSizePx = 130 },
        _ => new ConsoleStyleSettings()
    };

    /// <summary>Colour presets offered next to a style's own colours (the PS3 XMB came in many background colours).</summary>
    public sealed record ConsolePreset(string Name, string BackgroundTop, string BackgroundBottom, string Accent);

    public static IReadOnlyList<ConsolePreset> Presets(MenuStyleMode style) => style == MenuStyleMode.PlayStation3
        ? Ps3Presets
        : Array.Empty<ConsolePreset>();

    private static readonly IReadOnlyList<ConsolePreset> Ps3Presets =
    [
        new("Teal blue (default)", "#4F98A4", "#0E1750", "#BFE3FF"),
        new("Classic blue", "#2F6FD0", "#07123F", "#CFE2FF"),
        new("Green", "#4FB07A", "#0A3B22", "#D2FFE3"),
        new("Purple", "#8F63D6", "#1E0C52", "#E4D2FF"),
        new("Red", "#D05A5A", "#3E0A0F", "#FFD6D6"),
        new("Orange", "#E69445", "#4D1C06", "#FFE3C4"),
        new("Pink", "#E27DB4", "#4D1033", "#FFD6EC"),
        new("Gold", "#D8B552", "#3A2A06", "#FFF0C2"),
        new("Silver", "#9AA6B2", "#1B222B", "#EEF3F8"),
        new("Black", "#454A52", "#040506", "#D8DEE6"),
    ];
}
