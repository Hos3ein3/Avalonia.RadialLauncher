using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace RadialLauncher.App.Controls;

/// <summary>Built-in screen-saver animations drawn in code: starfield, bubbles and a drifting big clock.</summary>
public sealed class ScreenSaverArtControl : Control
{
    private readonly string _kind;
    private readonly DateTime _start = DateTime.UtcNow;
    private bool _running;
    private readonly Random _rnd = new(11);
    private readonly (double X, double Y, double Z, double Speed)[] _stars = new (double, double, double, double)[260];
    private readonly (double X, double Phase, double Size, double Speed, double Hue)[] _bubbles = new (double, double, double, double, double)[34];

    public double ForcedSeconds { get; set; } = -1;     // for tests

    public ScreenSaverArtControl(string kind)
    {
        _kind = kind;
        for (var i = 0; i < _stars.Length; i++)
            _stars[i] = (_rnd.NextDouble() * 2 - 1, _rnd.NextDouble() * 2 - 1, _rnd.NextDouble(), 0.05 + (_rnd.NextDouble() * 0.12));
        for (var i = 0; i < _bubbles.Length; i++)
            _bubbles[i] = (_rnd.NextDouble(), _rnd.NextDouble(), 14 + (_rnd.NextDouble() * 70), 0.02 + (_rnd.NextDouble() * 0.05), _rnd.NextDouble());
        IsHitTestVisible = false;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _running = true;
        Frame(TimeSpan.Zero);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _running = false;
        base.OnDetachedFromVisualTree(e);
    }

    private void Frame(TimeSpan _)
    {
        if (!_running)
            return;
        InvalidateVisual();
        if (TopLevel.GetTopLevel(this) is { } top)
            top.RequestAnimationFrame(Frame);
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 10 || h < 10)
            return;
        ctx.DrawRectangle(new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse(_kind == "bubbles" ? "#0B1F3A" : "#02030A"), 0), new GradientStop(Color.Parse(_kind == "bubbles" ? "#04101F" : "#000000"), 1) }
        }, null, new Rect(0, 0, w, h));

        var t = ForcedSeconds >= 0 ? ForcedSeconds : (DateTime.UtcNow - _start).TotalSeconds;
        switch (_kind)
        {
            case "bubbles": Bubbles(ctx, w, h, t); break;
            case "clock": Clock(ctx, w, h, t); break;
            default: Stars(ctx, w, h, t); break;
        }
    }

    private void Stars(DrawingContext ctx, double w, double h, double t)
    {
        var cx = w / 2;
        var cy = h / 2;
        foreach (var s in _stars)
        {
            var z = (s.Z + (t * s.Speed)) % 1.0;           // 0 far .. 1 close
            var k = 0.15 + (z * z * 2.6);
            var x = cx + (s.X * w * 0.55 * k);
            var y = cy + (s.Y * h * 0.55 * k);
            if (x < -5 || x > w + 5 || y < -5 || y > h + 5)
                continue;
            var r = 0.5 + (z * 2.4);
            var a = (byte)Math.Clamp(40 + (z * 215), 0, 255);
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(a, 235, 240, 255)), null, new Point(x, y), r, r);
        }
    }

    private void Bubbles(DrawingContext ctx, double w, double h, double t)
    {
        foreach (var b in _bubbles)
        {
            var progress = (b.Phase + (t * b.Speed)) % 1.0;
            var y = h * (1.1 - (progress * 1.3));
            var x = (b.X * w) + (Math.Sin((t * 0.4) + (b.Phase * 9)) * 30);
            var hue = (b.Hue * 60) + 190;                    // blues to teals
            var (r, g, bl) = Hsv(hue);
            var radius = b.Size;
            var rg = new RadialGradientBrush
            {
                Center = new RelativePoint(0.35, 0.3, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.35, 0.3, RelativeUnit.Relative),
                RadiusX = RelativeScalar.Parse("80%"),
                RadiusY = RelativeScalar.Parse("80%"),
                GradientStops = { new GradientStop(Color.FromArgb(150, 255, 255, 255), 0), new GradientStop(Color.FromArgb(70, r, g, bl), 0.5), new GradientStop(Color.FromArgb(10, r, g, bl), 1) }
            };
            ctx.DrawEllipse(rg, new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 1), new Point(x, y), radius, radius);
        }
    }

    private void Clock(DrawingContext ctx, double w, double h, double t)
    {
        var now = DateTime.Now;
        var text = now.ToString("HH:mm", CultureInfo.CurrentCulture);
        var size = Math.Min(w * 0.22, h * 0.4);
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.Light), size, new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)));
        var x = (w - ft.Width) / 2 + (Math.Sin(t * 0.07) * w * 0.12);
        var y = (h - ft.Height) / 2 + (Math.Cos(t * 0.05) * h * 0.14);
        ctx.DrawText(ft, new Point(x, y));
        var date = new FormattedText(now.ToString("D", CultureInfo.CurrentCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default), size * 0.18, new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)));
        ctx.DrawText(date, new Point(x + ((ft.Width - date.Width) / 2), y + ft.Height + 6));
    }

    private static (byte R, byte G, byte B) Hsv(double h)
    {
        h = ((h % 360) + 360) % 360;
        var x = 1 - Math.Abs(((h / 60) % 2) - 1);
        var (r, g, b) = (int)(h / 60) switch { 0 => (1.0, x, 0.0), 1 => (x, 1.0, 0.0), 2 => (0.0, 1.0, x), 3 => (0.0, x, 1.0), 4 => (x, 0.0, 1.0), _ => (1.0, 0.0, x) };
        return ((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
    }
}
