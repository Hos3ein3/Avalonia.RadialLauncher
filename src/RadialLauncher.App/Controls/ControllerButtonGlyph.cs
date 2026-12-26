using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>A small picture of a controller button drawn in code (PlayStation shapes, Xbox / Steam Deck / Switch letters, shoulders, sticks, D-pad).</summary>
public sealed class ControllerButtonGlyph : Control
{
    public string ButtonKey { get; set; } = string.Empty;
    public ControllerButtonLabels.Family Family { get; set; } = ControllerButtonLabels.Family.Xbox;

    public ControllerButtonGlyph() { Width = 30; Height = 24; }

    public ControllerButtonGlyph(string key, ControllerButtonLabels.Family family) : this()
    {
        ButtonKey = key;
        Family = family;
    }

    private static readonly IBrush Body = new SolidColorBrush(Color.FromRgb(58, 63, 72));
    private static readonly IBrush Light = new SolidColorBrush(Color.FromRgb(226, 232, 240));
    private static readonly Pen Edge = new(new SolidColorBrush(Color.FromRgb(148, 163, 184)), 1.2);

    public override void Render(DrawingContext ctx)
    {
        var c = new Point(Width / 2, Height / 2);
        switch (ButtonKey)
        {
            case "FaceBottom" or "FaceRight" or "FaceLeft" or "FaceTop":
                Face(ctx, c);
                break;
            case "LB" or "RB" or "LT" or "RT":
                Pill(ctx, ControllerButtonLabels.LabelFor(ButtonKey, Family).Replace(" (Back)", ""), 26);
                break;
            case "L3" or "R3":
                Circle(ctx, c, 9, Body, Edge);
                Text(ctx, ButtonKey, c, 8.5, Light);
                break;
            case "Dpad" or "DpadUp" or "DpadDown" or "DpadLeft" or "DpadRight":
                Dpad(ctx, c);
                break;
            case "Back" or "Start" or "Guide":
                Pill(ctx, Short(ButtonKey), 28);
                break;
            default:
                Text(ctx, "–", c, 12, Light);     // None
                break;
        }
    }

    private string Short(string key) => (Family, key) switch
    {
        (ControllerButtonLabels.Family.PlayStation, "Back") => "Share",
        (ControllerButtonLabels.Family.PlayStation, "Start") => "Opt",
        (ControllerButtonLabels.Family.PlayStation, "Guide") => "PS",
        (ControllerButtonLabels.Family.Nintendo, "Back") => "−",
        (ControllerButtonLabels.Family.Nintendo, "Start") => "+",
        (ControllerButtonLabels.Family.Nintendo, "Guide") => "Home",
        (ControllerButtonLabels.Family.SteamDeck, "Back") => "View",
        (ControllerButtonLabels.Family.SteamDeck, "Start") => "Menu",
        (ControllerButtonLabels.Family.SteamDeck, "Guide") => "Steam",
        (_, "Back") => "View",
        (_, "Start") => "Menu",
        _ => "Xbox"
    };

    private void Face(DrawingContext ctx, Point c)
    {
        var label = ControllerButtonLabels.LabelFor(ButtonKey, Family);
        if (Family == ControllerButtonLabels.Family.PlayStation)
        {
            var color = ButtonKey switch
            {
                "FaceBottom" => Color.FromRgb(110, 155, 215),   // cross: blue
                "FaceRight" => Color.FromRgb(228, 87, 122),     // circle: red
                "FaceLeft" => Color.FromRgb(199, 125, 190),     // square: pink
                _ => Color.FromRgb(95, 191, 159)                // triangle: green
            };
            Circle(ctx, c, 10, Body, Edge);
            var pen = new Pen(new SolidColorBrush(color), 1.8) { LineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            switch (ButtonKey)
            {
                case "FaceBottom":
                    ctx.DrawLine(pen, new Point(c.X - 4, c.Y - 4), new Point(c.X + 4, c.Y + 4));
                    ctx.DrawLine(pen, new Point(c.X + 4, c.Y - 4), new Point(c.X - 4, c.Y + 4));
                    break;
                case "FaceRight":
                    ctx.DrawEllipse(null, pen, c, 4.6, 4.6);
                    break;
                case "FaceLeft":
                    ctx.DrawRectangle(null, pen, new Rect(c.X - 4.2, c.Y - 4.2, 8.4, 8.4));
                    break;
                default:
                    var g = new StreamGeometry();
                    using (var gc = g.Open())
                    {
                        gc.BeginFigure(new Point(c.X, c.Y - 5), false);
                        gc.LineTo(new Point(c.X + 5, c.Y + 3.6));
                        gc.LineTo(new Point(c.X - 5, c.Y + 3.6));
                        gc.EndFigure(true);
                    }
                    ctx.DrawGeometry(null, pen, g);
                    break;
            }

            return;
        }

        if (Family == ControllerButtonLabels.Family.Nintendo)
        {
            Circle(ctx, c, 10, new SolidColorBrush(Color.FromRgb(214, 218, 224)), Edge);
            Text(ctx, label, c, 11, new SolidColorBrush(Color.FromRgb(30, 34, 40)));
            return;
        }

        var fill = label switch
        {
            "A" => Color.FromRgb(122, 199, 79),
            "B" => Color.FromRgb(229, 72, 77),
            "X" => Color.FromRgb(59, 130, 246),
            _ => Color.FromRgb(245, 197, 24)
        };
        Circle(ctx, c, 10, new SolidColorBrush(fill), null);
        Text(ctx, label, c, 11, new SolidColorBrush(Color.FromRgb(20, 24, 28)));
    }

    private void Dpad(DrawingContext ctx, Point c)
    {
        var arm = new SolidColorBrush(Color.FromRgb(88, 96, 108));
        var on = new SolidColorBrush(Color.FromRgb(125, 190, 255));
        IBrush B(string k) => ButtonKey == k ? on : arm;
        ctx.DrawRectangle(B("DpadUp"), null, new Rect(c.X - 3, c.Y - 10, 6, 7.5), 1.5, 1.5);
        ctx.DrawRectangle(B("DpadDown"), null, new Rect(c.X - 3, c.Y + 2.5, 6, 7.5), 1.5, 1.5);
        ctx.DrawRectangle(B("DpadLeft"), null, new Rect(c.X - 11, c.Y - 3, 7.5, 6), 1.5, 1.5);
        ctx.DrawRectangle(B("DpadRight"), null, new Rect(c.X + 3.5, c.Y - 3, 7.5, 6), 1.5, 1.5);
        ctx.DrawRectangle(arm, null, new Rect(c.X - 3, c.Y - 3, 6, 6));
    }

    private void Pill(DrawingContext ctx, string text, double width)
    {
        var r = new Rect((Width - width) / 2, 3, width, Height - 6);
        ctx.DrawRectangle(Body, Edge, r, 7, 7);
        Text(ctx, text, new Point(Width / 2, Height / 2), text.Length > 4 ? 7.5 : 9, Light);
    }

    private static void Circle(DrawingContext ctx, Point c, double r, IBrush fill, Pen? pen) => ctx.DrawEllipse(fill, pen, c, r, r);

    private static void Text(DrawingContext ctx, string text, Point center, double size, IBrush brush)
    {
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), size, brush);
        ctx.DrawText(ft, new Point(center.X - (ft.Width / 2), center.Y - (ft.Height / 2)));
    }
}
