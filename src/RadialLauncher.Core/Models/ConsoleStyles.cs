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

    public ConsoleStyleSettings Clone() => (ConsoleStyleSettings)MemberwiseClone();

    public bool SameAs(ConsoleStyleSettings other) =>
        string.Equals(BackgroundTop, other.BackgroundTop, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(BackgroundBottom, other.BackgroundBottom, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Accent, other.Accent, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Card, other.Card, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Text, other.Text, StringComparison.OrdinalIgnoreCase) &&
        CornerRadiusPx == other.CornerRadiusPx &&
        TileSizePx == other.TileSizePx;
}

public static class ConsoleStyles
{
    public static readonly IReadOnlyList<MenuStyleMode> All =
    [
        MenuStyleMode.PlayStation5, MenuStyleMode.PlayStation4, MenuStyleMode.PlayStation3,
        MenuStyleMode.XboxOne, MenuStyleMode.Xbox360
    ];

    public static bool IsConsole(MenuStyleMode style) => All.Contains(style);

    public static string DisplayName(MenuStyleMode style) => style switch
    {
        MenuStyleMode.PlayStation5 => "PlayStation 5",
        MenuStyleMode.PlayStation4 => "PlayStation 4",
        MenuStyleMode.PlayStation3 => "PlayStation 3 (XMB)",
        MenuStyleMode.XboxOne => "Xbox One",
        MenuStyleMode.Xbox360 => "Xbox 360 (Blades)",
        _ => style.ToString()
    };

    public static string Key(MenuStyleMode style) => style.ToString();

    public static string Description(MenuStyleMode style) => style switch
    {
        MenuStyleMode.PlayStation5 => "Dark blue home screen with a row of big rounded tiles; the selected one grows and its name appears below.",
        MenuStyleMode.PlayStation4 => "Classic PS4 blue: a row of wide tiles with a white selection frame.",
        MenuStyleMode.PlayStation3 => "Cross Media Bar: icons across, a vertical list under the selected icon.",
        MenuStyleMode.XboxOne => "Flat tile dashboard in black and Xbox green, tiles in two rows.",
        MenuStyleMode.Xbox360 => "Blades: a white and green strip of tabs with a rounded list panel under it.",
        _ => string.Empty
    };

    /// <summary>The look of the real console, used until the user changes something (and again after "Reset").</summary>
    public static ConsoleStyleSettings Default(MenuStyleMode style) => style switch
    {
        MenuStyleMode.PlayStation5 => new() { BackgroundTop = "#05081F", BackgroundBottom = "#16307A", Accent = "#4DA3FF", Card = "#1B2552", Text = "#FFFFFF", CornerRadiusPx = 22, TileSizePx = 170 },
        MenuStyleMode.PlayStation4 => new() { BackgroundTop = "#00338D", BackgroundBottom = "#001A4D", Accent = "#FFFFFF", Card = "#0B4DB3", Text = "#FFFFFF", CornerRadiusPx = 4, TileSizePx = 180 },
        MenuStyleMode.PlayStation3 => new() { BackgroundTop = "#0B1235", BackgroundBottom = "#3A2B7A", Accent = "#9DB8FF", Card = "#26FFFFFF", Text = "#FFFFFF", CornerRadiusPx = 10, TileSizePx = 96 },
        MenuStyleMode.XboxOne => new() { BackgroundTop = "#161616", BackgroundBottom = "#050505", Accent = "#107C10", Card = "#2B2B2B", Text = "#FFFFFF", CornerRadiusPx = 0, TileSizePx = 190 },
        MenuStyleMode.Xbox360 => new() { BackgroundTop = "#EEF1EC", BackgroundBottom = "#AEBFA7", Accent = "#7AC143", Card = "#FFFFFF", Text = "#1E2A1B", CornerRadiusPx = 14, TileSizePx = 120 },
        _ => new ConsoleStyleSettings()
    };
}
