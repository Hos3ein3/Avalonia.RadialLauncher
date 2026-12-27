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

namespace RadialLauncher.App.Views.Switch2;

/// <summary>One thing the controller / keyboard focus can rest on: its picture, what A does, and how it looks focused.</summary>
internal sealed class Switch2Focusable
{
    public required Border Visual { get; init; }
    public required Action Activate { get; init; }
    public double FocusScale { get; init; } = 1.06;
    public bool Enabled { get; set; } = true;
}

/// <summary>
/// Rows of focusable things with one focus: the D-pad, the arrow keys and the mouse move it, A / Enter presses it.
/// Used by the Switch 2 pages (user pick, PIN pad, on-screen keyboard, add account) so every page works the same with every device.
/// </summary>
internal sealed class Switch2FocusGrid
{
    private readonly List<List<Switch2Focusable>> _rows = new();
    private int _row;
    private int _col;
    private int _want;

    public IReadOnlyList<List<Switch2Focusable>> Rows => _rows;
    public int Row => _row;
    public int Col => _col;
    public Switch2Focusable? Current => _row >= 0 && _row < _rows.Count && _col >= 0 && _col < _rows[_row].Count ? _rows[_row][_col] : null;
    public event Action<Switch2Focusable?>? FocusChanged;

    public void Clear()
    {
        _rows.Clear();
        _row = _col = _want = 0;
    }

    public void AddRow(IEnumerable<Switch2Focusable> items)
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
        Switch2Sounds.Moved();
        return true;
    }

    public void FocusTo(Switch2Focusable item)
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
            Switch2Sounds.Moved();
            return;
        }
    }

    public void Activate()
    {
        if (Current is { Enabled: true } item)
        {
            Switch2Sounds.Chosen();
            item.Activate();
        }
    }

    public void Apply()
    {
        var current = Current;
        foreach (var row in _rows)
            foreach (var item in row)
                Switch2Ui.SetFocusLook(item.Visual, ReferenceEquals(item, current), item.FocusScale);
        FocusChanged?.Invoke(current);
    }
}

/// <summary>Shared building blocks of the Switch 2 pages: shell with the dark gradient, glass boxes, pills, avatars, focus look, shake.</summary>
internal static class Switch2Ui
{
    public const double DesignWidth = 1920;
    public const double DesignHeight = 1080;

    public static TransformOperations Scale(double s) => Switch2Animation.Scale(s);

    public static TransformOperations Translate(double x, double y) => Switch2Animation.Translate(x, y);

    /// <summary>Opacity and transform glide (the focus spring); nothing moves when the user asked for reduced motion.</summary>
    public static T Smooth<T>(T c, bool motion, TimeSpan? duration = null) where T : Control => Switch2Animation.Smooth(c, motion, duration);

    /// <summary>A freshly built page slides in a little from the right and fades in.</summary>
    public static void Appear(Control c) => Switch2Animation.SlideIn(c, 40, 0, motion: true);

    /// <summary>Cyan outline (5 px) with a soft outer glow, slightly larger; the other things stay as they are.</summary>
    public static void SetFocusLook(Border b, bool focused, double scale)
    {
        b.BorderBrush = new SolidColorBrush(Switch2Tokens.Cyan);
        b.BorderThickness = new Thickness(focused ? Switch2Tokens.FocusOutline : 0);
        b.BoxShadow = focused ? new BoxShadows(new BoxShadow { Blur = 28, Color = Color.FromArgb(140, 0, 195, 227) }) : default;
        b.RenderTransform = Scale(focused ? scale : 1.0);
        b.ZIndex = focused ? 2 : 0;
    }

    /// <summary>The fill of a primary control (a pressed-looking accent): flat, the theme's cyan.</summary>
    public static IBrush AccentFill() => new SolidColorBrush(Switch2Tokens.Light ? Switch2Tokens.Accent : Switch2Tokens.Cyan);

    /// <summary>The fill of a secondary control: a soft tint of the ink.</summary>
    public static IBrush NeutralFill() => new SolidColorBrush(Switch2Tokens.Ink(Switch2Tokens.Light ? (byte)22 : (byte)34));

