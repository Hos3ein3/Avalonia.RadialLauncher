using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace RadialLauncher.App.Views.Switch;

/// <summary>
/// The on-screen keyboard panel at the bottom of a Switch form: glass keys in rows, moved with the D-pad / arrows / mouse, A / Enter types.
/// It only reports what was typed (<see cref="Typed"/>, <see cref="Backspace"/>, <see cref="Done"/>); the page owns the text.
/// </summary>
internal sealed class SwitchKeyboardPanel
{
    private static readonly string[] Rows = { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm" };
    private const double Key = 74;
    private const double Gap = 10;

    private readonly List<(TextBlock Label, char Base)> _letters = new();
    private readonly Border _shiftKey;
    private bool _shift;

    public Control View { get; }
    public IReadOnlyList<IReadOnlyList<SwitchFocusable>> KeyRows { get; }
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
            _shiftKey.Background = new SolidColorBrush(value ? SwitchTokens.Accent : SwitchTokens.Ink(SwitchTokens.Light ? (byte)14 : (byte)31));
        }
    }

    public SwitchKeyboardPanel(bool motion, Action<SwitchFocusable> pointerFocus)
    {
        var rows = new List<IReadOnlyList<SwitchFocusable>>();
        var panel = new StackPanel { Spacing = Gap, HorizontalAlignment = HorizontalAlignment.Center };

        SwitchFocusable Make(string text, double width, Action activate, bool letter = false, char ch = '\0')
        {
            var label = SwitchUi.Text(text, 32, FontWeight.Normal);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            if (letter)
                _letters.Add((label, ch));
            var border = SwitchUi.Smooth(new Border
            {
                Width = width,
                Height = Key,
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(SwitchTokens.Ink(SwitchTokens.Light ? (byte)14 : (byte)31)),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = label
            }, motion);
            var focusable = new SwitchFocusable { Visual = border, Activate = activate, FocusScale = 1.08 };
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

        Control RowView(IEnumerable<SwitchFocusable> keys) => new StackPanel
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
        var last = new List<SwitchFocusable> { shift, space, back, done };
        rows.Add(last);
        panel.Children.Add(RowView(last));

        KeyRows = rows;
        View = SwitchUi.Glass(panel, 28, fillAlpha: 0.06).WithPadding(new Thickness(30, 26));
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
