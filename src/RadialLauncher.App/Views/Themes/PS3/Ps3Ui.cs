using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace RadialLauncher.App.Views.Ps3;

/// <summary>One thing the controller / keyboard focus can rest on: its picture, what A does, and how it looks focused.</summary>
internal sealed class Ps3Focusable
{
    public required Border Visual { get; init; }
    public required Action Activate { get; init; }
    public double FocusScale { get; init; } = 1.06;
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Rows of focusable things with one focus: the D-pad, the arrow keys and the mouse move it, A / Enter presses it.
/// Used by the PlayStation 3 pages (user pick, PIN pad, on-screen keyboard, add account) so every page works the same with every device.
/// </summary>
internal sealed class Ps3FocusGrid
{
    private readonly List<List<Ps3Focusable>> _rows = new();
    private int _row;
    private int _col;
    private int _want;

    public IReadOnlyList<List<Ps3Focusable>> Rows => _rows;
    public int Row => _row;
    public int Col => _col;
    public Ps3Focusable? Current => _row >= 0 && _row < _rows.Count && _col >= 0 && _col < _rows[_row].Count ? _rows[_row][_col] : null;
    public event Action<Ps3Focusable?>? FocusChanged;

    public void Clear()
    {
        _rows.Clear();
        _row = _col = _want = 0;
    }

    public void AddRow(IEnumerable<Ps3Focusable> items)
    {
        var row = items.ToList();
        if (row.Count > 0)
            _rows.Add(row);
    }

    /// <summary>Puts the focus on a place (clamped) and draws it.</summary>
    public void Start(int row = 0, int col = 0)
    {
        _row = Math.Clamp(row, 0, Math.Max(0, _rows.Count - 1));
        _col = Math.Clamp(col, 0, Math.Max(0, (_rows.Count == 0 ? 1 : _rows[_row].Count) - 1));
        _want = _col;
        Apply();
    }

    public bool Move(int dx, int dy)
    {
        if (_rows.Count == 0)
            return false;

        var (oldRow, oldCol) = (_row, _col);
        if (dy != 0)
        {
            _row = Math.Clamp(_row + dy, 0, _rows.Count - 1);
            _col = Math.Clamp(_want, 0, _rows[_row].Count - 1);
        }
        else if (dx != 0)
        {
            _col = Math.Clamp(_col + dx, 0, _rows[_row].Count - 1);
            _want = _col;
        }

        if (_row == oldRow && _col == oldCol)
            return false;
        Apply();
        Ps3Sounds.Moved();
        return true;
    }

    public void FocusTo(Ps3Focusable item)
    {
        for (var r = 0; r < _rows.Count; r++)
        {
            var c = _rows[r].IndexOf(item);
            if (c < 0)
                continue;
            if (r == _row && c == _col)
                return;
            _row = r;
            _col = c;
            _want = c;
            Apply();
            Ps3Sounds.Moved();
            return;
        }
    }

    public void Activate()
    {
        if (Current is { Enabled: true } item)
        {
            Ps3Sounds.Chosen();
            item.Activate();
        }
    }

    public void Apply()
    {
        var current = Current;
        foreach (var row in _rows)
            foreach (var item in row)
                Ps3Ui.SetFocusLook(item.Visual, ReferenceEquals(item, current), item.FocusScale);
        FocusChanged?.Invoke(current);
    }
}

/// <summary>Shared building blocks of the PlayStation 3 pages: shell with the dark gradient, glass boxes, pills, avatars, focus look, shake.</summary>
internal static class Ps3Ui
{
    public const double DesignWidth = 1920;
    public const double DesignHeight = 1080;

    public static TransformOperations Scale(double s) => Ps3Animation.Scale(s);

    public static TransformOperations Translate(double x, double y) => Ps3Animation.Translate(x, y);

    /// <summary>Opacity and transform glide (the focus spring); nothing moves when the user asked for reduced motion.</summary>
    public static T Smooth<T>(T c, bool motion, TimeSpan? duration = null) where T : Control => Ps3Animation.Smooth(c, motion, duration);

    /// <summary>A freshly built page slides in a little from the right and fades in.</summary>
    public static void Appear(Control c) => Ps3Animation.SlideIn(c, 40, 0, motion: true);

    /// <summary>White outline with a soft glow, slightly larger; the other things stay as they are.</summary>
    public static void SetFocusLook(Border b, bool focused, double scale)
    {
        // the XMB shows the chosen thing with a soft white glow, not a frame
        b.BorderBrush = Brushes.White;
        b.BorderThickness = new Thickness(0);
        b.BoxShadow = focused ? new BoxShadows(new BoxShadow { Blur = 34, Color = Color.FromArgb(170, 255, 255, 255) }) : default;
        b.RenderTransform = Scale(focused ? scale : 1.0);
        b.ZIndex = focused ? 2 : 0;
    }

