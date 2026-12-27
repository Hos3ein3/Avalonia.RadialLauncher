using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Switch;

/// <summary>
/// Switch "Welcome back": the chosen profile's big picture and name on the left with a green Sign in button, the other users as a list at the
/// side. For a user that has a PIN, Sign in opens the PIN step: a title, four squares and a number pad; a wrong PIN shakes the squares sideways
/// (300 ms) and shows a red-ish message. Who can be chosen and what a choice does is decided by the caller (the same entries and callback as the
/// other themes' profile page); the PIN check is a hook, so any store of PINs can be plugged in.
/// </summary>
public sealed class SwitchLoginWindow : Window
{
    // the theme (light / dark) must be chosen before the fields below are built: they read its colours
    private readonly bool _themed = SwitchTokens.Prepare();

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
    private readonly TextBlock _name = SwitchUi.Text(string.Empty, 52, FontWeight.SemiBold);
    private readonly TextBlock _sub = SwitchUi.Text(string.Empty, SwitchTokens.BodySize, color: SwitchTokens.TextSecondary);
    private readonly Border _signIn;
    private readonly StackPanel _list = new() { Spacing = 8 };
    private readonly List<Border> _rows = new();
    private readonly SwitchFocusGrid _pad = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, Spacing = 24, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _pinTitle = SwitchUi.Text("Enter your PIN", SwitchTokens.TitleSize, FontWeight.SemiBold);
    private readonly TextBlock _pinName = SwitchUi.Text(string.Empty, SwitchTokens.BodySize, color: SwitchTokens.TextSecondary);
    private readonly TextBlock _error = SwitchUi.Text(string.Empty, SwitchTokens.BodySize, color: Color.Parse("#FF8A80"));
    private readonly Border _pinAvatarHost = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly SwitchHintsBar _hints = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 90, 30) };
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

    public SwitchLoginWindow(
        AppSettings settings,
        IReadOnlyList<ProfilePickerEntry> entries,
        Action<ProfilePickerEntry> choose,
        Func<ProfilePickerEntry, int>? pinLength = null,
        Func<ProfilePickerEntry, string, bool>? verifyPin = null)
    {
        SwitchTokens.Apply(settings);
        _entries = entries;
        _choose = choose;
        _pinLength = pinLength;
        _verifyPin = verifyPin;
        _motion = !settings.ReduceAnimation;
        var palette = ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch);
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
        FontFamily = new FontFamily(SwitchTokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        var signText = SwitchUi.Text("Sign in", SwitchTokens.BodySize + 2, FontWeight.SemiBold);
        signText.HorizontalAlignment = HorizontalAlignment.Center;
        _signIn = new Border
        {
            Width = 320,
            Height = 64,
            CornerRadius = new CornerRadius(SwitchTokens.CardRadius),
            Background = SwitchUi.AccentFill(),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(SwitchTokens.FocusOutline),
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
        Content = SwitchUi.Shell(_design, ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch).Top, ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch).Bottom);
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

    private readonly List<(Border Ring, TextBlock Label, TextBlock Sub)> _cells = new();
    private readonly TextBlock _press = SwitchUi.Text(InputPrompts.Press("FaceBottom") + " to sign in", 28, color: SwitchTokens.TextSecondary);

    /// <summary>
    /// "Select a user.": a panel across the lower half of the screen (the page stays visible above it), a thin line under the title, the profiles as
    /// square pictures with their name on a bar below, the chosen one framed in cyan, and a round "+" at the end for a new profile.
    /// </summary>
    private void BuildUsers()
    {
        var light = SwitchTokens.Light;
        var panel = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Height = 600,
            Background = new SolidColorBrush(light ? Color.Parse("#F0F0F2") : Color.Parse("#3C3C3C")),
            BoxShadow = new BoxShadows(new BoxShadow { Blur = 30, OffsetY = -4, Color = Color.FromArgb(60, 0, 0, 0) })
        };
        var title = SwitchUi.Text("Select a user.", 40, FontWeight.Normal);
        title.Margin = new Thickness(100, 0, 0, 0);
        title.VerticalAlignment = VerticalAlignment.Top;
        var topLine = new Border { Height = 2, Background = new SolidColorBrush(SwitchTokens.Ink(150)), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(45, 110, 45, 0) };
        var bottomLine = new Border { Height = 2, Background = new SolidColorBrush(SwitchTokens.Ink(150)), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(45, 0, 45, 106) };
        var panelHost = new Grid { VerticalAlignment = VerticalAlignment.Bottom, Height = 600 };
        title.Margin = new Thickness(100, 38, 0, 0);

        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 26, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 150, 0, 0) };
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var add = e.Kind == ProfileEntryKind.AddNew;
            var label = SwitchUi.Text(add ? "Add" : e.Name, 30, FontWeight.Normal);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.TextAlignment = TextAlignment.Center;
            var sub = SwitchUi.Text(add ? string.Empty : (e.IsActive ? "Signed in" : e.Subtitle), 20, color: SwitchTokens.TextSecondary);
            sub.HorizontalAlignment = HorizontalAlignment.Center;
            sub.IsVisible = false;
            Border ring;
            if (add)
            {
                ring = SwitchUi.Smooth(new Border
                {
                    Width = 120, Height = 120, CornerRadius = new CornerRadius(60), Margin = new Thickness(40, 90, 40, 0),
                    BorderBrush = new SolidColorBrush(SwitchTokens.Ink(190)), BorderThickness = new Thickness(4),
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Child = new TextBlock { Text = "+", FontSize = 76, FontWeight = FontWeight.Light, Foreground = new SolidColorBrush(SwitchTokens.Ink(200)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -8, 0, 0) }
                }, _motion);
            }
            else
            {
                var bar = new Border { Height = 74, Background = new SolidColorBrush(SwitchTokens.Light ? Colors.White : Color.Parse("#4A4A4A")), Child = label };
                label.VerticalAlignment = VerticalAlignment.Center;
                ring = SwitchUi.Smooth(new Border
                {
                    Width = 220, Height = 314,
                    Padding = new Thickness(6),
                    BorderBrush = new SolidColorBrush(SwitchTokens.Cyan), BorderThickness = new Thickness(0),
                    CornerRadius = new CornerRadius(4),
                    Cursor = new Cursor(StandardCursorType.Hand),
                    Child = new StackPanel { Children = { SwitchUi.SquareAvatar(Picture(e), e.Name, 208, GlyphOf(e)), bar } }
                }, _motion);
            }

            AutomationProperties.SetName(ring, e.Name);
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
            _cells.Add((ring, label, sub));
            strip.Children.Add(ring);
        }

        if (_entries.Count == 0)
        {
            var empty = SwitchUi.Text("No users yet. Add users or profiles in Settings → Profiles.", SwitchTokens.BodySize, color: SwitchTokens.TextSecondary);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            panelHost.Children.Add(empty);
        }

        _press.HorizontalAlignment = HorizontalAlignment.Left;
        _press.VerticalAlignment = VerticalAlignment.Bottom;
        _press.FontSize = 24;
        _press.Margin = new Thickness(100, 0, 0, 36);
        panelHost.Children.Add(panel);
        panelHost.Children.Add(title);
        panelHost.Children.Add(topLine);
        panelHost.Children.Add(bottomLine);
        panelHost.Children.Add(strip);
        panelHost.Children.Add(_press);
        _usersStage.Children.Add(panelHost);
    }

    /// <summary>The chosen profile is framed in cyan and lifted a little; the others stay flat.</summary>
    private void Refresh()
    {
        if (_entries.Count == 0)
            return;
        _index = Math.Clamp(_index, 0, _entries.Count - 1);
        var e = _entries[_index];
        _press.Text = e.Kind == ProfileEntryKind.AddNew ? InputPrompts.Press("FaceBottom") + " to create a new profile" : InputPrompts.Press("FaceBottom") + " to sign in as " + e.Name;
        for (var i = 0; i < _cells.Count; i++)
        {
            var focused = i == _index;
            var ring = _cells[i].Ring;
            if (_entries[i].Kind == ProfileEntryKind.AddNew)
                ring.BorderBrush = new SolidColorBrush(focused ? SwitchTokens.Cyan : SwitchTokens.Ink(190));
            else
                ring.BorderThickness = new Thickness(focused ? 6 : 0);
            ring.RenderTransform = SwitchUi.Scale(focused ? 1.06 : 1.0);
            ring.BoxShadow = focused ? new BoxShadows(new BoxShadow { Blur = 26, Color = Color.FromArgb(120, 0, 195, 227) }) : default;
            ring.ZIndex = focused ? 2 : 0;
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
        SwitchSounds.Moved();
    }

    private void Choose()
    {
        if (_entries.Count == 0)
            return;
        SwitchSounds.Chosen();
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
        SwitchFocusable Key(string text, Action activate)
        {
            var label = SwitchUi.Text(text, 36, FontWeight.SemiBold);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            var b = SwitchUi.Smooth(new Border
            {
                Width = 120,
                Height = 76,
                CornerRadius = new CornerRadius(SwitchTokens.CardRadius),
                Background = new SolidColorBrush(SwitchTokens.Surface),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = label
            }, _motion);
            var f = new SwitchFocusable { Visual = b, Activate = activate, FocusScale = SwitchTokens.FocusScale };
            b.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed)
                    return;
                _pad.FocusTo(f);
                activate();
            };
            return f;
        }

        var rows = new List<List<SwitchFocusable>>();
        for (var r = 0; r < 3; r++)
            rows.Add(Enumerable.Range(1 + r * 3, 3).Select(n => Key(n.ToString(), () => PressDigit(n.ToString()))).ToList());
        rows.Add(new List<SwitchFocusable> { Key("⌫", DeleteDigit), Key("0", () => PressDigit("0")), Key("✕", BackToUsers) });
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
        _pinAvatarHost.Child = SwitchUi.Avatar(Picture(entry), entry.Name, 120, GlyphOf(entry));
        _usersStage.IsVisible = false;
        _pinStage.IsVisible = true;
        BuildDots();
        _pad.Start(0, 0);
        _hints.Set(new SwitchHintsBar.Hint("Move", "Arrows", "Dpad"), new SwitchHintsBar.Hint("Select", "Enter", "FaceBottom"), new SwitchHintsBar.Hint("Back", "Esc", "FaceRight"));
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
        _hints.Set(new SwitchHintsBar.Hint("Select", "Enter", "FaceBottom"), new SwitchHintsBar.Hint("Back", "Esc", "FaceRight"));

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
        SwitchUi.Shake(_dots, _motion, () =>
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
