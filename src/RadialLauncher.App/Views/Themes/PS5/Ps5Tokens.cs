using Avalonia.Controls;
using Avalonia.Media;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.PS5;

/// <summary>
/// Design tokens of the PlayStation 5 theme (colours, sizes, motion). Every PS5 view reads its numbers from here, so no view carries
/// a magic number. Sizes are for the 1920x1080 design base; <see cref="Ps5HomeWindow"/> scales them to the real screen.
/// The look is an original imitation: no trademarked logos, fonts or sounds.
/// </summary>
internal static class Ps5Tokens
{
    // theme-specific values come from the theme in use (PlayStation 5, Xbox Series X|S ...): see Use
    private static ThemeTokens _current = ThemeTokens.PlayStation5;

    public static ThemeTokens Current => _current;
    public static void Use(ThemeTokens tokens) => _current = tokens;

    public static MenuStyleMode Style => _current.Style;

    // colours
    public static readonly Color Base = Color.Parse("#0A0A0F");
    public static Color FallbackTop => _current.FallbackTop;
    public static Color FallbackBottom => _current.FallbackBottom;
    public static Color Surface => _current.Surface;                // glass, white at 8 %
    public static Color SurfaceFocus => _current.SurfaceFocus;      // white at 12 %
    public static Color TextPrimary => _current.TextPrimary;
    public static Color TextSecondary => _current.TextSecondary;
    public static Color Accent => _current.Accent;
    public static Color DangerAccent => _current.DangerAccent;
    public static Color Glow => _current.Glow;

    // typography (px at 1080p; the body text never goes below 24)
    public const double TitleSize = 52;
    public const double TabSize = 36;
    public const double BodySize = 26;
    public const double CaptionSize = 24;
    public static string FontFamilyName => _current.FontFamilyName;

    // geometry
    public const double SafeMarginRatio = 0.05;       // title-safe area
    public const double TileSize = 176;               // the focused tile
    public const double TileDimScale = 0.62;          // the other tiles are smaller ...
    public const double TileDimOpacity = 0.7;         // ... and dimmer
    public const double TileGap = 22;
    public static double TileRadius => _current.TileRadius;
    public static double CardWidth => _current.CardWidth;
    public static double CardHeight => _current.CardHeight;
    public const double CardGap = 26;
    public static double CardRadius => _current.CardRadius;
    public const double CircleButton = 56;
    public const double PillHeight = 56;
    /// <summary>Corner radius of a pill as a share of its height: 0.5 = fully round (PlayStation), small = square-ish (Xbox).</summary>
    public static double PillRadiusRatio => _current.PillRadiusRatio;
    public static double PillRadius(double height) => height * _current.PillRadiusRatio;
    public static bool RoundIcons => _current.RoundIcons;
    public static double FocusOutline => _current.FocusOutline;
    public static double FocusScaleCard => _current.FocusScaleCard;
    public const double TopBarY = 44;
    public const double RowY = 150;
    public const double HintsReserve = 96;

    // motion
    public static readonly TimeSpan Move = TimeSpan.FromMilliseconds(220);
    public static readonly TimeSpan Backdrop = TimeSpan.FromMilliseconds(400);
    public static readonly TimeSpan Appear = TimeSpan.FromMilliseconds(250);
    public static readonly TimeSpan Close = TimeSpan.FromMilliseconds(120);
}

/// <summary>The numbers that make a theme look like itself; every shared PS5-engine page reads them through <see cref="Ps5Tokens"/>.</summary>
public sealed record ThemeTokens(
    MenuStyleMode Style,
    Color FallbackTop, Color FallbackBottom, Color Surface, Color SurfaceFocus, Color TextSecondary, Color Accent, Color DangerAccent, Color Glow,
    string FontFamilyName,
    double TileRadius, double CardRadius, double CardWidth, double CardHeight,
    double PillRadiusRatio, double FocusOutline, double FocusScaleCard, double HeroSeconds, bool RoundIcons,
    Func<string, double, Control> Glyph, Func<string, string> ButtonName)
{
    /// <summary>The main text colour: white on the dark themes, near-black on the light Switch 2 theme.</summary>
    public Color TextPrimary { get; init; } = Colors.White;
    /// <summary>True for a light theme: the pages draw dark ink and shadows instead of white glass.</summary>
    public bool Light { get; init; }

    public static readonly ThemeTokens PlayStation5 = new(
        MenuStyleMode.PlayStation5,
        Color.Parse("#0B0E1A"), Color.Parse("#1B2A4A"), Color.FromArgb(20, 255, 255, 255), Color.FromArgb(31, 255, 255, 255), Color.Parse("#B3B8C4"),
        Color.Parse("#0070D1"), Color.Parse("#E5393F"), Color.FromArgb(58, 0, 112, 209),
        "Inter, Noto Sans, Segoe UI, Helvetica Neue, sans-serif",
        22, 18, 220, 330, 0.5, 4, 1.06, 6, true, Ps5Controller.Button, Ps5Controller.Name);
}
