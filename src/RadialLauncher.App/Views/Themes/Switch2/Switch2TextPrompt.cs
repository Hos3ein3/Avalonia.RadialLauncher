using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// Asks for a short text (a controller's name, a program name, a key) with the Switch 2 on-screen keyboard: the page behind is dimmed, a glass
/// card holds the text and the keyboard panel, and OK / Cancel are pills. D-pad moves, A types, X deletes, Y shifts, Start confirms, B cancels;
/// a real keyboard types straight into it.
/// </summary>
public sealed class Switch2TextPrompt : Window
{
    private readonly Action<string> _accepted;
    private readonly int _max;
    private readonly Switch2FocusGrid _grid = new();
    private readonly Switch2KeyboardPanel _keyboard;
    private readonly TextBlock _value;
    private readonly Border _field;
    private string _text;
    private bool _done;

    public string Text => _text;

    public static Switch2TextPrompt Show(AppSettings settings, string title, string initial, Action<string> accepted, int max = 32)
    {
        var prompt = new Switch2TextPrompt(settings, title, initial, accepted, max);
        prompt.Show();
        return prompt;
    }

    public Switch2TextPrompt(AppSettings settings, string title, string initial, Action<string> accepted, int max = 32)
    {
        _accepted = accepted;
        _max = max;
        _text = initial.Length > max ? initial[..max] : initial;
        var motion = !settings.ReduceAnimation;

        Title = "RadialLauncher — " + title;
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = new SolidColorBrush(Color.FromArgb(185, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        Focusable = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily(Switch2Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        _value = Switch2Ui.Text(string.Empty, 38);
        _value.VerticalAlignment = VerticalAlignment.Center;
        _value.Margin = new Thickness(32, 0);
        _field = Switch2Ui.Smooth(Switch2Ui.Glass(_value, 20, width: 1000, height: 92, fillAlpha: 0.1), motion);
        var fieldItem = new Switch2Focusable { Visual = _field, Activate = () => { }, FocusScale = 1.02 };
        _grid.AddRow(new[] { fieldItem });

        _keyboard = new Switch2KeyboardPanel(motion, item => _grid.FocusTo(item));
        _keyboard.Typed += Type;
        _keyboard.Backspace += Delete;
        _keyboard.Done += Accept;
        foreach (var row in _keyboard.KeyRows)
            _grid.AddRow(row);

        var cancel = Switch2Ui.Smooth(Switch2Ui.Pill("Cancel", primary: false), motion);
        var ok = Switch2Ui.Smooth(Switch2Ui.Pill("OK", primary: true), motion);
        var cancelItem = new Switch2Focusable { Visual = cancel, Activate = Close, FocusScale = 1.06 };
        var okItem = new Switch2Focusable { Visual = ok, Activate = Accept, FocusScale = 1.06 };
        foreach (var item in new[] { cancelItem, okItem })
        {
            var captured = item;
            captured.Visual.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(captured.Visual).Properties.IsLeftButtonPressed)
                    return;
                _grid.FocusTo(captured);
                captured.Activate();
            };
        }

        _grid.AddRow(new[] { cancelItem, okItem });
        _grid.FocusChanged += _ => Refresh();

        var card = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(28),
            Padding = new Thickness(44, 36),
            Background = new SolidColorBrush((Switch2Tokens.Light ? Color.FromArgb(250, 255, 255, 255) : Color.FromArgb(250, 42, 42, 50))),
            BorderBrush = new SolidColorBrush(Switch2Tokens.Ink(40)),
            BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Spacing = 24,
                Children =
                {
                    Switch2Ui.Text(title, 40, FontWeight.SemiBold),
                    _field,
                    _keyboard.View,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, HorizontalAlignment = HorizontalAlignment.Center, Children = { cancel, ok } }
                }
            }
        };
        var design = new Grid { Width = Switch2Ui.DesignWidth, Height = Switch2Ui.DesignHeight, Children = { card } };
        Content = new Viewbox { Stretch = Stretch.Uniform, Child = design };
        _grid.Start(1, 0);
        Refresh();

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        TextInput += (_, e) =>
        {
            if (!string.IsNullOrEmpty(e.Text) && !char.IsControl(e.Text[0]))
            {
                Type(e.Text);
                e.Handled = true;
            }
        };
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) => Activate();
    }

    private void Refresh() => _value.Text = _text + (ReferenceEquals(_grid.Current?.Visual, _field) ? "▏" : string.Empty);

    private void Type(string text)
    {
        var joined = _text + text;
        _text = joined.Length > _max ? joined[.._max] : joined;
        if (_keyboard.Shift && text.Any(char.IsLetter))
            _keyboard.Shift = false;
        Refresh();
    }

    private void Delete()
    {
        if (_text.Length == 0)
            return;
        _text = _text[..^1];
        Refresh();
    }

    private void Accept()
    {
        if (_done)
            return;
        _done = true;
        Close();
        _accepted(_text.Trim());
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var handled = true;
        switch (e.Key)
        {
            case Key.Escape: Close(); break;
            case Key.Back: if (_text.Length > 0) Delete(); else Close(); break;
            case Key.Left: _grid.Move(-1, 0); break;
            case Key.Right: _grid.Move(1, 0); break;
            case Key.Up: _grid.Move(0, -1); break;
            case Key.Down: _grid.Move(0, 1); break;
            case Key.Enter: if (ReferenceEquals(_grid.Current?.Visual, _field)) Accept(); else _grid.Activate(); break;
            default: handled = false; break;
        }

        e.Handled = handled;
    }

    private bool HandleButton(string key)
    {
        switch (key)
        {
            case "DpadLeft": _grid.Move(-1, 0); return true;
            case "DpadRight": _grid.Move(1, 0); return true;
            case "DpadUp": _grid.Move(0, -1); return true;
            case "DpadDown": _grid.Move(0, 1); return true;
            case "FaceBottom": _grid.Activate(); return true;
            case "FaceLeft": Delete(); return true;
            case "FaceTop": _keyboard.Shift = !_keyboard.Shift; return true;
            case "Start": Accept(); return true;
            case "FaceRight" or "Back": Close(); return true;
        }

        return false;
    }
}
