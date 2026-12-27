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
        MenuStyleMode.XboxOne, MenuStyleMode.Xbox360, MenuStyleMode.XboxSeriesX, MenuStyleMode.NintendoSwitch, MenuStyleMode.NintendoSwitch2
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
        MenuStyleMode.XboxSeriesX => "Xbox Series X|S",
        MenuStyleMode.Xbox360 => "Xbox 360 (Dashboard)",
        MenuStyleMode.NintendoSwitch => "Nintendo Switch",
        MenuStyleMode.NintendoSwitch2 => "Nintendo Switch 2",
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
        MenuStyleMode.XboxSeriesX => "Xbox Series X|S home: a profile bar and tabs on top, a big featured tile with a Quick Resume row of running games, rows of square tiles below, and a Guide panel that slides in from the left.",
        MenuStyleMode.Xbox360 => "Xbox 360 dashboard (2012): large light lower-case category names across the top and a mosaic of flat green tiles - small ones around a big featured one - that slides sideways, on a grey background.",
        MenuStyleMode.NintendoSwitch => "Switch HOME menu: flat and friendly, a row of square game tiles with a pulsing cyan frame on the focused one and its name above it, round system icons underneath. Basic White and Basic Black.",
        MenuStyleMode.NintendoSwitch2 => "Switch 2 HOME menu: a row of tall game tiles with the focused one framed in cyan and named above it, round coloured system icons underneath and a button bar at the bottom. Light and dark.",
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
        MenuStyleMode.XboxSeriesX => new() { BackgroundTop = "#16241A", BackgroundBottom = "#0E0E0E", Accent = "#107C10", Card = "#2B2B2B", Text = "#FFFFFF", CornerRadiusPx = 4, TileSizePx = 200 },
        MenuStyleMode.Xbox360 => new() { BackgroundTop = "#B4B6B8", BackgroundBottom = "#6E7072", Accent = "#FFFFFF", Card = "#1E9B1E", Text = "#FFFFFF", CornerRadiusPx = 0, TileSizePx = 150 },
        MenuStyleMode.NintendoSwitch => new() { BackgroundTop = "#2D2D2D", BackgroundBottom = "#2D2D2D", Accent = "#00C3E3", Card = "#3C3C3C", Text = "#FFFFFF", CornerRadiusPx = 4, TileSizePx = 200 },
        MenuStyleMode.NintendoSwitch2 => new() { BackgroundTop = "#26303F", BackgroundBottom = "#141A24", Accent = "#00C3E3", Card = "#2E3A4D", Text = "#FFFFFF", CornerRadiusPx = 14, TileSizePx = 200 },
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

    /// <summary>The colour of the tiles that goes with a background: the background's top colour, a little lighter, so the tiles stand out from it.</summary>
    public static string CardFor(string backgroundTop)
    {
        var hex = (backgroundTop ?? string.Empty).Trim().TrimStart('#');
        if (hex.Length != 6 || !int.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var rgb))
            return "#333333";
        int Mix(int c) => (int)Math.Round(c + (255 - c) * 0.09);
        return $"#{Mix((rgb >> 16) & 255):X2}{Mix((rgb >> 8) & 255):X2}{Mix(rgb & 255):X2}";
    }

    public static IReadOnlyList<ConsolePreset> Presets(MenuStyleMode style) => style switch
    {
        MenuStyleMode.PlayStation3 => Ps3Presets,
        MenuStyleMode.PlayStation5 => Ps5Presets,
        MenuStyleMode.XboxSeriesX => XboxXPresets,
        MenuStyleMode.XboxOne => XboxOnePresets,
        MenuStyleMode.PlayStation4 => Ps4Presets,
        MenuStyleMode.Xbox360 => Xbox360Presets,
        MenuStyleMode.NintendoSwitch2 => Switch2Presets,
        MenuStyleMode.NintendoSwitch => SwitchPresets,
        _ => Array.Empty<ConsolePreset>()
    };

    /// <summary>PlayStation 5 backgrounds: the home screen's deep blue and a few calm, dark alternatives (top colour, bottom colour, accent).</summary>
    private static readonly IReadOnlyList<ConsolePreset> Ps5Presets =
    [
        new("PlayStation blue (default)", "#2B3E63", "#0E1830", "#FFFFFF"),
        new("Midnight", "#0B0E1A", "#1B2A4A", "#FFFFFF"),
        new("Deep space", "#1A1033", "#05030F", "#D9C8FF"),
        new("Ocean", "#0F4C75", "#041C32", "#BFE8FF"),
        new("Aurora", "#1D6F5C", "#051F1A", "#C9FFEA"),
        new("Crimson", "#6B1E2E", "#14060B", "#FFD2DA"),
        new("Sunset", "#B4532A", "#2A0F10", "#FFE0C8"),
        new("Violet", "#4B2E83", "#120A29", "#E6D9FF"),
        new("Rose", "#8E5A6B", "#241018", "#FFDCE8"),
        new("Graphite", "#3A3F4B", "#0A0B0E", "#E4E8EF"),
        new("Pure black", "#16181D", "#000000", "#FFFFFF"),
    ];

    /// <summary>Xbox Series X|S backgrounds: the dashboard's black with a green glow, and other glows (top colour, bottom colour, accent = the highlight green or another).</summary>
    /// <summary>Xbox 360 backgrounds: the grey of the dashboard, the green of its blades, and the colours people put on the console (top colour, bottom colour, accent).</summary>
    private static readonly IReadOnlyList<ConsolePreset> Xbox360Presets =
    [
        new("Dashboard grey (default)", "#B4B6B8", "#6E7072", "#FFFFFF"),
        new("Blades green", "#8DC63F", "#2F6E14", "#FFFFFF"),
        new("Silver", "#D6D8DA", "#8A8F94", "#FFFFFF"),
        new("Ocean blue", "#5B9BD5", "#1F4E79", "#FFFFFF"),
        new("Orange", "#F2A33A", "#9A5A10", "#FFFFFF"),
        new("Red", "#D9534F", "#7A1F1B", "#FFFFFF"),
        new("Purple", "#9B7BC8", "#4A2D7A", "#FFFFFF"),
        new("Pink", "#E58BB6", "#8E2F5F", "#FFFFFF"),
        new("Teal", "#4DB6AC", "#1B5E58", "#FFFFFF"),
        new("Graphite", "#6A6E73", "#25282B", "#FFFFFF"),
        new("Black", "#3A3A3A", "#050505", "#FFFFFF"),
    ];

    /// <summary>Switch backgrounds: the two system themes (Basic Black, Basic White) and the colours of the Joy-Con (top colour, bottom colour, accent).</summary>
    private static readonly IReadOnlyList<ConsolePreset> SwitchPresets =
    [
        new("Basic Black (default)", "#2D2D2D", "#2D2D2D", "#00C3E3"),
        new("Basic White", "#EBEBEB", "#EBEBEB", "#007D97"),
        new("Neon red", "#FF3C28", "#B01E10", "#FFFFFF"),
        new("Neon blue", "#0AB9E6", "#0678A0", "#FFFFFF"),
        new("Grey", "#828282", "#4A4A4A", "#FFFFFF"),
        new("Mint", "#2FBF9B", "#0C5C47", "#FFFFFF"),
        new("Sunset", "#F08A4B", "#8E3A12", "#FFFFFF"),
        new("Lavender", "#9B8CE0", "#3F3380", "#FFFFFF"),
        new("Rose", "#E58BB6", "#8E2F5F", "#FFFFFF"),
        new("Graphite", "#4A4D55", "#16171B", "#00C3E3"),
    ];

    /// <summary>Switch 2 backgrounds: the HOME menu's dark and light surfaces and the colour themes (top colour, bottom colour, accent).</summary>
    private static readonly IReadOnlyList<ConsolePreset> Switch2Presets =
    [
        new("Switch 2 (follows Dark / Light)", "#26303F", "#141A24", "#00C3E3"),
        new("Basic black", "#2D2D33", "#101014", "#00C3E3"),
        new("Basic white", "#F2F2F4", "#DCDCE2", "#007D97"),
        new("Joy-Con red", "#E4252F", "#7A0E15", "#FFFFFF"),
        new("Joy-Con blue", "#2D7FE0", "#0F3A78", "#FFFFFF"),
        new("Mint", "#2FBF9B", "#0C5C47", "#FFFFFF"),
        new("Sunset", "#F08A4B", "#8E3A12", "#FFFFFF"),
        new("Lavender", "#9B8CE0", "#3F3380", "#FFFFFF"),
        new("Rose", "#E58BB6", "#8E2F5F", "#FFFFFF"),
        new("Graphite", "#4A4D55", "#16171B", "#00C3E3"),
    ];

    /// <summary>PlayStation 4 backgrounds: the classic deep blue of the dynamic menu, and the themes people chose for it (top colour, bottom colour, accent).</summary>
    private static readonly IReadOnlyList<ConsolePreset> Ps4Presets =
    [
        new("PlayStation blue (default)", "#0F4DB5", "#082C78", "#FFFFFF"),
        new("Dynamic menu", "#0F2A5C", "#003791", "#2D8CFF"),
        new("Midnight", "#0A1230", "#02040C", "#7DB1FF"),
        new("Ocean", "#0D5A8F", "#031E3A", "#BFE8FF"),
        new("Aurora", "#13705E", "#04211C", "#C9FFEA"),
        new("Crimson", "#7A1C2C", "#18060B", "#FFD2DA"),
        new("Sunset", "#B4532A", "#2A0F10", "#FFE0C8"),
        new("Violet", "#4B2E83", "#120A29", "#E6D9FF"),
        new("Gold", "#8A6A12", "#241A04", "#FFE9A8"),
        new("Graphite", "#3A3F4B", "#0A0B0E", "#E4E8EF"),
        new("Pure black", "#0A0A0A", "#000000", "#FFFFFF"),
    ];

    /// <summary>Xbox One backgrounds: the dashboard's dark grey with a green glow, and calm dark alternatives (top colour, bottom colour, accent).</summary>
    private static readonly IReadOnlyList<ConsolePreset> XboxOnePresets =
    [
        new("Xbox One green (default)", "#12281A", "#101010", "#107C10"),
        new("Space", "#17212C", "#05070A", "#5BC236"),
        new("Carbon", "#2A2A2A", "#0C0C0C", "#107C10"),
        new("Midnight blue", "#0F2A48", "#070D16", "#2E9BFF"),
        new("Violet", "#2B1B4D", "#0C0818", "#9A6BFF"),
        new("Crimson", "#4A1318", "#120708", "#E5393F"),
        new("Amber", "#4A3612", "#120D05", "#F5A524"),
        new("Teal", "#0F3C3A", "#061413", "#14B8A6"),
        new("Magenta", "#4A1736", "#120810", "#EC4899"),
        new("Steel", "#2C3642", "#0B0D10", "#7DB1FF"),
        new("Pure black", "#0E0E0E", "#000000", "#107C10"),
    ];

    private static readonly IReadOnlyList<ConsolePreset> XboxXPresets =
    [
        new("Xbox green (default)", "#16241A", "#0E0E0E", "#107C10"),
        new("Bright lime", "#1E3A0C", "#0A0F06", "#9BF00B"),
        new("Carbon", "#262626", "#0A0A0A", "#107C10"),
        new("Ocean", "#10304A", "#080E14", "#0A84FF"),
        new("Royal purple", "#2A1A4A", "#0C0816", "#8E5BFF"),
        new("Crimson", "#4A1218", "#120608", "#E5393F"),
        new("Amber", "#4A3410", "#120D05", "#F5A524"),
        new("Teal", "#0F3A3A", "#061212", "#14B8A6"),
        new("Rose", "#4A1A32", "#12080E", "#EC4899"),
        new("Steel", "#2C3440", "#0B0D10", "#7DB1FF"),
        new("Pure black", "#111111", "#000000", "#107C10"),
    ];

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
