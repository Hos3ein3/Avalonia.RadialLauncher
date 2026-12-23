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
        if (info.Style is { } style)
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

        var c = new Point(w / 2, h / 2);
        var u = Math.Min(w, h) / 2.0; // unit radius
        var fade = Loop ? 1.0 : FadeInOut(t);

        using (ctx.PushOpacity(Clamp01(fade * 1.4)))
        {
            switch (_id.ToLowerInvariant())
            {
                case "ps5": Ps5(ctx, w, h, c, u, t); break;
                case "ps4": Ps4(ctx, w, h, c, u, t); break;
                case "ps3": Ps3(ctx, w, h, c, u, t); break;
                case "xboxone": XboxOne(ctx, w, h, c, u, t); break;
                case "xbox360": Xbox360(ctx, w, h, c, u, t); break;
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
        }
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
        Label(ctx, "RadialLauncher", new Point(c.X, c.Y + (u * 0.98)), u * 0.14, Ease(Seg(t, 0.65, 0.9)));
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
        Label(ctx, "PLAY HAS NO LIMITS", new Point(c.X, c.Y + (u * 0.5)), u * 0.08, Ease(Seg(t, 0.55, 0.8)) * 0.8, bold: false);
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
        Label(ctx, "PlayStation 3", new Point(c.X, c.Y - (u * 0.14)), u * 0.16, Ease(Seg(t, 0.3, 0.6)), bold: false);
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
        Label(ctx, "XBOX 360", new Point(c.X, c.Y + (u * 0.82)), u * 0.14, Ease(Seg(t, 0.55, 0.85)), color: Color.Parse("#1E2A1B"));
    }

    private void XboxApp(DrawingContext ctx, Point c, double u, double t)
    {
        var circle = Seg(t, 0.05, 0.5);
        Arc(ctx, c, u * 0.5, -Math.PI / 2, Math.PI * 2 * Ease(circle), P(A(_accent, 1), u * 0.07));
        XMark(ctx, c, u * 0.5, A(_accent, 1), Seg(t, 0.45, 0.85), u * 0.09);
        Glow(ctx, c, u * 1.0, _accent, 0.25 * Ease(Seg(t, 0.5, 0.9)));
        Label(ctx, "Xbox", new Point(c.X, c.Y + (u * 0.88)), u * 0.14, Ease(Seg(t, 0.7, 0.95)));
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
        Label(ctx, "STEAM", new Point(c.X, c.Y + (u * 0.68)), u * 0.16, Ease(Seg(t, 0.25, 0.55)));
        Label(ctx, "Big Picture", new Point(c.X, c.Y + (u * 0.85)), u * 0.075, Ease(Seg(t, 0.4, 0.7)) * 0.7, bold: false);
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
        Label(ctx, "ROCKSTAR GAMES", new Point(c.X, c.Y + (u * 0.88)), u * 0.14, Ease(Seg(t, 0.5, 0.8)));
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
        Label(ctx, "GOG GALAXY", new Point(c.X, c.Y + (u * 0.9)), u * 0.14, Ease(Seg(t, 0.6, 0.9)));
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
        Label(ctx, "EPIC", new Point(c.X, c.Y - (u * 0.05)), u * 0.2, fill);
        Label(ctx, "GAMES", new Point(c.X, c.Y + (u * 0.14)), u * 0.09, fill * 0.8, bold: false);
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
        Label(ctx, "UBISOFT CONNECT", new Point(c.X, c.Y + (u * 0.9)), u * 0.12, Ease(Seg(t, 0.6, 0.9)));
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
        Label(ctx, "EA", new Point(c.X, c.Y + (u * 0.88)), u * 0.14, Ease(Seg(t, 0.5, 0.8)));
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
        Label(ctx, "BATTLE.NET", new Point(c.X, c.Y + (u * 0.88)), u * 0.15, Ease(Seg(t, 0.45, 0.8)));
    }
}
