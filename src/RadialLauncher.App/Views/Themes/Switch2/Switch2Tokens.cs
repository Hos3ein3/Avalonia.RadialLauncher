using Avalonia;
using Avalonia.Media;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// Design tokens of the Switch 2 theme, in a light and a dark set (the app's Dark / Light setting picks one when a page opens): friendly flat
/// surfaces, large radius (14-20), a cyan focus frame with a glow, rounded modern sans. Sizes are for the 1920x1080 design base. The shared pages
/// (Store, Store detail, Settings) read what they need through <see cref="ThemeTokens"/>; the Switch 2 pages read the rest directly.
/// </summary>
public static class Switch2Tokens
{
    // dark: background #1A1A20, surface #26262E, text white, secondary #A5A5B0; light: background #F2F2F4, surface white, text #1E1E24, secondary #7A7A85
    private static readonly ThemeTokens DarkSet = Make(light: false);
    private static readonly ThemeTokens LightSet = Make(light: true);
    private static ThemeTokens _theme = DarkSet;

    private static ThemeTokens Make(bool light) => new(
        MenuStyleMode.NintendoSwitch2,
        Color.Parse(light ? "#F2F2F4" : "#22222A"), Color.Parse(light ? "#DADAE0" : "#1A1A20"),
        Color.Parse(light ? "#FFFFFF" : "#2E2E38"), Color.Parse(light ? "#E3F8FC" : "#3A3A46"),
        Color.Parse(light ? "#6A6A75" : "#A5A5B0"),
        Color.Parse(light ? "#007D97" : "#00C3E3"), Color.Parse(light ? "#C8102E" : "#FF5A66"), Color.FromArgb(light ? (byte)70 : (byte)90, 0, 195, 227),
        FontFamilyName,
        14, 18, 200, 300,
        0.5, 5, 1.08, 6, true,
        Switch2Controller.Button, Switch2Controller.Name)
    {
        TextPrimary = Color.Parse(light ? "#1E1E24" : "#FFFFFF"),
        Light = light
    };

    /// <summary>Picks the light or the dark set (the Dark / Light setting; "follow the system" asks the app) and makes the shared pages use it.</summary>
    public static void Apply(AppSettings settings)
    {
        _theme = IsLight(settings) ? LightSet : DarkSet;
        Ps5Tokens.Use(_theme);
    }

    /// <summary>
    /// Chooses the theme for a page that is about to be built (its fields read the colours before its constructor runs): the app's live settings,
    /// or the last ones given to <see cref="Apply"/>.
    /// </summary>
    public static bool Prepare()
    {
        if (RadialLauncher.App.Services.HeaderActions.Settings?.Invoke() is { } live)
            Apply(live);
        return true;
    }

    public static bool IsLight(AppSettings settings)
    {
        // a colour preset of the user's own: the ink follows its background; the default colours follow Dark / Light
        var cs = settings.ConsoleStyleFor(MenuStyleMode.NintendoSwitch2);
        if (!cs.SameAs(ConsoleStyles.Default(MenuStyleMode.NintendoSwitch2)) && Color.TryParse(cs.BackgroundTop, out var top))
            return ((0.299 * top.R) + (0.587 * top.G) + (0.114 * top.B)) > 150;
        return Preferred(settings);
    }

    private static bool Preferred(AppSettings settings) => settings.Theme switch
    {
        ThemePreference.Light => true,
        ThemePreference.Dark => false,
        _ => Application.Current?.ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light
    };

    public static ThemeTokens Theme => _theme;
    public static bool Light => _theme.Light;

    public static Color Black => Light ? Color.Parse("#E6E6EC") : Color.Parse("#26262E");
    public static Color DarkGrey => Light ? Color.Parse("#D4D4DC") : Color.Parse("#1A1A20");
    public static Color Surface => _theme.Surface;
    public static Color SurfaceHover => _theme.SurfaceFocus;
    public static Color SurfaceFocus => _theme.SurfaceFocus;
    public static Color TextPrimary => _theme.TextPrimary;
    public static Color TextSecondary => _theme.TextSecondary;
    public static Color Accent => _theme.Accent;
    /// <summary>The cyan of the focus frame: the same vivid cyan on both themes.</summary>
    public static readonly Color Cyan = Color.Parse("#00C3E3");
    public static Color Green => Accent;
    public static Color BrightGreen => Cyan;
    public static Color Danger => _theme.DangerAccent;
    public static Color DangerAccent => _theme.DangerAccent;
    public static Color Glow => _theme.Glow;
    public static Color FallbackTop => _theme.FallbackTop;
    public static Color FallbackBottom => _theme.FallbackBottom;
    /// <summary>White-ish ink over the dark themes, dark ink over the light one: the colour of lines, dividers and hover washes.</summary>
    public static Color Ink(byte alpha) => Light ? Color.FromArgb(alpha, 30, 30, 36) : Color.FromArgb(alpha, 255, 255, 255);

    public const double CaptionSize = 24;
    public const double PillHeight = 56;
    public const double CircleButton = 64;
    public const double RowY = 150;
    public const double HintsReserve = 96;
    public const double TopBarY = 44;
    public const double CardGap = 20;
    public const double TileDimOpacity = 0.7;
    public const double Appear = 0.25;
    public static readonly TimeSpan Move = TimeSpan.FromMilliseconds(140);
    public static readonly TimeSpan BackdropFade = TimeSpan.FromMilliseconds(400);
    public const double TitleSize = 36;
    public const double BodySize = 26;
    public const double SmallSize = 22;
    public const string FontFamilyName = "Nunito, Rubik, Inter, Segoe UI, Noto Sans, Helvetica Neue, sans-serif";

    public const double TileRadius = 14;
    public const double CardRadius = 18;
    public const double FocusOutline = 5;
    public const double FocusScale = 1.08;
    public const double FocusScaleCard = 1.08;
    public const double SafeMarginRatio = 0.05;

    public const double HeroWidth = 832;
    public const double HeroHeight = 416;
    public const double TileWidth = 200;
    public const double TileHeight = 280;
    public const double TileGap = 20;

    public static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(140);      // focus
    public static readonly TimeSpan Page = TimeSpan.FromMilliseconds(250);       // page transitions
    public static readonly TimeSpan Row = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan DialogIn = TimeSpan.FromMilliseconds(180);
}
