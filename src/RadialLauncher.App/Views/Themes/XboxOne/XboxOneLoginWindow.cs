using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.XboxOne;

/// <summary>
/// Xbox "Welcome back": the chosen profile's big picture and name on the left with a green Sign in button, the other users as a list at the
/// side. For a user that has a PIN, Sign in opens the PIN step: a title, four squares and a number pad; a wrong PIN shakes the squares sideways
/// (300 ms) and shows a red-ish message. Who can be chosen and what a choice does is decided by the caller (the same entries and callback as the
/// other themes' profile page); the PIN check is a hook, so any store of PINs can be plugged in.
/// </summary>
public sealed class XboxOneLoginWindow : Window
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
    private readonly TextBlock _name = XboxOneUi.Text(string.Empty, 52, FontWeight.SemiBold);
    private readonly TextBlock _sub = XboxOneUi.Text(string.Empty, XboxOneTokens.BodySize, color: XboxOneTokens.TextSecondary);
    private readonly Border _signIn;
    private readonly StackPanel _list = new() { Spacing = 8 };
    private readonly List<Border> _rows = new();
    private readonly XboxOneFocusGrid _pad = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, Spacing = 24, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _pinTitle = XboxOneUi.Text("Enter your PIN", XboxOneTokens.TitleSize, FontWeight.SemiBold);
    private readonly TextBlock _pinName = XboxOneUi.Text(string.Empty, XboxOneTokens.BodySize, color: XboxOneTokens.TextSecondary);
    private readonly TextBlock _error = XboxOneUi.Text(string.Empty, XboxOneTokens.BodySize, color: Color.Parse("#FF8A80"));
    private readonly Border _pinAvatarHost = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly XboxOneHintsBar _hints = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 36), Ink = Brushes.White };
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

    public XboxOneLoginWindow(
        AppSettings settings,
        IReadOnlyList<ProfilePickerEntry> entries,
        Action<ProfilePickerEntry> choose,
        Func<ProfilePickerEntry, int>? pinLength = null,
        Func<ProfilePickerEntry, string, bool>? verifyPin = null)
    {
        Ps5Tokens.Use(XboxOneTokens.Theme);
        _entries = entries;
        _choose = choose;
        _pinLength = pinLength;
        _verifyPin = verifyPin;
        _motion = !settings.ReduceAnimation;
        var palette = ProfilePalette.For(settings, MenuStyleMode.XboxOne);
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
        FontFamily = new FontFamily(XboxOneTokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        var signText = XboxOneUi.Text("Sign in", XboxOneTokens.BodySize + 2, FontWeight.SemiBold);
        signText.HorizontalAlignment = HorizontalAlignment.Center;
        _signIn = new Border
        {
            Width = 320,
            Height = 64,
            CornerRadius = new CornerRadius(XboxOneTokens.CardRadius),
            Background = new SolidColorBrush(XboxOneTokens.Green),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(XboxOneTokens.FocusOutline),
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
        Content = XboxOneUi.Shell(_design, ProfilePalette.For(settings, MenuStyleMode.XboxOne).Top, ProfilePalette.For(settings, MenuStyleMode.XboxOne).Bottom);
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
    private readonly TextBlock _press = XboxOneUi.Text(InputPrompts.Press("FaceBottom") + " to sign in", 28, color: XboxOneTokens.TextSecondary);

    /// <summary>"Who's playing today?": a row of big round pictures with their names under them; the chosen one has a bright green ring.</summary>
    private void BuildUsers()
    {
        var title = XboxOneUi.Text("Who's playing today?", 64, FontWeight.Light);
        title.HorizontalAlignment = HorizontalAlignment.Left;
        title.Margin = new Thickness(150, 150, 0, 0);
        title.VerticalAlignment = VerticalAlignment.Top;

        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 90, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var ring = XboxOneUi.Smooth(new Border
            {
                Width = 236,
                Height = 236,
                CornerRadius = new CornerRadius(118),
                Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(XboxOneTokens.BrightGreen),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = XboxOneUi.Avatar(Picture(e), e.Name, 212, GlyphOf(e))
            }, _motion);
            AutomationProperties.SetName(ring, e.Name);
            var label = XboxOneUi.Text(e.Kind == ProfileEntryKind.AddNew ? "Add new" : e.Name, 28, FontWeight.SemiBold);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var captured = i;
            ring.PointerPressed += (_, ev) =>
            {
                if (!ev.GetCurrentPoint(ring).Properties.IsLeftButtonPressed || _stage != Stage.Users)
                    return;
                if (_index == captured)
                    Choose();
                else
                {
                    _index = captured;
                    Refresh();
                }
            };
            _rows.Add(ring);
            _cells.Add((ring, label));
            strip.Children.Add(new StackPanel { Spacing = 18, Children = { ring, label } });
        }

        if (_entries.Count == 0)
        {
            var empty = XboxOneUi.Text("No users yet. Add users or profiles in Settings → Profiles.", XboxOneTokens.BodySize, color: XboxOneTokens.TextSecondary);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            _usersStage.Children.Add(empty);
        }

        _press.HorizontalAlignment = HorizontalAlignment.Center;
        _press.VerticalAlignment = VerticalAlignment.Bottom;
        _press.Margin = new Thickness(0, 0, 0, 170);
        _usersStage.Children.Add(title);
        _usersStage.Children.Add(strip);
        _usersStage.Children.Add(_press);
    }

    /// <summary>Frames the chosen user's picture with the green ring.</summary>
    private void Refresh()
    {
        if (_entries.Count == 0)
            return;
        _index = Math.Clamp(_index, 0, _entries.Count - 1);
        var e = _entries[_index];
        _press.Text = e.Kind == ProfileEntryKind.AddNew ? InputPrompts.Press("FaceBottom") + " to add a new profile" : InputPrompts.Press("FaceBottom") + " to sign in as " + e.Name;
        for (var i = 0; i < _cells.Count; i++)
        {
            var focused = i == _index;
            _cells[i].Ring.BorderThickness = new Thickness(focused ? 7 : 0);
            _cells[i].Ring.Background = new SolidColorBrush(focused ? Color.FromArgb(110, 255, 255, 255) : Color.FromArgb(60, 255, 255, 255));
            _cells[i].Ring.RenderTransform = XboxOneUi.Scale(focused ? 1.06 : 1.0);
            _cells[i].Label.Opacity = focused ? 1 : 0.7;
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
        XboxOneSounds.Moved();
    }

    private void Choose()
    {
        if (_entries.Count == 0)
            return;
        XboxOneSounds.Chosen();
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
        XboxOneFocusable Key(string text, Action activate)
        {
            var label = XboxOneUi.Text(text, 36, FontWeight.SemiBold);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            var b = XboxOneUi.Smooth(new Border
            {
                Width = 120,
                Height = 76,
                CornerRadius = new CornerRadius(XboxOneTokens.CardRadius),
                Background = new SolidColorBrush(XboxOneTokens.Surface),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = label
            }, _motion);
            var f = new XboxOneFocusable { Visual = b, Activate = activate, FocusScale = XboxOneTokens.FocusScale };
            b.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed)
                    return;
                _pad.FocusTo(f);
                activate();
            };
            return f;
        }

        var rows = new List<List<XboxOneFocusable>>();
        for (var r = 0; r < 3; r++)
            rows.Add(Enumerable.Range(1 + r * 3, 3).Select(n => Key(n.ToString(), () => PressDigit(n.ToString()))).ToList());
        rows.Add(new List<XboxOneFocusable> { Key("⌫", DeleteDigit), Key("0", () => PressDigit("0")), Key("✕", BackToUsers) });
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
        _pinAvatarHost.Child = XboxOneUi.Avatar(Picture(entry), entry.Name, 120, GlyphOf(entry));
        _usersStage.IsVisible = false;
        _pinStage.IsVisible = true;
        BuildDots();
        _pad.Start(0, 0);
        _hints.Set(new XboxOneHintsBar.Hint("Move", "Arrows", "Dpad"), new XboxOneHintsBar.Hint("Enter", "Enter", "FaceBottom"), new XboxOneHintsBar.Hint("Back", "Esc", "FaceRight"));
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
        _hints.Set(new XboxOneHintsBar.Hint("Select", "Enter", "FaceBottom"), new XboxOneHintsBar.Hint("Switch user", "↑ ↓", "Dpad"), new XboxOneHintsBar.Hint("Close", "Esc", "FaceRight"));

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
        XboxOneUi.Shake(_dots, _motion, () =>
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
