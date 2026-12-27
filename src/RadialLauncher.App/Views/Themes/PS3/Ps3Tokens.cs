using Avalonia.Media;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Ps3;

/// <summary>
/// Design tokens of the PlayStation 3 theme: deep navy blue, PS4 blue with a lighter blue for highlights, square-ish tiles (radius 4-8),
/// a white 3 px focus frame with a quick 120 ms grow and a soft glow. Sizes are for the 1920x1080 design base. The shared pages (Store, Store detail, Settings)
/// read the part of this that they need through <see cref="ThemeTokens"/>; the PlayStation 3 pages read the rest directly.
/// </summary>
public static class Ps3Tokens
{
    public static readonly Color Black = Color.Parse("#0B0820");
    public static readonly Color DarkGrey = Color.Parse("#070616");
    public static readonly Color Surface = Color.FromArgb(191, 0, 0, 0);       // the translucent black of the XMB panels (75 %)
    public static readonly Color SurfaceHover = Color.FromArgb(70, 255, 255, 255);
    public static readonly Color TextSecondary = Color.Parse("#CFC9E6");
    public static readonly Color Green = Color.Parse("#5B8FD9");
    public static readonly Color BrightGreen = Color.Parse("#BFE3FF");
    public static readonly Color Danger = Color.Parse("#D13438");

    public static readonly Color TextPrimary = Colors.White;
    public static readonly Color Accent = Green;
    public static readonly Color SurfaceFocus = SurfaceHover;
    public static readonly Color DangerAccent = Danger;
    public static readonly Color Glow = Color.FromArgb(120, 191, 227, 255);
    public static readonly Color FallbackTop = Color.Parse("#1A1040");
    public static readonly Color FallbackBottom = Color.Parse("#4B2E83");
    public const double CaptionSize = 24;
    public const double PillHeight = 56;
    public const double CircleButton = 56;
    public const double RowY = 150;
    public const double HintsReserve = 96;
    public const double TopBarY = 44;
    public const double CardGap = 16;
    public const double TileDimOpacity = 0.7;
    public const double Appear = 0.25;
    public static readonly TimeSpan Move = TimeSpan.FromMilliseconds(120);
    public static readonly TimeSpan BackdropFade = TimeSpan.FromMilliseconds(400);
    public const double TitleSize = 40;
    public const double BodySize = 24;
    public const double SmallSize = 22;
    public const string FontFamilyName = "Segoe UI, Noto Sans, Helvetica Neue, sans-serif";

    public const double TileRadius = 2;
    public const double CardRadius = 2;
    public const double FocusOutline = 3;
    public const double FocusScale = 1.05;
    public const double FocusScaleCard = 1.05;
    public const double SafeMarginRatio = 0.05;

    public const double HeroWidth = 832;
    public const double HeroHeight = 416;
    public const double TileWidth = 200;
    public const double TileHeight = 200;
    public const double TileGap = 16;

    public static readonly TimeSpan Quick = TimeSpan.FromMilliseconds(120);      // focus
    public static readonly TimeSpan Page = TimeSpan.FromMilliseconds(200);       // page transitions
    public static readonly TimeSpan Row = TimeSpan.FromMilliseconds(250);        // vertical row snap, the Guide panel
    public static readonly TimeSpan DialogIn = TimeSpan.FromMilliseconds(150);

    /// <summary>What the shared pages need: the XMB look: translucent black panels and soft glow and the PlayStation 3 button pictures.</summary>
    public static readonly ThemeTokens Theme = new(
        MenuStyleMode.PlayStation3,
        Color.Parse("#1A1040"), Black, Color.FromArgb(34, 255, 255, 255), Color.FromArgb(52, 255, 255, 255), TextSecondary,
        Green, Danger, Color.FromArgb(120, 191, 227, 255),
        FontFamilyName,
        TileRadius, CardRadius, 200, 300,
        0.0, FocusOutline, FocusScale, 6, false,
        Ps3Controller.Button, Ps3Controller.Name);
}
