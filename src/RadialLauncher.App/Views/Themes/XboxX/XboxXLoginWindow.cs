using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.XboxX;

/// <summary>
/// Xbox "Welcome back": the chosen profile's big picture and name on the left with a green Sign in button, the other users as a list at the
/// side. For a user that has a PIN, Sign in opens the PIN step: a title, four squares and a number pad; a wrong PIN shakes the squares sideways
/// (300 ms) and shows a red-ish message. Who can be chosen and what a choice does is decided by the caller (the same entries and callback as the
/// other themes' profile page); the PIN check is a hook, so any store of PINs can be plugged in.
/// </summary>
public sealed class XboxXLoginWindow : Window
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
    private readonly TextBlock _name = Ps5Ui.Text(string.Empty, 52, FontWeight.SemiBold);
    private readonly TextBlock _sub = Ps5Ui.Text(string.Empty, XboxXTokens.BodySize, color: XboxXTokens.TextSecondary);
    private readonly Border _signIn;
    private readonly StackPanel _list = new() { Spacing = 8 };
    private readonly List<Border> _rows = new();
    private readonly Ps5FocusGrid _pad = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, Spacing = 24, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _pinTitle = Ps5Ui.Text("Enter your PIN", XboxXTokens.TitleSize, FontWeight.SemiBold);
    private readonly TextBlock _pinName = Ps5Ui.Text(string.Empty, XboxXTokens.BodySize, color: XboxXTokens.TextSecondary);
    private readonly TextBlock _error = Ps5Ui.Text(string.Empty, XboxXTokens.BodySize, color: Color.Parse("#FF8A80"));
    private readonly Border _pinAvatarHost = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Ps5HintsBar _hints = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 36), Ink = Brushes.White };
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

    public XboxXLoginWindow(
        AppSettings settings,
        IReadOnlyList<ProfilePickerEntry> entries,
        Action<ProfilePickerEntry> choose,
        Func<ProfilePickerEntry, int>? pinLength = null,
        Func<ProfilePickerEntry, string, bool>? verifyPin = null)
    {
        Ps5Tokens.Use(XboxXTokens.Theme);
        _entries = entries;
        _choose = choose;
        _pinLength = pinLength;
        _verifyPin = verifyPin;
        _motion = !settings.ReduceAnimation;
        var palette = ProfilePalette.For(settings, MenuStyleMode.XboxSeriesX);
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
        FontFamily = new FontFamily(XboxXTokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        var signText = Ps5Ui.Text("Sign in", XboxXTokens.BodySize + 2, FontWeight.SemiBold);
        signText.HorizontalAlignment = HorizontalAlignment.Center;
        _signIn = new Border
        {
            Width = 320,
            Height = 64,
            CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
            Background = new SolidColorBrush(XboxXTokens.Green),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(XboxXTokens.FocusOutline),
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
        Content = Ps5Ui.Shell(_design, palette.Top, palette.Bottom);
        ShowUsersHints();
        Refresh();

        KeyDown += OnKey;
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) => Activate();
        Closed += (_, _) =>
        {
            foreach (var bmp in _images.Values)
                bmp?.Dispose();
        };
    }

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

    private void BuildUsers()
    {
        _name.HorizontalAlignment = HorizontalAlignment.Center;
        _sub.HorizontalAlignment = HorizontalAlignment.Center;
        var welcome = Ps5Ui.Text("Welcome back", XboxXTokens.TitleSize, FontWeight.Normal, XboxXTokens.BrightGreen);
        welcome.HorizontalAlignment = HorizontalAlignment.Center;
        var left = new StackPanel
        {
            Width = 760,
            Spacing = 22,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(120, -40, 0, 0),
            Children = { welcome, _bigAvatarHost, _name, _sub, new Border { Height = 14 }, new Border { HorizontalAlignment = HorizontalAlignment.Center, Child = _signIn } }
        };

        var heading = Ps5Ui.Text("Switch user", XboxXTokens.BodySize + 2, FontWeight.SemiBold, XboxXTokens.TextSecondary);
        var side = new StackPanel
        {
            Width = 620,
            Spacing = 16,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 140, 0),
            Children = { heading, _list }
        };

        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var line = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 20,
                Children =
                {
                    Ps5Ui.Avatar(Picture(e), e.Name, 72, GlyphOf(e)),
                    new StackPanel
                    {
                        VerticalAlignment = VerticalAlignment.Center,
                        Children = { Ps5Ui.Text(e.Name, XboxXTokens.BodySize + 2, FontWeight.SemiBold), Ps5Ui.Text(e.IsActive ? "In use" : e.Subtitle, XboxXTokens.SmallSize - 2, color: XboxXTokens.TextSecondary) }
                    }
                }
            };
            var row = Ps5Ui.Smooth(new Border
            {
                Padding = new Thickness(16, 12),
                CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
                Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = line
            }, _motion);
            AutomationProperties.SetName(row, e.Name);
            var captured = i;
            row.PointerPressed += (_, ev) =>
            {
                if (!ev.GetCurrentPoint(row).Properties.IsLeftButtonPressed || _stage != Stage.Users)
                    return;
                if (_index == captured)
                    Choose();
                else
                {
                    _index = captured;
                    Refresh();
                }
            };
            _rows.Add(row);
            _list.Children.Add(row);
        }

        if (_entries.Count == 0)
        {
            var empty = Ps5Ui.Text("No users yet. Add users or profiles in Settings → Profiles.", XboxXTokens.BodySize, color: XboxXTokens.TextSecondary);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            _usersStage.Children.Add(empty);
        }

        _usersStage.Children.Add(left);
        _usersStage.Children.Add(side);
    }

    /// <summary>Shows the chosen user big on the left and frames them in the list.</summary>
    private void Refresh()
    {
        if (_entries.Count == 0)
            return;
        var e = _entries[Math.Clamp(_index, 0, _entries.Count - 1)];
        _bigAvatarHost.Child = Ps5Ui.Avatar(Picture(e), e.Name, 280, GlyphOf(e));
        _name.Text = e.Name;
        _sub.Text = e.Kind == ProfileEntryKind.AddNew ? "Add a new profile" : e.IsActive ? "Signed in on this device" : e.Subtitle;
        for (var i = 0; i < _rows.Count; i++)
        {
            var focused = i == _index;
            _rows[i].BorderThickness = new Thickness(focused ? XboxXTokens.FocusOutline : 0);
            _rows[i].Background = new SolidColorBrush(focused ? Color.FromArgb(110, 255, 255, 255) : Color.FromArgb(40, 255, 255, 255));
            _rows[i].RenderTransform = Ps5Ui.Scale(focused ? XboxXTokens.FocusScale : 1.0);
            _rows[i].ZIndex = focused ? 2 : 0;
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
        Ps5Sounds.Moved();
    }

    private void Choose()
    {
        if (_entries.Count == 0)
            return;
        Ps5Sounds.Chosen();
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
        Ps5Focusable Key(string text, Action activate)
        {
            var label = Ps5Ui.Text(text, 36, FontWeight.SemiBold);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            var b = Ps5Ui.Smooth(new Border
            {
                Width = 120,
                Height = 76,
                CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
                Background = new SolidColorBrush(XboxXTokens.Surface),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = label
            }, _motion);
            var f = new Ps5Focusable { Visual = b, Activate = activate, FocusScale = XboxXTokens.FocusScale };
            b.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed)
                    return;
                _pad.FocusTo(f);
                activate();
            };
            return f;
        }

        var rows = new List<List<Ps5Focusable>>();
        for (var r = 0; r < 3; r++)
            rows.Add(Enumerable.Range(1 + r * 3, 3).Select(n => Key(n.ToString(), () => PressDigit(n.ToString()))).ToList());
        rows.Add(new List<Ps5Focusable> { Key("⌫", DeleteDigit), Key("0", () => PressDigit("0")), Key("✕", BackToUsers) });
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
        _pinAvatarHost.Child = Ps5Ui.Avatar(Picture(entry), entry.Name, 120, GlyphOf(entry));
        _usersStage.IsVisible = false;
        _pinStage.IsVisible = true;
        BuildDots();
        _pad.Start(0, 0);
        _hints.Set(new Ps5HintsBar.Hint("Move", "Arrows", "Dpad"), new Ps5HintsBar.Hint("Enter", "Enter", "FaceBottom"), new Ps5HintsBar.Hint("Back", "Esc", "FaceRight"));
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
        _hints.Set(new Ps5HintsBar.Hint("Select", "Enter", "FaceBottom"), new Ps5HintsBar.Hint("Switch user", "↑ ↓", "Dpad"), new Ps5HintsBar.Hint("Close", "Esc", "FaceRight"));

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
        Ps5Ui.Shake(_dots, _motion, () =>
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
