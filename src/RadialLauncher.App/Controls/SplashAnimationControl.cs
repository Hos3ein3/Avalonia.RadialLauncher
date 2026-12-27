using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>
/// Procedurally drawn startup animations (no image files): one per console / launcher style plus a unique RadialLauncher one.
/// Each animation is a pure function of time (<see cref="Progress"/> 0..1) so it can be previewed, tested and rendered at any size.
/// </summary>
public sealed class SplashAnimationControl : Control
{
    public const double DurationSeconds = 3.6;

    private readonly string _id;
    private readonly Color _bgTop, _bgBottom, _accent, _text;
    private DateTime _start;
    private bool _running;

    /// <summary>0..1 position in the animation. Set it directly to render a single frame (tests, previews).</summary>
    public double Progress { get; set; }

    public bool AutoPlay { get; set; } = true;

    /// <summary>Loading-screen mode: the animation breathes back and forth forever instead of playing once.</summary>
    public bool Loop { get; set; }

    public SplashAnimationControl(string id, AppSettings? settings = null)
    {
        _id = id;
        var info = SplashAnimations.Find(id);
        if (info.Style is MenuStyleMode.NintendoSwitch or MenuStyleMode.NintendoSwitch2)
        {
            // light or dark (Basic White / Basic Black, the Dark / Light setting), exactly as the pages of the theme
            var pal = RadialLauncher.App.Views.ProfilePalette.For(settings ?? new AppSettings(), info.Style.Value);
            (_bgTop, _bgBottom, _accent, _text) = (pal.Top, pal.Bottom, pal.Accent, pal.Text);
        }
        else if (info.Style is { } style)
        {
            var def = ConsoleStyles.Default(style);
            var p = settings?.ConsoleStyleFor(style) ?? def;
            _bgTop = Parse(p.BackgroundTop, Parse(def.BackgroundTop, Colors.Black));
            _bgBottom = Parse(p.BackgroundBottom, Parse(def.BackgroundBottom, Colors.Black));
            _accent = Parse(p.Accent, Parse(def.Accent, Colors.White));
            _text = Parse(p.Text, Parse(def.Text, Colors.White));
        }
        else
        {
            _bgTop = Color.Parse("#10141F");
            _bgBottom = Color.Parse("#05070C");
            _accent = Color.Parse("#4DA3FF");
            _text = Colors.White;
        }

        // The light Xbox 360 background needs dark ink for the orbs to read; everything else is drawn light-on-dark.
        IsHitTestVisible = false;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!AutoPlay)
            return;
        _start = DateTime.UtcNow;
        _running = true;
        Tick(TimeSpan.Zero);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _running = false;
        base.OnDetachedFromVisualTree(e);
    }

    private void Tick(TimeSpan _)
    {
        if (!_running)
            return;
        var elapsed = (DateTime.UtcNow - _start).TotalSeconds;
        if (Loop)
        {
            // build up once, then ping-pong inside the "settled" part so rings keep turning
            var cycle = (elapsed / 2.6) % 2.0;
            var tri = cycle < 1 ? cycle : 2 - cycle;
            Progress = elapsed < 1.6 ? Math.Min(elapsed / 1.6, 1) * 0.75 : 0.55 + (0.35 * tri);
        }
        else
        {
            Progress = Math.Clamp(elapsed / DurationSeconds, 0, 1);
        }

        InvalidateVisual();
        if ((Loop || Progress < 1) && TopLevel.GetTopLevel(this) is { } top)
            top.RequestAnimationFrame(Tick);
    }

    private static Color Parse(string? hex, Color fallback) => hex is not null && Color.TryParse(hex.Trim(), out var c) ? c : fallback;
    private static Color A(Color c, double a) => Color.FromArgb((byte)Math.Clamp(Math.Round(255 * a), 0, 255), c.R, c.G, c.B);
    private static double Clamp01(double v) => Math.Clamp(v, 0, 1);
    private static double Ease(double t) { t = Clamp01(t); return 1 - Math.Pow(1 - t, 3); }
    private static double Seg(double t, double from, double to) => Clamp01((t - from) / (to - from));
    private static double FadeInOut(double t) => Math.Min(Seg(t, 0, 0.12), 1 - Seg(t, 0.88, 1));

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 10 || h < 10)
            return;

        var t = Progress;
        ctx.DrawRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(_bgTop, 0), new GradientStop(_bgBottom, 1) }
        }, null, new Rect(0, 0, w, h));

        var u = Math.Min(w, h) / 2.0; // unit radius
        var c = new Point(w / 2, (h / 2) - (u * 0.1)); // a little above the middle so the name below stays well inside the screen
        var fade = Loop ? 1.0 : FadeInOut(t);

        using (ctx.PushOpacity(Clamp01(fade * 1.4)))
        {
            switch (_id.ToLowerInvariant())
            {
                case "ps5": Ps5(ctx, w, h, c, u, t); break;
                case "ps4": Ps4(ctx, w, h, c, u, t); break;
                case "ps3": Ps3(ctx, w, h, c, u, t); break;
                case "xboxone" or "xboxseries": XboxOne(ctx, w, h, c, u, t); break;
                case "xbox360": Xbox360(ctx, w, h, c, u, t); break;
                case "switch2": Switch2(ctx, w, h, c, u, t); break;
                case "switch": SwitchOne(ctx, w, h, c, u, t); break;
                case "xboxapp": XboxApp(ctx, c, u, t); break;
                case "steam": Steam(ctx, c, u, t); break;
                case "rockstar": Rockstar(ctx, w, h, c, u, t); break;
                case "gog": Gog(ctx, c, u, t); break;
                case "epic": Epic(ctx, c, u, t); break;
                case "ubisoft": Ubisoft(ctx, c, u, t); break;
                case "ea": Ea(ctx, w, h, c, u, t); break;
                case "battlenet": BattleNet(ctx, c, u, t); break;
                default: App(ctx, c, u, t); break;
            }

            if (!Loop)
                Brand(ctx, c, u, t);
        }
    }

    /// <summary>Every animation ends with the app's own name and credit, never the console's or store's name.</summary>
    private void Brand(DrawingContext ctx, Point c, double u, double t)
    {
        var ink = _id.Equals("xbox360", StringComparison.OrdinalIgnoreCase) ? Color.Parse("#1E2A1B") : _text;
        var k = Ease(Seg(t, 0.5, 0.8));
        Label(ctx, "RadialLauncher", new Point(c.X, c.Y + (u * 0.8)), u * 0.14, k, color: ink);
        Label(ctx, "designed & developed by M.H B", new Point(c.X, c.Y + (u * 0.8) + (u * 0.15)), u * 0.058, k * 0.7, bold: false, color: ink);
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    private static Point Polar(Point c, double r, double angle) => new(c.X + (r * Math.Cos(angle)), c.Y + (r * Math.Sin(angle)));

    private static void Glow(DrawingContext ctx, Point c, double r, Color color, double alpha)
    {
        if (alpha <= 0.01)
            return;
        var b = new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
            RadiusX = RelativeScalar.Parse("50%"),
            RadiusY = RelativeScalar.Parse("50%"),
            GradientStops = { new GradientStop(A(color, alpha), 0), new GradientStop(A(color, 0), 1) }
        };
        ctx.DrawEllipse(b, null, c, r, r);
    }

    private static Pen P(Color c, double thickness, bool round = true) =>
        new(new SolidColorBrush(c), thickness, lineCap: round ? PenLineCap.Round : PenLineCap.Flat, lineJoin: PenLineJoin.Round);

    private static void Arc(DrawingContext ctx, Point c, double r, double from, double sweep, Pen pen)
    {
        if (Math.Abs(sweep) < 0.001)
            return;
        sweep = Math.Clamp(sweep, -Math.PI * 2 + 0.001, Math.PI * 2 - 0.001);
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(Polar(c, r, from), false);
            s.ArcTo(Polar(c, r, from + sweep), new Size(r, r), 0, Math.Abs(sweep) > Math.PI, sweep > 0 ? SweepDirection.Clockwise : SweepDirection.CounterClockwise);
            s.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, g);
    }

    private static void Poly(DrawingContext ctx, IBrush? fill, Pen? pen, params Point[] pts)
    {
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(pts[0], fill is not null);
            for (var i = 1; i < pts.Length; i++)
                s.LineTo(pts[i]);
            s.EndFigure(true);
        }
        ctx.DrawGeometry(fill, pen, g);
    }

    private void Label(DrawingContext ctx, string text, Point c, double size, double alpha, bool bold = true, Color? color = null)
    {
        if (alpha <= 0.01)
            return;
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, bold ? FontWeight.Bold : FontWeight.Normal), size,
            new SolidColorBrush(A(color ?? _text, alpha)));
        ctx.DrawText(ft, new Point(c.X - (ft.Width / 2), c.Y - (ft.Height / 2)));
    }

    private static void Sparks(DrawingContext ctx, double w, double h, double t, Color color, int count, double speed, double size)
    {
        for (var i = 0; i < count; i++)
        {
            var seed = (i * 7919) % 1000 / 1000.0;
            var seed2 = (i * 104729) % 1000 / 1000.0;
            var x = ((seed + (t * speed * (0.3 + seed2))) % 1.0) * w;
            var y = h - (((seed2 + (t * speed * 0.6)) % 1.0) * h);
            var a = Math.Sin(((y / h)) * Math.PI) * 0.7;
            ctx.DrawEllipse(new SolidColorBrush(A(color, a)), null, new Point(x, y), size * (0.4 + seed2), size * (0.4 + seed2));
        }
    }

    // ── the unique RadialLauncher animation ──────────────────────────────────


    private void App(DrawingContext ctx, Point c, double u, double t)
    {
        const int n = 8;
        var ringR = u * 0.55;
        var form = Ease(Seg(t, 0.05, 0.55));
        Glow(ctx, c, u * 1.1, _accent, 0.25 * form);
        Arc(ctx, c, ringR, -Math.PI / 2, Math.PI * 2 * Ease(Seg(t, 0.4, 0.8)) , P(A(_accent, 0.6), u * 0.02));
        for (var i = 0; i < n; i++)
        {
            var delay = i * 0.03;
            var k = Ease(Seg(t, 0.05 + delay, 0.5 + delay));
            var ang = (-Math.PI / 2) + (i * 2 * Math.PI / n) + ((1 - k) * 1.6);
            var pos = Polar(c, ringR * k, ang);
            var r = u * 0.085 * (0.4 + (0.6 * k));
            var hue = Color.FromRgb((byte)(80 + (i * 20)), (byte)(150 + ((i % 3) * 30)), 255);
            ctx.DrawEllipse(new SolidColorBrush(A(hue, k)), P(A(Colors.White, 0.7 * k), 2), pos, r, r);
        }

        var pop = Ease(Seg(t, 0.55, 0.8));
        ctx.DrawEllipse(new SolidColorBrush(A(_accent, 0.9 * pop)), null, c, u * 0.16 * pop, u * 0.16 * pop);
    }

    // ── PlayStation ──────────────────────────────────────────────────────────

    private void Symbols(DrawingContext ctx, Point c, double u, double t, double spacing, double alphaScale)
    {
        var s = u * 0.16;
        var cols = new[] { Color.Parse("#7AD1A6"), Color.Parse("#FF7A8A"), Color.Parse("#7AB8FF"), Color.Parse("#F2B2FF") };
        for (var i = 0; i < 4; i++)
        {
            var k = Ease(Seg(t, 0.15 + (i * 0.1), 0.45 + (i * 0.1)));
            var p = new Point(c.X + ((i - 1.5) * spacing), c.Y);
            var pen = P(A(cols[i], k * alphaScale), u * 0.025);
            Glow(ctx, p, s * 2.2, cols[i], 0.25 * k * alphaScale);
            switch (i)
            {
                case 0: Poly(ctx, null, pen, new Point(p.X, p.Y - s), new Point(p.X + (s * 0.95), p.Y + (s * 0.7)), new Point(p.X - (s * 0.95), p.Y + (s * 0.7))); break;
                case 1: ctx.DrawEllipse(null, pen, p, s, s); break;
                case 2: ctx.DrawLine(pen, new Point(p.X - s, p.Y - s), new Point(p.X + s, p.Y + s)); ctx.DrawLine(pen, new Point(p.X + s, p.Y - s), new Point(p.X - s, p.Y + s)); break;
                default: ctx.DrawRectangle(null, pen, new Rect(p.X - s, p.Y - s, s * 2, s * 2)); break;
            }
        }
    }

    private void Ps5(DrawingContext ctx, double w, double h, Point c, double u, double t)
    {
        Sparks(ctx, w, h, t, A(Colors.White, 0.8), 46, 0.5, 2.4);
        Glow(ctx, c, u * 1.2, _accent, 0.3);
        Symbols(ctx, c, u, t, u * 0.42, 1.0);
    }

    private void Ps4(DrawingContext ctx, double w, double h, Point c, double u, double t)
    {
        for (var i = 0; i < 9; i++)
        {
            var x = ((i / 9.0) + (t * 0.25)) % 1.2 * w - (w * 0.1);
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(new Point(x, 0), true);
                s.LineTo(new Point(x + (w * 0.06), 0));
                s.LineTo(new Point(x - (w * 0.2) + (w * 0.06), h));
                s.LineTo(new Point(x - (w * 0.2), h));
                s.EndFigure(true);
            }
            ctx.DrawGeometry(new SolidColorBrush(A(Colors.White, 0.05 + (0.03 * (i % 3)))), null, g);
        }
        Symbols(ctx, c, u, t, u * 0.38, 0.95);
    }

    private void Ps3(DrawingContext ctx, double w, double h, Point c, double u, double t)
    {
        for (var i = 0; i < 3; i++)
        {
            var baseY = h * (0.5 + (i * 0.08));
            var g = new StreamGeometry();
            using (var s = g.Open())
            {
                s.BeginFigure(new Point(0, baseY), true);
                for (double x = 0; x <= w; x += w / 60)
                    s.LineTo(new Point(x, baseY + (Math.Sin((x / w * Math.PI * 2.2) + (i * 1.2) + (t * 6)) * h * (0.05 + (i * 0.015)))));
                s.LineTo(new Point(w, h));
                s.LineTo(new Point(0, h));
                s.EndFigure(true);
            }
            ctx.DrawGeometry(new SolidColorBrush(A(Colors.White, 0.08 + (i * 0.05))), null, g);
        }
        Sparks(ctx, w, h, t, A(_accent, 1), 30, 0.35, 2.0);
        var k = Ease(Seg(t, 0.1, 0.5));
        ctx.DrawLine(P(A(Colors.White, 0.6 * k), 2), new Point(c.X - (u * 0.8 * k), c.Y), new Point(c.X + (u * 0.8 * k), c.Y));
    }

    // ── Xbox ─────────────────────────────────────────────────────────────────

    private void XMark(DrawingContext ctx, Point c, double r, Color color, double progress, double thickness)
    {
        var pen = P(color, thickness);
        var d = r * 0.55;
        var k1 = Seg(progress, 0, 0.5);
        var k2 = Seg(progress, 0.5, 1);
        var a = new Point(c.X - d, c.Y - d);
        var b = new Point(c.X + d, c.Y + d);
        ctx.DrawLine(pen, a, new Point(a.X + ((b.X - a.X) * k1), a.Y + ((b.Y - a.Y) * k1)));
        var a2 = new Point(c.X + d, c.Y - d);
        var b2 = new Point(c.X - d, c.Y + d);
        if (k2 > 0)
            ctx.DrawLine(pen, a2, new Point(a2.X + ((b2.X - a2.X) * k2), a2.Y + ((b2.Y - a2.Y) * k2)));
    }

    private void XboxOne(DrawingContext ctx, double w, double h, Point c, double u, double t)
    {
        var sweep = Ease(Seg(t, 0.05, 0.6));
        var x = (-0.2 + (1.4 * sweep)) * w;
        var g = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
            GradientStops = { new GradientStop(A(_accent, 0), 0), new GradientStop(A(_accent, 0.55), 0.5), new GradientStop(A(_accent, 0), 1) }
        };
        using (ctx.PushTransform(Matrix.CreateTranslation(x - (w * 0.15), 0)))
            ctx.DrawRectangle(g, null, new Rect(0, 0, w * 0.3, h));
        var k = Ease(Seg(t, 0.35, 0.75));
        Glow(ctx, c, u * 0.9, _accent, 0.45 * k);
        ctx.DrawEllipse(new SolidColorBrush(A(Color.Parse("#0E3B0E"), k)), P(A(_accent, k), u * 0.04), c, u * 0.45 * k, u * 0.45 * k);
        XMark(ctx, c, u * 0.45, A(Colors.White, k), Seg(t, 0.55, 0.9), u * 0.06);
    }

    private void Xbox360(DrawingContext ctx, double w, double h, Point c, double u, double t)
    {
        Glow(ctx, c, u * 1.5, _accent, 0.5);
        for (var ring = 0; ring < 4; ring++)
        {
            var r = u * (0.3 + (ring * 0.09));
            var spin = (t * (3.2 + ring)) * (ring % 2 == 0 ? 1 : -1);
            var k = Ease(Seg(t, 0.05 + (ring * 0.06), 0.5));
            Arc(ctx, c, r, spin, Math.PI * 1.1 * k, P(A(ring % 2 == 0 ? Colors.White : _accent, 0.9 * k), u * 0.05));
        }

        var orb = Ease(Seg(t, 0.2, 0.7));
        ctx.DrawEllipse(new RadialGradientBrush
        {
            Center = new RelativePoint(0.4, 0.35, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.4, 0.35, RelativeUnit.Relative),
            RadiusX = RelativeScalar.Parse("70%"),
            RadiusY = RelativeScalar.Parse("70%"),
            GradientStops = { new GradientStop(A(Colors.White, orb), 0), new GradientStop(A(_accent, orb), 0.7), new GradientStop(A(Color.Parse("#2F6B14"), orb), 1) }
        }, null, c, u * 0.2 * orb, u * 0.2 * orb);
    }

    private static double Back(double t)
    {
        t = Clamp01(t);
        const double c1 = 1.70158;
        const double c3 = c1 + 1;
        return 1 + (c3 * Math.Pow(t - 1, 3)) + (c1 * Math.Pow(t - 1, 2));
    }

    private static Color Mix(Color a, Color b, double k) =>
        Color.FromArgb(255, (byte)(a.R + ((b.R - a.R) * Clamp01(k))), (byte)(a.G + ((b.G - a.G) * Clamp01(k))), (byte)(a.B + ((b.B - a.B) * Clamp01(k))));

    private static void Round(DrawingContext ctx, IBrush? fill, Pen? pen, Rect r, double radius) =>
        ctx.DrawRectangle(fill, pen, r, radius, radius);

    /// <summary>A Joy-Con: a rounded body with its stick and four buttons (or the D-pad side), drawn flat.</summary>
    private static void JoyCon(DrawingContext ctx, Rect r, Color color, bool left, double alpha, double u)
    {
        Round(ctx, new SolidColorBrush(A(color, alpha)), null, r, r.Width * 0.38);
        var dark = A(Mix(color, Colors.Black, 0.55), alpha);
        var light = A(Colors.White, alpha * 0.9);
        var stickY = left ? r.Y + (r.Height * 0.26) : r.Y + (r.Height * 0.7);
        var padY = left ? r.Y + (r.Height * 0.68) : r.Y + (r.Height * 0.26);
        var cx = r.X + (r.Width / 2);
        ctx.DrawEllipse(new SolidColorBrush(dark), null, new Point(cx, stickY), r.Width * 0.24, r.Width * 0.24);
        ctx.DrawEllipse(new SolidColorBrush(A(Mix(color, Colors.Black, 0.25), alpha)), null, new Point(cx, stickY), r.Width * 0.15, r.Width * 0.15);
        var d = r.Width * 0.17;
        foreach (var (dx, dy) in new[] { (0.0, -1.0), (0.0, 1.0), (-1.0, 0.0), (1.0, 0.0) })
            ctx.DrawEllipse(new SolidColorBrush(left ? light : dark), null, new Point(cx + (dx * d), padY + (dy * d)), r.Width * 0.065, r.Width * 0.065);
    }

    /// <summary>
    /// Switch: the HOME menu's own flat world. A red and a blue wash flood in from the two edges while the red and the blue Joy-Con fly in and click onto
    /// the console (a short squash, a ring and a soft flash); the screen then lights up with the row of tiles and the cyan frame pulsing round the first one.
    /// </summary>
    private void SwitchOne(DrawingContext ctx, double w, double h, Point c, double u, double t)
    {
        var red = Color.Parse("#FF3C28");
        var blue = Color.Parse("#0AB9E6");
        var cyan = Color.Parse("#00C3E3");
        var slide = Ease(Seg(t, 0.06, 0.5));
        var impact = Seg(t, 0.5, 0.66);
        var bump = Math.Sin(impact * Math.PI);                                  // 0 → 1 → 0 at the click
        var settle = 1 - Ease(Seg(t, 0.62, 0.95));

        // the washes of the two Joy-Con colours cover the whole screen from its edges, and drain away after the click
        var flood = Ease(Seg(t, 0.02, 0.5)) * (0.35 + (0.65 * settle));
        ctx.DrawRectangle(new LinearGradientBrush { StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative), EndPoint = new RelativePoint(0.55, 0.5, RelativeUnit.Relative), GradientStops = { new GradientStop(A(red, 0.7 * flood), 0), new GradientStop(A(red, 0), 1) } }, null, new Rect(0, 0, w, h));
        ctx.DrawRectangle(new LinearGradientBrush { StartPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative), EndPoint = new RelativePoint(0.45, 0.5, RelativeUnit.Relative), GradientStops = { new GradientStop(A(blue, 0.7 * flood), 0), new GradientStop(A(blue, 0), 1) } }, null, new Rect(0, 0, w, h));

        // the console: the screen with a thin dark bezel
        var bodyW = u * 1.55;
        var bodyH = u * 0.88;
        var body = new Rect(c.X - (bodyW / 2), c.Y - (bodyH / 2), bodyW, bodyH);
        var appear = Ease(Seg(t, 0.04, 0.3));
        var shadow = (0.299 * _bgTop.R) + (0.587 * _bgTop.G) + (0.114 * _bgTop.B) > 150 ? 0.08 : 0.28;          // a soft shadow under the console, lighter on the light theme
        Glow(ctx, c, u * 1.5, Colors.Black, shadow * appear);
        Round(ctx, new SolidColorBrush(A(Color.Parse("#26262B"), appear)), null, body, u * 0.06);
        var screen = new Rect(body.X + (u * 0.05), body.Y + (u * 0.05), bodyW - (u * 0.1), bodyH - (u * 0.1));
        var on = Ease(Seg(t, 0.58, 0.74));
        Round(ctx, new SolidColorBrush(A(Mix(Color.Parse("#0E0E12"), _bgTop, on), appear)), null, screen, u * 0.025);

        // the Joy-Cons fly in from beyond the screen edges and click on to the sides (they overshoot a little and settle)
        var far = (1 - Back(slide)) * w * 0.6;
        var jw = u * 0.26;
        var jh = bodyH * 1.02;
        var squash = 1 + (bump * 0.025);
        JoyCon(ctx, new Rect(body.X - jw + (u * 0.012) - far, body.Y - (jh * (squash - 1) / 2) + ((bodyH - jh) / 2), jw, jh * squash), red, true, Clamp01(slide * 1.6), u);
        JoyCon(ctx, new Rect(body.Right - (u * 0.012) + far, body.Y - (jh * (squash - 1) / 2) + ((bodyH - jh) / 2), jw, jh * squash), blue, false, Clamp01(slide * 1.6), u);

        // the click: a ring leaves the console and a soft white flash goes over the screen
        if (impact > 0 && impact < 1)
        {
            var rr = u * (0.8 + (1.2 * impact));
            ctx.DrawEllipse(null, P(A(Colors.White, 0.8 * (1 - impact)), u * 0.03), c, rr, rr * 0.62);
            ctx.DrawRectangle(new SolidColorBrush(A(Colors.White, 0.22 * bump)), null, new Rect(0, 0, w, h));
        }

        // the HOME menu on the lit screen: a row of tiles with the pulsing cyan frame on the first, the round icons under them
        if (on > 0.02)
        {
            var tileS = screen.Height * 0.36;
            var gap = tileS * 0.16;
            var x0 = screen.X + (screen.Width * 0.08);
            var y0 = screen.Y + (screen.Height * 0.2);
            var tileColor = Mix(_bgTop, _text, 0.1);
            for (var i = 0; i < 4; i++)
            {
                var pop = Ease(Seg(t, 0.62 + (i * 0.03), 0.8 + (i * 0.03)));
                var r = new Rect(x0 + (i * (tileS + gap)), y0 + ((1 - pop) * tileS * 0.3), tileS, tileS);
                Round(ctx, new SolidColorBrush(A(i == 0 ? Mix(red, Colors.White, 0.25) : tileColor, pop * on)), null, r, 3);
                if (i == 0)
                {
                    var beat = 0.5 + (0.5 * Math.Sin(t * Math.PI * 10));            // the cursor frame pulses (thickness 4 ↔ 6)
                    Round(ctx, null, P(A(cyan, pop), (u * 0.016) + (beat * u * 0.008), false), r.Inflate(u * 0.014), 4);
                }
            }

            var dockY = y0 + tileS + (screen.Height * 0.2);
            var colors = new[] { Color.Parse("#E4000F"), Color.Parse("#FF8A00"), Color.Parse("#1FB45A"), Color.Parse("#2D6BFF") };
            for (var i = 0; i < colors.Length; i++)
            {
                var pop = Ease(Seg(t, 0.72 + (i * 0.03), 0.9 + (i * 0.02)));
                ctx.DrawEllipse(new SolidColorBrush(A(Mix(colors[i], _bgTop, 0.35), pop * on)), null, new Point(x0 + (tileS / 2) + (i * (tileS + gap)), dockY + ((1 - pop) * tileS * 0.3)), tileS * 0.23, tileS * 0.23);
            }
        }
    }

    /// <summary>
    /// Switch 2: red and cyan light beams cross the whole screen, the thin-bezel console glides to the middle and a sheen runs over it while the two
    /// Joy-Con snap on magnetically (a quick overshoot); a ring of cyan light opens round it and a big, glowing "2" builds in the middle of the screen.
    /// </summary>
    private void Switch2(DrawingContext ctx, double w, double h, Point c, double u, double t)
    {
        var red = Color.Parse("#E60012");
        var cyan = Color.Parse("#00C3E3");
        var blue = Color.Parse("#1E7BFF");
        var enter = Ease(Seg(t, 0.02, 0.36));
        var snap = Back(Seg(t, 0.26, 0.58));
        var impact = Seg(t, 0.52, 0.7);
        var bump = Math.Sin(impact * Math.PI);
        var reveal = Ease(Seg(t, 0.55, 0.85));

        // two big diagonal beams (red, cyan) sliding across the whole screen
        var beamA = (-0.5 + (1.6 * Ease(Seg(t, 0.0, 0.7)))) * w;
        var beamB = (1.3 - (1.6 * Ease(Seg(t, 0.05, 0.75)))) * w;
        var slant = h * 0.55;
        double drawn = 0.5 * (1 - Seg(t, 0.7, 1));
        Poly(ctx, new SolidColorBrush(A(red, 0.30 * drawn + 0.05)), null, new Point(beamA, 0), new Point(beamA + (w * 0.18), 0), new Point(beamA + (w * 0.18) - slant, h), new Point(beamA - slant, h));
        Poly(ctx, new SolidColorBrush(A(cyan, 0.30 * drawn + 0.05)), null, new Point(beamB, 0), new Point(beamB + (w * 0.14), 0), new Point(beamB + (w * 0.14) - slant, h), new Point(beamB - slant, h));
        Glow(ctx, c, u * 1.9, cyan, 0.22 * reveal);

        // the console (thin bezel, big radius) and its Joy-Con
        var bodyW = u * 1.62;
        var bodyH = u * 0.9;
        var cy = c.Y + ((1 - enter) * u * 0.5);
        var body = new Rect(c.X - (bodyW / 2), cy - (bodyH / 2), bodyW, bodyH);
        var shade = (0.299 * _bgTop.R) + (0.587 * _bgTop.G) + (0.114 * _bgTop.B) > 150 ? 0.1 : 0.3;
        Glow(ctx, new Point(c.X, cy + (u * 0.05)), u * 1.5, Colors.Black, shade * enter);
        Round(ctx, new SolidColorBrush(A(Color.Parse("#1D1D22"), enter)), null, body, u * 0.1);
        var screen = new Rect(body.X + (u * 0.035), body.Y + (u * 0.035), bodyW - (u * 0.07), bodyH - (u * 0.07));
        var lit = Mix(Mix(Color.Parse("#0C0C10"), blue, 0.5 * reveal), cyan, 0.35 * reveal);
        Round(ctx, new SolidColorBrush(A(Mix(Color.Parse("#0C0C10"), Color.Parse("#0B2A3A"), reveal), enter)), null, screen, u * 0.07);
        using (ctx.PushClip(new RoundedRect(screen, u * 0.07)))
        {
            // a sheen band runs over the screen
            var sx = screen.X + ((screen.Width + (u * 0.6)) * Seg(t, 0.4, 0.95)) - (u * 0.3);
            ctx.DrawRectangle(new LinearGradientBrush { StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative), GradientStops = { new GradientStop(A(lit, 0), 0), new GradientStop(A(lit, 0.45 * reveal), 0.5), new GradientStop(A(lit, 0), 1) } }, null, new Rect(sx - (u * 0.3), screen.Y, u * 0.6, screen.Height));

            // the big "2": it scales in and glows (cyan fading to blue), with a short pop at the click
            var two = Ease(Seg(t, 0.6, 0.82));
            if (two > 0.02)
            {
                var size = u * 0.72 * (0.75 + (0.25 * two)) * (1 + (0.05 * bump));
                Glow(ctx, new Point(c.X, cy), u * 0.9, cyan, 0.5 * two);
                var ft = new FormattedText("2", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Black), size,
                    new LinearGradientBrush { StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(A(cyan, two), 0), new GradientStop(A(blue, two), 1) } });
                ctx.DrawText(ft, new Point(c.X - (ft.Width / 2), cy - (ft.Height / 2)));
            }
        }

        // the Joy-Con snap on from both sides, magnetically
        var jw = u * 0.28;
        var jh = bodyH * 1.0;
        var far = (1 - snap) * w * 0.5;
        var a = Clamp01(Ease(Seg(t, 0.12, 0.4)) * 1.6);
        JoyCon(ctx, new Rect(body.X - jw + (u * 0.02) - far, cy - (jh / 2), jw, jh), red, true, a, u);
        JoyCon(ctx, new Rect(body.Right - (u * 0.02) + far, cy - (jh / 2), jw, jh), Color.Parse("#00A5E0"), false, a, u);

        // the ring of light that opens at the click
        if (impact > 0 && impact < 1)
        {
            var r1 = u * (0.9 + (1.3 * impact));
            ctx.DrawEllipse(null, P(A(cyan, 0.85 * (1 - impact)), u * 0.035), new Point(c.X, cy), r1, r1 * 0.58);
            var r2 = u * (0.7 + (1.0 * impact));
            ctx.DrawEllipse(null, P(A(red, 0.6 * (1 - impact)), u * 0.02), new Point(c.X, cy), r2, r2 * 0.58);
        }
    }

    private void XboxApp(DrawingContext ctx, Point c, double u, double t)
    {
        var circle = Seg(t, 0.05, 0.5);
        Arc(ctx, c, u * 0.5, -Math.PI / 2, Math.PI * 2 * Ease(circle), P(A(_accent, 1), u * 0.07));
        XMark(ctx, c, u * 0.5, A(_accent, 1), Seg(t, 0.45, 0.85), u * 0.09);
        Glow(ctx, c, u * 1.0, _accent, 0.25 * Ease(Seg(t, 0.5, 0.9)));
    }

    // ── other launchers ──────────────────────────────────────────────────────

    private void Steam(DrawingContext ctx, Point c, double u, double t)
    {
        var rot = t * Math.PI * 6;
        Arc(ctx, c, u * 0.42, rot, Math.PI * 1.4, P(A(_accent, 1), u * 0.07));
        Arc(ctx, c, u * 0.28, -rot * 1.3, Math.PI * 1.1, P(A(Colors.White, 0.7), u * 0.04));
        var orbit = Polar(c, u * 0.42, rot * 0.5);
        Glow(ctx, orbit, u * 0.2, _accent, 0.6);
        ctx.DrawEllipse(new SolidColorBrush(A(_text, 1)), null, orbit, u * 0.05, u * 0.05);
    }

    private void Rockstar(DrawingContext ctx, double w, double h, Point c, double u, double t)
    {
        var bars = Ease(Seg(t, 0, 0.35));
        ctx.DrawRectangle(Brushes.Black, null, new Rect(0, 0, w, h * 0.5 * (1 - bars) * 0.0 + (h * 0.12 * bars)));
        ctx.DrawRectangle(Brushes.Black, null, new Rect(0, h - (h * 0.12 * bars), w, h * 0.12 * bars));

        var slam = Ease(Seg(t, 0.2, 0.5));
        var scale = 1.6 - (0.6 * slam);
        var star = new List<Point>();
        for (var i = 0; i < 10; i++)
            star.Add(Polar(c, (i % 2 == 0 ? u * 0.5 : u * 0.21) * scale, (-Math.PI / 2) + (i * Math.PI / 5)));
        using (ctx.PushOpacity(slam))
        {
            Poly(ctx, new SolidColorBrush(_accent), P(Color.Parse("#7A5400"), u * 0.02), star.ToArray());
            ctx.DrawEllipse(null, P(A(Colors.White, 0.5 * slam), u * 0.01), c, u * 0.74 * scale * 0.7, u * 0.74 * scale * 0.7);
        }
    }

    private void Gog(DrawingContext ctx, Point c, double u, double t)
    {
        Glow(ctx, c, u * 1.3, _accent, 0.3);
        for (var ring = 0; ring < 3; ring++)
        {
            var r = u * (0.25 + (ring * 0.2));
            ctx.DrawEllipse(null, P(A(_accent, 0.25), 1.5), c, r, r);
            for (var d = 0; d < 4 + (ring * 2); d++)
            {
                var k = Ease(Seg(t, 0.05 + (ring * 0.08), 0.55));
                var ang = (d * 2 * Math.PI / (4 + (ring * 2))) + (t * (2.2 - (ring * 0.5))) + ring;
                var p = Polar(c, r * k, ang);
                ctx.DrawEllipse(new SolidColorBrush(A(ring == 1 ? Colors.White : _accent, k)), null, p, u * 0.035, u * 0.035);
            }
        }
        var core = Ease(Seg(t, 0.3, 0.7));
        ctx.DrawEllipse(new SolidColorBrush(A(Colors.White, core)), null, c, u * 0.06 * core, u * 0.06 * core);
    }

    private void Epic(DrawingContext ctx, Point c, double u, double t)
    {
        var wd = u * 0.62;
        var ht = u * 0.78;
        var pts = new[]
        {
            new Point(c.X - (wd / 2), c.Y - (ht / 2)), new Point(c.X + (wd / 2), c.Y - (ht / 2)),
            new Point(c.X + (wd / 2), c.Y + (ht * 0.18)), new Point(c.X, c.Y + (ht / 2)), new Point(c.X - (wd / 2), c.Y + (ht * 0.18))
        };
        var trace = Seg(t, 0.05, 0.6) * pts.Length;
        var pen = P(A(_text, 1), u * 0.035);
        for (var i = 0; i < pts.Length; i++)
        {
            var k = Clamp01(trace - i);
            if (k <= 0) break;
            var a = pts[i];
            var b = pts[(i + 1) % pts.Length];
            ctx.DrawLine(pen, a, new Point(a.X + ((b.X - a.X) * k), a.Y + ((b.Y - a.Y) * k)));
        }
        var fill = Ease(Seg(t, 0.55, 0.85));
        using (ctx.PushOpacity(fill))
            Poly(ctx, new SolidColorBrush(A(Color.Parse("#2A2A32"), 1)), pen, pts);
    }

    private void Ubisoft(DrawingContext ctx, Point c, double u, double t)
    {
        var turns = Ease(Seg(t, 0.05, 0.75));
        var prev = c;
        for (var i = 1; i <= 120; i++)
        {
            var f = i / 120.0;
            if (f > turns) break;
            var ang = f * Math.PI * 4.4;
            var p = Polar(c, u * (0.08 + (0.46 * f)), ang - (Math.PI / 2));
            ctx.DrawLine(P(A(_accent, 0.35 + (0.65 * f)), u * (0.01 + (0.045 * f))), prev, p);
            prev = p;
        }
        Glow(ctx, prev, u * 0.25, _accent, 0.5 * turns);
    }

    private void Ea(DrawingContext ctx, double w, double h, Point c, double u, double t)
    {
        var slide = Ease(Seg(t, 0.05, 0.5));
        var r = u * 0.5;
        var rect = new Rect(c.X - r - ((1 - slide) * w * 0.5), c.Y - r, r * 2, r * 2);
        ctx.DrawRectangle(new SolidColorBrush(A(Colors.White, slide)), null, rect, u * 0.2, u * 0.2);
        var cy = rect.Center;
        var pen = P(Color.Parse("#111111"), u * 0.07, false);
        for (var i = -1; i <= 1; i++)
        {
            var y = cy.Y + (i * u * 0.17);
            ctx.DrawLine(pen, new Point(cy.X - (u * 0.3), y + (u * 0.1)), new Point(cy.X + (u * 0.3), y - (u * 0.1)));
        }
        Glow(ctx, c, u * 1.2, _accent, 0.2 * slide);
    }

    private void BattleNet(DrawingContext ctx, Point c, double u, double t)
    {
        Glow(ctx, c, u * 1.2, _accent, 0.35);
        var k = Ease(Seg(t, 0.05, 0.6));
        for (var i = 0; i < 5; i++)
        {
            var start = (t * 7) + (i * Math.PI * 2 / 5);
            Arc(ctx, c, u * (0.15 + (0.07 * i)) * k + 1, start, Math.PI * (0.9 - (i * 0.08)) , P(A(i % 2 == 0 ? _accent : Colors.White, 0.9), u * 0.035));
        }
    }
}