    /// <summary>The ink on an accent fill (dark on the bright cyan, white on the deeper teal of the light theme).</summary>
    public static Color OnAccent => Switch2Tokens.Light ? Colors.White : Color.Parse("#04212A");

    /// <summary>The page: a 1920x1080 design area scaled to fit the screen (720p, 1440p, 4K ...), on the flat light or dark surface with a faint accent glow in a corner.</summary>
    public static Border Shell(Grid design, Color top, Color bottom, Control? backdrop = null)
    {
        design.Width = DesignWidth;
        design.Height = DesignHeight;
        var glow = new Border
        {
            IsHitTestVisible = false,
            Background = new RadialGradientBrush
            {
                Center = new RelativePoint(0.9, 0.0, RelativeUnit.Relative),
                GradientOrigin = new RelativePoint(0.9, 0.0, RelativeUnit.Relative),
                RadiusX = RelativeScalar.Parse("60%"),
                RadiusY = RelativeScalar.Parse("70%"),
                GradientStops = { new GradientStop(Switch2Tokens.Glow, 0), new GradientStop(Color.FromArgb(0, Switch2Tokens.Glow.R, Switch2Tokens.Glow.G, Switch2Tokens.Glow.B), 1) }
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
                ? new Grid { Children = { glow, new Viewbox { Stretch = Stretch.Uniform, Child = design } } }
                : new Grid { Children = { glow, backdrop, new Viewbox { Stretch = Stretch.Uniform, Child = design } } }       // art that fills the whole window, not just the 16:9 area
        };
    }

    public static TextBlock Text(string text, double size, FontWeight? weight = null, Color? color = null, double opacity = 1) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight ?? FontWeight.Normal,
        Foreground = new SolidColorBrush(color ?? Switch2Tokens.TextPrimary),
        Opacity = opacity,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    /// <summary>A rounded card: white on the light theme, the dark surface on the dark one (fillAlpha: how strong the fill is, 0.08 = a faint tint of the ink).</summary>
    public static Border Glass(Control? child, double radius, double width = double.NaN, double height = double.NaN, double fillAlpha = 0.08) => new()
    {
        Width = width,
        Height = height,
        CornerRadius = new CornerRadius(radius),
        Background = Switch2Tokens.Light
            ? new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * Math.Clamp(0.55 + (fillAlpha * 3), 0, 1)), 255, 255, 255))
            : new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * Math.Clamp(fillAlpha * 1.6, 0, 1)), 255, 255, 255)),
        BoxShadow = Switch2Tokens.Light ? new BoxShadows(new BoxShadow { Blur = 16, OffsetY = 4, Color = Color.FromArgb(46, 0, 0, 0) }) : default,
        BorderBrush = new SolidColorBrush(Switch2Tokens.Cyan),
        BorderThickness = new Thickness(0),
        Child = child
    };

    /// <summary>A Switch 2 button: the primary is filled with the accent, the secondary is outlined; rounded corners.</summary>
    public static Border Pill(string text, bool primary, double width = double.NaN)
    {
        var label = Text(text, Switch2Tokens.BodySize, FontWeight.SemiBold, primary ? OnAccent : null);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        var pill = new Border
        {
            Height = Switch2Tokens.PillHeight + 8,
            Width = width,
            MinWidth = 160,
            Padding = new Thickness(44, 0),
            CornerRadius = new CornerRadius(32),
            Background = primary ? AccentFill() : Brushes.Transparent,
            BorderBrush = new SolidColorBrush(Switch2Tokens.Ink(150)),
            BorderThickness = new Thickness(primary ? 0 : 2),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = label
        };
        return pill;
    }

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

        host.Background = new SolidColorBrush(glyph is not null ? Switch2Tokens.Ink(60) : ColorFor(name));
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

    /// <summary>A square picture (the Switch 2 user tile): the photo, or a coloured square with the initials / a symbol.</summary>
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
    public static void Shake(Control c, bool motion, Action? done = null) => Switch2Animation.Shake(c, motion, done);
}
