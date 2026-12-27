using Avalonia.Media;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.XboxX;

/// <summary>
/// Design tokens of the Xbox Series X|S theme: black and dark grey, Xbox green with a bright lime for highlights, square-ish tiles (radius 4-8),
/// a white 3 px focus frame with a quick 120 ms grow. Sizes are for the 1920x1080 design base. The shared pages (Store, Store detail, Settings)
/// read the part of this that they need through <see cref="ThemeTokens"/>; the Xbox pages read the rest directly.
/// </summary>
public static class XboxXTokens
{
    public static readonly Color Black = Color.Parse("#0E0E0E");
    public static readonly Color DarkGrey = Color.Parse("#1A1A1A");
    public static readonly Color Surface = Color.Parse("#2B2B2B");
    public static readonly Color SurfaceHover = Color.Parse("#3A3A3A");
    public static readonly Color TextSecondary = Color.Parse("#A0A0A0");
    public static readonly Color Green = Color.Parse("#107C10");
    public static readonly Color BrightGreen = Color.Parse("#9BF00B");
    public static readonly Color Danger = Color.Parse("#D13438");

    public static readonly Color TextPrimary = Colors.White;
    public static readonly Color Accent = Green;
    public static readonly Color SurfaceFocus = SurfaceHover;
    public static readonly Color DangerAccent = Danger;
    public static readonly Color Glow = Color.FromArgb(96, 16, 124, 16);
    public static readonly Color FallbackTop = Color.Parse("#16241A");
    public static readonly Color FallbackBottom = Black;
    public const double CaptionSize = 24;
    public const double PillHeight = 56;
    public const double CircleButton = 56;
    public const double RowY = 150;
    public const double HintsReserve = 96;
    public const double TopBarY = 44;
    public const double CardGap = 24;
    public const double TileDimOpacity = 0.7;
    public const double Appear = 0.25;
    public static readonly TimeSpan Move = TimeSpan.FromMilliseconds(120);
    public static readonly TimeSpan BackdropFade = TimeSpan.FromMilliseconds(400);
    public const double TitleSize = 40;
    public const double BodySize = 24;
    public const double SmallSize = 22;
    public const string FontFamilyName = "Segoe UI, Noto Sans, Inter, Helvetica Neue, sans-serif";

    public const double TileRadius = 6;
    public const double CardRadius = 4;
    public const double FocusOutline = 3;
    public const double FocusScale = 1.05;
    public const double FocusScaleCard = 1.05;
    public const double SafeMarginRatio = 0.05;

    public const double HeroWidth = 1100;
    public const double HeroHeight = 520;
    public const double TileWidth = 280;
    public const double TileHeight = 160;
    public const double TileGap = 20;

    public static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(120);      // focus
    public static readonly TimeSpan Page = TimeSpan.FromMilliseconds(200);       // page transitions
    public static readonly TimeSpan Row = TimeSpan.FromMilliseconds(250);        // vertical row snap, the Guide panel
    public static readonly TimeSpan DialogIn = TimeSpan.FromMilliseconds(150);

    /// <summary>What the shared pages need: the dark, green look with square corners and the Xbox button pictures.</summary>
    public static readonly ThemeTokens Theme = new(
        MenuStyleMode.XboxSeriesX,
        Color.Parse("#16241A"), Black, Color.FromArgb(34, 255, 255, 255), Color.FromArgb(52, 255, 255, 255), TextSecondary,
        Green, Danger, Color.FromArgb(96, 16, 124, 16),
        FontFamilyName,
        TileRadius, CardRadius, 200, 300,
        0.16, FocusOutline, FocusScale, 7, false,
        XboxXController.Button, XboxXController.Name);
}
