using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.PS4;

/// <summary>
/// PlayStation 4 "Welcome back": the chosen profile's big picture and name on the left with a green Sign in button, the other users as a list at the
/// side. For a user that has a PIN, Sign in opens the PIN step: a title, four squares and a number pad; a wrong PIN shakes the squares sideways
/// (300 ms) and shows a red-ish message. Who can be chosen and what a choice does is decided by the caller (the same entries and callback as the
/// other themes' profile page); the PIN check is a hook, so any store of PINs can be plugged in.
/// </summary>
public sealed class Ps4LoginWindow : Window
{
    private enum Stage { Users, Pin }

    private readonly IReadOnlyList<ProfilePickerEntry> _entries;
    private readonly Action<ProfilePickerEntry> _choose;
    private readonly Func<ProfilePickerEntry, int>? _pinLength;
    private readonly Func<ProfilePickerEntry, string, bool>? _verifyPin;
    private readonly bool _motion;

    private readonly Grid _design = new();
    private readonly Grid _usersStage = new();
    private readonly Grid _pinStage = new() { IsVisible = false };
    private readonly Border _bigAvatarHost = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _name = Ps4Ui.Text(string.Empty, 52, FontWeight.SemiBold);
    private readonly TextBlock _sub = Ps4Ui.Text(string.Empty, Ps4Tokens.BodySize, color: Ps4Tokens.TextSecondary);
    private readonly Border _signIn;
    private readonly StackPanel _list = new() { Spacing = 8 };
    private readonly List<Border> _rows = new();
    private readonly Ps4FocusGrid _pad = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, Spacing = 24, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _pinTitle = Ps4Ui.Text("Enter your PIN", Ps4Tokens.TitleSize, FontWeight.SemiBold);
    private readonly TextBlock _pinName = Ps4Ui.Text(string.Empty, Ps4Tokens.BodySize, color: Ps4Tokens.TextSecondary);
    private readonly TextBlock _error = Ps4Ui.Text(string.Empty, Ps4Tokens.BodySize, color: Color.Parse("#FF8A80"));
    private readonly Border _pinAvatarHost = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Ps4HintsBar _hints = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 36), Ink = Brushes.White };
    private readonly Dictionary<string, Avalonia.Media.Imaging.Bitmap?> _images = new();

    private Stage _stage = Stage.Users;
    private int _index;
    private string _digits = string.Empty;
    private int _pinSize = 4;
    private bool _shaking;

    public int SelectedIndex => _index;
    public bool IsPinStage => _stage == Stage.Pin;
    public string EnteredPin => _digits;
    public int WrongPinCount { get; private set; }
    public string ErrorText => _error.Text ?? string.Empty;

    public Ps4LoginWindow(
        AppSettings settings,
        IReadOnlyList<ProfilePickerEntry> entries,
        Action<ProfilePickerEntry> choose,
        Func<ProfilePickerEntry, int>? pinLength = null,
        Func<ProfilePickerEntry, string, bool>? verifyPin = null)
    {
        Ps5Tokens.Use(Ps4Tokens.Theme);
        _entries = entries;
        _choose = choose;
        _pinLength = pinLength;
        _verifyPin = verifyPin;
        _motion = !settings.ReduceAnimation;
        var palette = ProfilePalette.For(settings, MenuStyleMode.PlayStation4);
        _index = Math.Max(0, entries.ToList().FindIndex(e => e.IsActive));

        Title = "RadialLauncher — sign in";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(palette.Bottom);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        FontFamily = new FontFamily(Ps4Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        var signText = Ps4Ui.Text("Sign in", Ps4Tokens.BodySize + 2, FontWeight.SemiBold);
        signText.HorizontalAlignment = HorizontalAlignment.Center;
        _signIn = new Border
        {
            Width = 320,
            Height = 64,
            CornerRadius = new CornerRadius(Ps4Tokens.CardRadius),
            Background = new SolidColorBrush(Ps4Tokens.Green),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(Ps4Tokens.FocusOutline),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Grid { Children = { signText } }
        };
        signText.VerticalAlignment = VerticalAlignment.Center;
        _signIn.PointerPressed += (_, e) => { if (e.GetCurrentPoint(_signIn).Properties.IsLeftButtonPressed && _stage == Stage.Users) Choose(); };

        BuildUsers();
        BuildPin();
        _design.Children.Add(_usersStage);
        _design.Children.Add(_pinStage);
        _design.Children.Add(_hints);
        Content = Ps4Ui.Shell(_design, ProfilePalette.For(settings, MenuStyleMode.PlayStation4).Top, ProfilePalette.For(settings, MenuStyleMode.PlayStation4).Bottom);
        ShowUsersHints();
        Refresh();

        KeyDown += OnKey;
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) => Activate();
        InputDeviceTracker.DeviceChanged += OnDeviceChanged;
        Closed += (_, _) =>
        {
            InputDeviceTracker.DeviceChanged -= OnDeviceChanged;
            foreach (var bmp in _images.Values)
                bmp?.Dispose();
        };
    }

    /// <summary>A controller was picked up or put down: the prompt names the right button (A, Cross, Enter ...).</summary>
    private void OnDeviceChanged(InputDeviceKind _) => Avalonia.Threading.Dispatcher.UIThread.Post(Refresh);

    private Avalonia.Media.Imaging.Bitmap? Picture(ProfilePickerEntry e)
    {
        if (string.IsNullOrWhiteSpace(e.ImagePath))
            return null;
        if (_images.TryGetValue(e.ImagePath, out var cached))
            return cached;
        return _images[e.ImagePath] = ProfilePictureStore.Load(e.ImagePath, 512);
    }

    private static string? GlyphOf(ProfilePickerEntry e) => e.Kind == ProfileEntryKind.AddNew ? "+" : e.Kind == ProfileEntryKind.Automatic ? "A" : null;

    // ── users ────────────────────────────────────────────────────────────────

    private readonly List<(Border Ring, TextBlock Label)> _cells = new();
    private readonly TextBlock _press = Ps4Ui.Text(InputPrompts.Press("FaceBottom") + " to sign in", 28, color: Ps4Tokens.TextSecondary);

    /// <summary>"Welcome Back to PlayStation - Who is using this controller?": a row of square user tiles with their names under them, "New User" with a plus; the chosen one has a white frame.</summary>
    private void BuildUsers()
    {
        var logo = Ps4Ui.Text("PS4", 72, FontWeight.Bold);
        logo.HorizontalAlignment = HorizontalAlignment.Left;
        logo.VerticalAlignment = VerticalAlignment.Top;
        logo.Margin = new Thickness(120, 90, 0, 0);
        var welcome = Ps4Ui.Text("Welcome Back to PlayStation", 30, FontWeight.Light);
        welcome.HorizontalAlignment = HorizontalAlignment.Center;
        var pad = Ps4Ui.Text(InputPrompts.ControllerInUse ? "Your controller is connected." : "Use the keyboard or connect a controller.", 24, color: Ps4Tokens.TextSecondary);
        pad.HorizontalAlignment = HorizontalAlignment.Center;
        var who = Ps4Ui.Text("Who is using this?", 24, color: Ps4Tokens.TextSecondary);
        who.HorizontalAlignment = HorizontalAlignment.Center;
        var head = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 230, 0, 0), Children = { welcome, pad, who } };

        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 34, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 60, 0, 0) };
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var tile = Ps4Ui.Smooth(new Border
            {
                Width = 250,
                Height = 250,
                Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = Ps4Ui.SquareAvatar(Picture(e), e.Name, 238, GlyphOf(e))
            }, _motion);
            AutomationProperties.SetName(tile, e.Name);
            var label = Ps4Ui.Text(e.Kind == ProfileEntryKind.AddNew ? "New User" : e.Name, 24, FontWeight.SemiBold);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var captured = i;
            tile.PointerPressed += (_, ev) =>
            {
                if (!ev.GetCurrentPoint(tile).Properties.IsLeftButtonPressed || _stage != Stage.Users)
                    return;
                if (_index == captured)
                    Choose();
                else
                {
                    _index = captured;
                    Refresh();
                }
            };
            _rows.Add(tile);
            _cells.Add((tile, label));
            strip.Children.Add(new StackPanel { Spacing = 14, Children = { tile, label } });
        }

        if (_entries.Count == 0)
        {
            var empty = Ps4Ui.Text("No users yet. Add users or profiles in Settings → Profiles.", Ps4Tokens.BodySize, color: Ps4Tokens.TextSecondary);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            _usersStage.Children.Add(empty);
        }

        _press.HorizontalAlignment = HorizontalAlignment.Center;
        _press.VerticalAlignment = VerticalAlignment.Bottom;
        _press.Margin = new Thickness(0, 0, 0, 170);
        _usersStage.Children.Add(logo);
        _usersStage.Children.Add(head);
        _usersStage.Children.Add(strip);
        _usersStage.Children.Add(_press);
    }

    /// <summary>Frames the chosen user's tile in white.</summary>
    private void Refresh()
    {
        if (_entries.Count == 0)
            return;
        _index = Math.Clamp(_index, 0, _entries.Count - 1);
        var e = _entries[_index];
        _press.Text = e.Kind == ProfileEntryKind.AddNew ? InputPrompts.Press("FaceBottom") + " to add a new user" : InputPrompts.Press("FaceBottom") + " to sign in as " + e.Name;
        for (var i = 0; i < _cells.Count; i++)
        {
            var focused = i == _index;
            _cells[i].Ring.BorderThickness = new Thickness(focused ? 4 : 0);
            _cells[i].Ring.BoxShadow = focused ? new BoxShadows(new BoxShadow { Blur = 30, Color = Color.FromArgb(140, 255, 255, 255) }) : default;
            _cells[i].Ring.RenderTransform = Ps4Ui.Scale(focused ? 1.04 : 1.0);
            _cells[i].Label.Opacity = focused ? 1 : 0.75;
            _cells[i].Ring.ZIndex = focused ? 2 : 0;
        }
    }

    private void Move(int delta)
    {
        if (_entries.Count == 0)
            return;
        var next = Math.Clamp(_index + delta, 0, _entries.Count - 1);
        if (next == _index)
            return;
        _index = next;
        Refresh();
        Ps4Sounds.Moved();
    }

    private void Choose()
    {
        if (_entries.Count == 0)
            return;
        Ps4Sounds.Chosen();
        var entry = _entries[_index];
        var length = entry.Kind == ProfileEntryKind.User && _verifyPin is not null ? _pinLength?.Invoke(entry) ?? 0 : 0;
        if (length > 0)
        {
            ShowPin(entry, length);
            return;
        }

        Close();
        _choose(entry);
    }

    // ── PIN ──────────────────────────────────────────────────────────────────

    private void BuildPin()
    {
        _pinTitle.HorizontalAlignment = HorizontalAlignment.Center;
        _pinName.HorizontalAlignment = HorizontalAlignment.Center;
        _error.HorizontalAlignment = HorizontalAlignment.Center;
        var content = new StackPanel { Spacing = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 90, 0, 0) };
        content.Children.Add(_pinAvatarHost);
        content.Children.Add(_pinName);
        content.Children.Add(_pinTitle);
        content.Children.Add(_dots);
        content.Children.Add(_error);

        var pad = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        Ps4Focusable Key(string text, Action activate)
        {
            var label = Ps4Ui.Text(text, 36, FontWeight.SemiBold);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            var b = Ps4Ui.Smooth(new Border
            {
                Width = 120,
                Height = 76,
                CornerRadius = new CornerRadius(Ps4Tokens.CardRadius),
                Background = new SolidColorBrush(Ps4Tokens.Surface),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = label
            }, _motion);
            var f = new Ps4Focusable { Visual = b, Activate = activate, FocusScale = Ps4Tokens.FocusScale };
            b.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed)
                    return;
                _pad.FocusTo(f);
                activate();
            };
            return f;
        }

        var rows = new List<List<Ps4Focusable>>();
        for (var r = 0; r < 3; r++)
            rows.Add(Enumerable.Range(1 + r * 3, 3).Select(n => Key(n.ToString(), () => PressDigit(n.ToString()))).ToList());
        rows.Add(new List<Ps4Focusable> { Key("⌫", DeleteDigit), Key("0", () => PressDigit("0")), Key("✕", BackToUsers) });
        foreach (var row in rows)
        {
            _pad.AddRow(row);
            pad.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center }.With(row.Select(k => (Control)k.Visual)));
        }

        content.Children.Add(pad);
        _pinStage.Children.Add(content);
    }

    private void ShowPin(ProfilePickerEntry entry, int length)
    {
        _stage = Stage.Pin;
        _pinSize = Math.Clamp(length, 4, 8);
        _digits = string.Empty;
        _error.Text = string.Empty;
        _pinName.Text = entry.Name;
        _pinAvatarHost.Child = Ps4Ui.Avatar(Picture(entry), entry.Name, 120, GlyphOf(entry));
        _usersStage.IsVisible = false;
        _pinStage.IsVisible = true;
        BuildDots();
        _pad.Start(0, 0);
        _hints.Set(new Ps4HintsBar.Hint("Move", "Arrows", "Dpad"), new Ps4HintsBar.Hint("Select", "Enter", "FaceBottom"), new Ps4HintsBar.Hint("Back", "Esc", "FaceRight"));
    }

    private void BackToUsers()
    {
        _stage = Stage.Users;
        _digits = string.Empty;
        _pinStage.IsVisible = false;
        _usersStage.IsVisible = true;
        ShowUsersHints();
    }

    private void ShowUsersHints() =>
        _hints.Set(new Ps4HintsBar.Hint("Select", "Enter", "FaceBottom"), new Ps4HintsBar.Hint("Cancel", "Esc", "FaceRight"));

    private void BuildDots()
    {
        _dots.Children.Clear();
        for (var i = 0; i < _pinSize; i++)
        {
            var filled = i < _digits.Length;
            _dots.Children.Add(new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(3),
                Background = filled ? Brushes.White : Brushes.Transparent,
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(filled ? 0 : 3)
            });
        }
    }

    public void PressDigit(string digit)
    {
        if (_stage != Stage.Pin || _shaking || _digits.Length >= _pinSize)
            return;
        _digits += digit;
        _error.Text = string.Empty;
        BuildDots();
        if (_digits.Length < _pinSize)
            return;

        var entry = _entries[_index];
        if (_verifyPin?.Invoke(entry, _digits) == true)
        {
            Close();
            _choose(entry);
            return;
        }

        WrongPinCount++;
        _error.Text = "That PIN doesn't match. Try again.";
        _shaking = true;
        Ps4Ui.Shake(_dots, _motion, () =>
        {
            _shaking = false;
            _digits = string.Empty;
            BuildDots();
        });
        if (!_motion)
        {
            _shaking = false;
            _digits = string.Empty;
            BuildDots();
        }
    }

    private void DeleteDigit()
    {
        if (_stage != Stage.Pin || _shaking || _digits.Length == 0)
            return;
        _digits = _digits[..^1];
        BuildDots();
    }

    // ── input ────────────────────────────────────────────────────────────────

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_stage == Stage.Pin)
        {
            var handled = true;
            switch (e.Key)
            {
                case Key.Escape: BackToUsers(); break;
                case Key.Back: DeleteDigit(); break;
                case Key.Left: _pad.Move(-1, 0); break;
                case Key.Right: _pad.Move(1, 0); break;
                case Key.Up: _pad.Move(0, -1); break;
                case Key.Down: _pad.Move(0, 1); break;
                case Key.Enter or Key.Space: _pad.Activate(); break;
                case >= Key.D0 and <= Key.D9: PressDigit(((int)e.Key - (int)Key.D0).ToString()); break;
                case >= Key.NumPad0 and <= Key.NumPad9: PressDigit(((int)e.Key - (int)Key.NumPad0).ToString()); break;
                default: handled = false; break;
            }

            e.Handled = handled;
            return;
        }

        switch (e.Key)
        {
            case Key.Up or Key.Left: Move(-1); break;
            case Key.Down or Key.Right: Move(1); break;
            case Key.Enter or Key.Space: Choose(); break;
            case Key.Escape or Key.Back: Close(); break;
            default: return;
        }

        e.Handled = true;
    }

    private bool HandleButton(string key)
    {
        if (_stage == Stage.Pin)
        {
            switch (key)
            {
                case "DpadLeft": _pad.Move(-1, 0); return true;
                case "DpadRight": _pad.Move(1, 0); return true;
                case "DpadUp": _pad.Move(0, -1); return true;
                case "DpadDown": _pad.Move(0, 1); return true;
                case "FaceBottom": _pad.Activate(); return true;
                case "FaceLeft": DeleteDigit(); return true;
                case "FaceRight" or "Back": BackToUsers(); return true;
            }

            return false;
        }

        switch (key)
        {
            case "DpadUp" or "DpadLeft" or "LB": Move(-1); return true;
            case "DpadDown" or "DpadRight" or "RB": Move(1); return true;
            case "FaceBottom": Choose(); return true;
            case "FaceRight" or "Back" or "Start": Close(); return true;
        }

        return false;
    }
}