    /// <summary>The page: a 1920x1080 design area scaled to fit the screen (720p, 1440p, 4K ...), on the dark gradient with a green glow in the top-left corner.</summary>
    public static Border Shell(Grid design, Color top, Color bottom, Control? backdrop = null)
    {
        design.Width = DesignWidth;
        design.Height = DesignHeight;
        var glow = new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.7, 0.7, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Ps3Tokens.Glow, 0), new GradientStop(Color.FromArgb(0, Ps3Tokens.Glow.R, Ps3Tokens.Glow.G, Ps3Tokens.Glow.B), 1) }
            }
        };
        // the PS4 background: soft light swooshes sweeping up from the bottom left to the right
        Control Swoosh(string data, byte alpha) => new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Stretch = Stretch.Fill,
            IsHitTestVisible = false,
            Fill = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0, 220, 215, 255), 0), new GradientStop(Color.FromArgb(alpha, 220, 215, 255), 0.5), new GradientStop(Color.FromArgb(0, 220, 215, 255), 1) }
            }
        };
        var swooshes = new Grid
        {
            IsHitTestVisible = false,
            Children =
            {
                Swoosh("M0,70 C20,40 40,80 60,55 C80,30 90,60 100,35 L100,48 C90,72 80,44 60,68 C40,92 20,54 0,84 Z", 90),
                Swoosh("M0,78 C25,55 45,88 65,64 C82,44 92,66 100,46 L100,52 C92,72 82,52 65,72 C45,96 25,62 0,86 Z", 60)
            }
        };
        return new Border
        {
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(top, 0), new GradientStop(bottom, 1) }
            },
            Child = backdrop is null
                ? new Grid { Children = { glow, swooshes, new Viewbox { Stretch = Stretch.Uniform, Child = design } } }
                : new Grid { Children = { glow, backdrop, swooshes, new Viewbox { Stretch = Stretch.Uniform, Child = design } } }       // art that fills the whole window, not just the 16:9 area
        };
    }

    public static TextBlock Text(string text, double size, FontWeight? weight = null, Color? color = null, double opacity = 1) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight ?? FontWeight.Normal,
        Foreground = new SolidColorBrush(color ?? Ps3Tokens.TextPrimary),
        Opacity = opacity,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    /// <summary>A dark box with square-ish corners (fillAlpha: how much white over the black).</summary>
    public static Border Glass(Control? child, double radius, double width = double.NaN, double height = double.NaN, double fillAlpha = 0.08) => new()
    {
        Width = width,
        Height = height,
        CornerRadius = new CornerRadius(radius),
        Background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * fillAlpha), 255, 255, 255)),
        BorderBrush = Brushes.White,
        BorderThickness = new Thickness(0),
        Child = child
    };

    /// <summary>A flat PlayStation 3 button: primary is green with white text, secondary dark grey; square-ish corners.</summary>
    public static Border Pill(string text, bool primary, double width = double.NaN)
    {
        var label = Text(text, Ps3Tokens.BodySize, FontWeight.SemiBold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        var pill = new Border
        {
            Height = Ps3Tokens.PillHeight + 8,
            Width = width,
            MinWidth = 160,
            Padding = new Thickness(44, 0),
            CornerRadius = new CornerRadius(2),
            Background = primary ? new SolidColorBrush(Color.FromArgb(120, 191, 227, 255)) : new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = label
        };
        return pill;
    }

    /// <summary>The glowing bar of the XMB under the chosen row: soft white, brighter in the middle (the colours are not used: the bar is always white light).</summary>
    public static LinearGradientBrush Glossy(string topLight, string topDark, string bottomDark, string bottomLight) => new()
    {
        StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromArgb(10, 255, 255, 255), 0),
            new GradientStop(Color.FromArgb(70, 255, 255, 255), 0.35),
            new GradientStop(Color.FromArgb(70, 255, 255, 255), 0.65),
            new GradientStop(Color.FromArgb(10, 255, 255, 255), 1)
        }
    };

    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "?" : parts.Length == 1 ? parts[0][..1].ToUpperInvariant() : (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
    }

    private static Color ColorFor(string name)
    {
        var h = Math.Abs(name.Aggregate(17, (a, c) => (a * 31) + c)) % 360;
        double s = .5, v = .62, c2 = v * s, x = c2 * (1 - Math.Abs((h / 60.0 % 2) - 1)), m = v - c2;
        var (r, g, b) = h switch { < 60 => (c2, x, 0.0), < 120 => (x, c2, 0.0), < 180 => (0.0, c2, x), < 240 => (0.0, x, c2), < 300 => (x, 0.0, c2), _ => (c2, 0.0, x) };
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }

    /// <summary>A circular picture: the user's image, or their initials (or a glyph such as "+") on a colour.</summary>
    public static Border Avatar(Bitmap? image, string name, double size, string? glyph = null)
    {
        var host = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), ClipToBounds = true, IsHitTestVisible = false };
        if (image is not null)
        {
            host.Child = new Image { Source = image, Stretch = Stretch.UniformToFill };
            return host;
        }

        host.Background = new SolidColorBrush(glyph is not null ? Color.Parse("#3B4252") : ColorFor(name));
        host.Child = new TextBlock
        {
            Text = glyph ?? Initials(name),
            FontSize = size * (glyph is null ? 0.38 : 0.5),
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return host;
    }

    /// <summary>A square picture (the PlayStation 3 user tile): the photo, or a coloured square with the initials / a symbol.</summary>
    public static Border SquareAvatar(Bitmap? image, string name, double size, string? glyph = null)
    {
        var host = new Border { Width = size, Height = size, ClipToBounds = true, IsHitTestVisible = false };
        if (image is not null)
        {
            host.Child = new Image { Source = image, Stretch = Stretch.UniformToFill };
            return host;
        }

        host.Background = new SolidColorBrush(glyph is not null ? Color.FromArgb(0, 0, 0, 0) : ColorFor(name));
        host.Child = new TextBlock
        {
            Text = glyph ?? Initials(name),
            FontSize = size * (glyph is null ? 0.38 : 0.6),
            FontWeight = glyph is null ? FontWeight.SemiBold : FontWeight.Light,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        return host;
    }

    /// <summary>Wrong PIN: the control shakes side to side (12 px, 4 cycles, 300 ms) and settles.</summary>
    public static void Shake(Control c, bool motion, Action? done = null) => Ps3Animation.Shake(c, motion, done);
}
