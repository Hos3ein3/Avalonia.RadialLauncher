using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RadialLauncher.App.Views.Xbox360;

/// <summary>
/// The on-screen keyboard panel at the bottom of a Xbox 360 form: glass keys in rows, moved with the D-pad / arrows / mouse, A / Enter types.
/// It only reports what was typed (<see cref="Typed"/>, <see cref="Backspace"/>, <see cref="Done"/>); the page owns the text.
/// </summary>
internal sealed class Xbox360KeyboardPanel
{
    private static readonly string[] Rows = { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm" };
    private const double Key = 74;
    private const double Gap = 10;

    private readonly List<(TextBlock Label, char Base)> _letters = new();
    private readonly Border _shiftKey;
    private bool _shift;

    public Control View { get; }
    public IReadOnlyList<IReadOnlyList<Xbox360Focusable>> KeyRows { get; }
    public event Action<string>? Typed;
    public event Action? Backspace;
    public event Action? Done;

    public bool Shift
    {
        get => _shift;
        set
        {
            _shift = value;
            foreach (var (label, ch) in _letters)
                label.Text = (value ? char.ToUpperInvariant(ch) : ch).ToString();
            _shiftKey.Background = new SolidColorBrush(value ? Xbox360Tokens.Accent : Color.FromArgb(31, 255, 255, 255));
        }
    }

    public Xbox360KeyboardPanel(bool motion, Action<Xbox360Focusable> pointerFocus)
    {
        var rows = new List<IReadOnlyList<Xbox360Focusable>>();
        var panel = new StackPanel { Spacing = Gap, HorizontalAlignment = HorizontalAlignment.Center };

        Xbox360Focusable Make(string text, double width, Action activate, bool letter = false, char ch = '\0')
        {
            var label = Xbox360Ui.Text(text, 32, FontWeight.Normal);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            if (letter)
                _letters.Add((label, ch));
            var border = Xbox360Ui.Smooth(new Border
            {
                Width = width,
                Height = Key,
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromArgb(31, 255, 255, 255)),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = label
            }, motion);
            var focusable = new Xbox360Focusable { Visual = border, Activate = activate, FocusScale = 1.08 };
            border.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
                    return;
                pointerFocus(focusable);
                activate();
            };
            border.PointerEntered += (_, _) => pointerFocus(focusable);
            return focusable;
        }

        Control RowView(IEnumerable<Xbox360Focusable> keys) => new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Gap,
            HorizontalAlignment = HorizontalAlignment.Center,
            Children = { }
        }.With(keys.Select(k => (Control)k.Visual));

        foreach (var chars in Rows)
        {
            var keys = chars.Select(c => Make(c.ToString(), Key, () => Typed?.Invoke(_shift ? char.ToUpperInvariant(c).ToString() : c.ToString()), char.IsLetter(c), c)).ToList();
            rows.Add(keys);
            panel.Children.Add(RowView(keys));
        }

        var shift = Make("⇧", Key * 1.6 + Gap * 0.6, () => Shift = !Shift);
        _shiftKey = shift.Visual;
        var space = Make("space", Key * 4.6, () => Typed?.Invoke(" "));
        var back = Make("⌫", Key * 1.6, () => Backspace?.Invoke());
        var done = Make("Done", Key * 2.0, () => Done?.Invoke());
        var last = new List<Xbox360Focusable> { shift, space, back, done };
        rows.Add(last);
        panel.Children.Add(RowView(last));

        KeyRows = rows;
        View = Xbox360Ui.Glass(panel, 28, fillAlpha: 0.06).WithPadding(new Thickness(30, 26));
    }
}

internal static class Ps5ControlExtensions
{
    public static StackPanel With(this StackPanel panel, IEnumerable<Control> children)
    {
        foreach (var c in children)
            panel.Children.Add(c);
        return panel;
    }

    public static Border WithPadding(this Border border, Thickness padding)
    {
        border.Padding = padding;
        return border;
    }
}
