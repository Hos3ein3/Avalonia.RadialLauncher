using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.PS5;

/// <summary>
/// PlayStation 5 "Who's using this controller?": a centred row of large round pictures (the focused one grows with a white ring, the others dim),
/// then, for a user that has a PIN, a PIN page with four dots and a number pad that shakes on a wrong PIN.
/// Who can be chosen and what a choice does is decided by the caller (the same entries and callback as the other themes' profile page);
/// the PIN check is a hook, so any store of PINs can be plugged in.
/// </summary>
public sealed class Ps5LoginWindow : Window
{
    private enum Stage { Users, Pin }

    private const double ItemWidth = 280;
    private const double AvatarSize = 160;
    private const double FocusGrow = 1.15;
    private const double DimOpacity = 0.55;

    private readonly IReadOnlyList<ProfilePickerEntry> _entries;
    private readonly Action<ProfilePickerEntry> _choose;
    private readonly Func<ProfilePickerEntry, int>? _pinLength;
    private readonly Func<ProfilePickerEntry, string, bool>? _verifyPin;
    private readonly bool _motion;

    private readonly Grid _design = new();
    private readonly Grid _usersStage = new();
    private readonly Grid _pinStage = new() { IsVisible = false, Opacity = 0 };
    private readonly TextBlock _title = Ps5Ui.Text("Who's using this controller?", 56, FontWeight.SemiBold);
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    private readonly List<Border> _items = new();
    private readonly Ps5FocusGrid _pad = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, Spacing = 28, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _pinPrompt = Ps5Ui.Text("Enter your PIN", 40, FontWeight.SemiBold);
    private readonly TextBlock _pinName = Ps5Ui.Text(string.Empty, 30, color: Ps5Tokens.TextSecondary);
    private readonly Border _pinAvatarHost = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Ps5HintsBar _hints = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 40) };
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

    public Ps5LoginWindow(
        AppSettings settings,
        IReadOnlyList<ProfilePickerEntry> entries,
        Action<ProfilePickerEntry> choose,
        Func<ProfilePickerEntry, int>? pinLength = null,
        Func<ProfilePickerEntry, string, bool>? verifyPin = null)
    {
        Ps5Tokens.Use(ThemeTokens.PlayStation5);
        _entries = entries;
        _choose = choose;
        _pinLength = pinLength;
        _verifyPin = verifyPin;
        _motion = !settings.ReduceAnimation;
        var palette = ProfilePalette.For(settings, Ps5Tokens.Style);
        _index = Math.Max(0, entries.ToList().FindIndex(e => e.IsActive));

        Title = "RadialLauncher — choose user";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(palette.Bottom);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        FontFamily = new FontFamily(Ps5Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        BuildUsers();
        BuildPin();
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _title.VerticalAlignment = VerticalAlignment.Top;
        _title.Margin = new Thickness(0, 150, 0, 0);
        _hints.Ink = Brushes.White;
        _design.Children.Add(_title);
        _design.Children.Add(_usersStage);
        _design.Children.Add(_pinStage);
        _design.Children.Add(_hints);
        Content = Ps5Ui.Shell(_design, palette.Top, palette.Bottom);
        ShowUsersHints();
        Refresh(animate: false);

        KeyDown += OnKey;
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) => Activate();
        Closed += (_, _) =>
        {
            foreach (var bmp in _images.Values)
                bmp?.Dispose();
        };
    }

    // ── user pick ────────────────────────────────────────────────────────────

    private Avalonia.Media.Imaging.Bitmap? Picture(ProfilePickerEntry e)
    {
        if (string.IsNullOrWhiteSpace(e.ImagePath))
            return null;
        if (_images.TryGetValue(e.ImagePath, out var cached))
            return cached;
        return _images[e.ImagePath] = ProfilePictureStore.Load(e.ImagePath, 512);
    }

    private void BuildUsers()
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var glyph = e.Kind == ProfileEntryKind.AddNew ? "+" : e.Kind == ProfileEntryKind.Automatic ? "A" : null;
            var ring = new Border
            {
                Width = AvatarSize + 16,
                Height = AvatarSize + 16,
                CornerRadius = new CornerRadius((AvatarSize + 16) / 2),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(6),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = Ps5Ui.Avatar(Picture(e), e.Name, AvatarSize, glyph)
            };
            var name = Ps5Ui.Text(e.Name, 32, FontWeight.SemiBold);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.MaxWidth = ItemWidth - 20;
            var sub = Ps5Ui.Text(e.IsActive ? "In use" : e.Kind == ProfileEntryKind.Look ? "Look" : string.Empty, 24, color: Ps5Tokens.TextSecondary);
            sub.HorizontalAlignment = HorizontalAlignment.Center;

            var item = Ps5Ui.Smooth(new Border
            {
                Width = ItemWidth,
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new StackPanel { Spacing = 16, Children = { ring, name, sub } }
            }, _motion);
            AutomationProperties.SetName(item, e.Name);
            var captured = i;
            item.PointerPressed += (_, ev) =>
            {
                if (!ev.GetCurrentPoint(item).Properties.IsLeftButtonPressed || _stage != Stage.Users)
                    return;
                if (_index == captured)
                    Choose();
                else
                {
                    _index = captured;
                    Refresh(animate: true);
                }
            };
            _items.Add(item);
            _row.Children.Add(item);
        }

        _row.Margin = new Thickness(0, 60, 0, 0);
        _row.RenderTransformOrigin = RelativePoint.TopLeft;
        _usersStage.Children.Add(_row);
        _usersStage.Transitions = _motion ? new Avalonia.Animation.Transitions { new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = Ps5Tokens.Appear } } : null;
        if (_entries.Count == 0)
        {
            var empty = Ps5Ui.Text("No users yet. Add users or profiles in Settings → Profiles.", Ps5Tokens.BodySize, color: Ps5Tokens.TextSecondary);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            _usersStage.Children.Add(empty);
        }
    }

    /// <summary>Centres the row on the focused user when there are more than fit; draws the focus ring, the growth and the dimming.</summary>
    private void Refresh(bool animate)
    {
        var total = _entries.Count * ItemWidth;
        var x = total <= Ps5Ui.DesignWidth - 220
            ? (Ps5Ui.DesignWidth - total) / 2
            : Math.Clamp(Ps5Ui.DesignWidth / 2 - (_index + 0.5) * ItemWidth, Ps5Ui.DesignWidth - total - 110, 110);
        if (_motion && animate && _row.Transitions is null)
            _row.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = Ps5Tokens.Move, Easing = new Avalonia.Animation.Easings.CubicEaseOut() } };
        _row.RenderTransform = Ps5Ui.Translate(x, 0);

        for (var i = 0; i < _items.Count; i++)
        {
            var focused = i == _index;
            var item = _items[i];
            item.Opacity = focused ? 1 : DimOpacity;
            item.RenderTransform = Ps5Ui.Scale(focused ? FocusGrow : 1.0);
            item.ZIndex = focused ? 2 : 0;
            if (item.Child is StackPanel { Children: [Border ring, ..] })
            {
                ring.BorderThickness = new Thickness(focused ? 5 : 0);
                ring.BoxShadow = focused ? new BoxShadows(new BoxShadow { Blur = 36, Color = Color.FromArgb(150, 255, 255, 255) }) : default;
            }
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
        Refresh(animate: true);
    }

    private void Choose()
    {
        if (_entries.Count == 0)
            return;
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
        var content = new StackPanel { Spacing = 26, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 120, 0, 0) };
        _pinPrompt.HorizontalAlignment = HorizontalAlignment.Center;
        _pinName.HorizontalAlignment = HorizontalAlignment.Center;
        content.Children.Add(_pinAvatarHost);
        content.Children.Add(_pinName);
        content.Children.Add(_pinPrompt);
        content.Children.Add(new Border { Height = 10 });
        content.Children.Add(_dots);

        // number pad: 3 columns; the last row has delete, 0 and back to the users
        var pad = new StackPanel { Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 24, 0, 0) };
        Ps5Focusable Key(string text, Action activate)
        {
            var label = Ps5Ui.Text(text, 38, FontWeight.SemiBold);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            var b = Ps5Ui.Smooth(new Border
            {
                Width = 120,
                Height = 84,
                CornerRadius = new CornerRadius(Ps5Tokens.CardRadius),
                Background = new SolidColorBrush(Ps5Tokens.Surface),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = label
            }, _motion);
            var f = new Ps5Focusable { Visual = b, Activate = activate, FocusScale = 1.08 };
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
            pad.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center }.With(row.Select(k => (Control)k.Visual)));
        }

        content.Children.Add(pad);
        _pinStage.Children.Add(content);
        _pinStage.Transitions = _motion ? new Avalonia.Animation.Transitions { new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = Ps5Tokens.Appear } } : null;
    }

    private void ShowPin(ProfilePickerEntry entry, int length)
    {
        _stage = Stage.Pin;
        _pinSize = Math.Clamp(length, 4, 8);
        _digits = string.Empty;
        _pinName.Text = entry.Name;
        _pinAvatarHost.Child = Ps5Ui.Avatar(Picture(entry), entry.Name, 120);
        _title.Opacity = 0;
        _usersStage.Opacity = 0;
        _usersStage.IsHitTestVisible = false;
        _pinStage.IsVisible = true;
        _pinStage.Opacity = 1;
        BuildDots();
        _pad.Start(0, 0);
        _hints.Set(new Ps5HintsBar.Hint("Move", "← ↑ ↓ →", "Dpad"), new Ps5HintsBar.Hint("Enter", "Enter", "FaceBottom"), new Ps5HintsBar.Hint("Back", "Esc", "FaceRight"));
    }

    private void BackToUsers()
    {
        _stage = Stage.Users;
        _digits = string.Empty;
        _pinStage.Opacity = 0;
        _pinStage.IsVisible = false;
        _title.Opacity = 1;
        _usersStage.Opacity = 1;
        _usersStage.IsHitTestVisible = true;
        ShowUsersHints();
    }

    private void ShowUsersHints() =>
        _hints.Set(new Ps5HintsBar.Hint("Choose", "← →", "Dpad"), new Ps5HintsBar.Hint("Select", "Enter", "FaceBottom"), new Ps5HintsBar.Hint("Close", "Esc", "FaceRight"));

    private void BuildDots()
    {
        _dots.Children.Clear();
        for (var i = 0; i < _pinSize; i++)
        {
            var filled = i < _digits.Length;
            _dots.Children.Add(new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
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
            case Key.Left or Key.Up: Move(-1); break;
            case Key.Right or Key.Down: Move(1); break;
            case Key.Enter or Key.Space: Choose(); break;
            case Key.Escape or Key.Back: Close(); break;
            default: return;
        }

        e.Handled = true;
    }

    // controller: A chooses / presses, B goes back (closes from the user row), D-pad and bumpers move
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
            case "DpadLeft" or "DpadUp" or "LB": Move(-1); return true;
            case "DpadRight" or "DpadDown" or "RB": Move(1); return true;
            case "FaceBottom": Choose(); return true;
            case "FaceRight" or "Back" or "Start": Close(); return true;
        }

        return false;
    }
}
