using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

public enum ProfileEntryKind { User, Look, Automatic, AddNew }

/// <summary>One choice on the profile switch page.</summary>
public sealed record ProfilePickerEntry(ProfileEntryKind Kind, string Id, string Name, string? ImagePath, bool IsActive, string Subtitle);

/// <summary>The page layouts: each theme gets the one that matches its menu.</summary>
public enum ProfilePageLayout { Row, Mosaic, Bar, Sidebar, TopTabs, Radial }

/// <summary>
/// "Who is using this?" - the profile switch page. Its look follows the menu style in use (colours of the console / launcher, layout of the family),
/// it is a full-screen page like the menus, and works with the keyboard, the mouse and the controller.
/// </summary>
public sealed class ProfilePickerWindow : Window
{
    private readonly IReadOnlyList<ProfilePickerEntry> _entries;
    private readonly MenuStyleMode _style;
    private readonly ProfilePageLayout _layout;
    private readonly Action<ProfilePickerEntry> _choose;
    private readonly ProfilePalette _p;
    private readonly Border _root = new();
    private int _index;
    private readonly Dictionary<string, Bitmap?> _images = new();

    public ProfilePageLayout Layout => _layout;
    public int SelectedIndex => _index;

    public static ProfilePageLayout LayoutFor(MenuStyleMode style) => style switch
    {
        MenuStyleMode.PlayStation5 or MenuStyleMode.PlayStation4 or MenuStyleMode.Carousel => ProfilePageLayout.Row,
        MenuStyleMode.XboxOne or MenuStyleMode.Xbox360 or MenuStyleMode.Windows8Tiles => ProfilePageLayout.Mosaic,
        MenuStyleMode.PlayStation3 or MenuStyleMode.DockBar => ProfilePageLayout.Bar,
        MenuStyleMode.XboxApp or MenuStyleMode.EpicGames or MenuStyleMode.GogGalaxy or MenuStyleMode.EaApp or MenuStyleMode.BattleNet or MenuStyleMode.Classic => ProfilePageLayout.Sidebar,
        MenuStyleMode.SteamBigPicture or MenuStyleMode.RockstarLauncher or MenuStyleMode.UbisoftConnect or MenuStyleMode.Spotlight => ProfilePageLayout.TopTabs,
        _ => ProfilePageLayout.Radial
    };

    public ProfilePickerWindow(AppSettings settings, MenuStyleMode style, IReadOnlyList<ProfilePickerEntry> entries, Action<ProfilePickerEntry> choose)
    {
        _entries = entries;
        _style = style;
        _layout = LayoutFor(style);
        _choose = choose;
        _p = ProfilePalette.For(settings, style);
        _index = Math.Max(0, entries.ToList().FindIndex(e => e.IsActive));

        Title = "RadialLauncher — choose profile";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(_p.Bottom);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);
        Content = _root;
        Build();

        KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Left: Move(-1, 0); break;
                case Key.Right: Move(1, 0); break;
                case Key.Up: Move(0, -1); break;
                case Key.Down: Move(0, 1); break;
                case Key.Enter or Key.Space: Choose(); break;
                case Key.Escape or Key.Back: Close(); break;
                default: return;
            }

            e.Handled = true;
        };
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) => Activate();
    }

    // ── controller (A chooses, B closes, D-pad / stick move) ──
    private bool HandleButton(string key)
    {
        switch (key)
        {
            case "DpadLeft": Move(-1, 0); return true;
            case "DpadRight": Move(1, 0); return true;
            case "DpadUp": Move(0, -1); return true;
            case "DpadDown": Move(0, 1); return true;
            case "LB": Move(-1, 0); return true;
            case "RB": Move(1, 0); return true;
            case "FaceBottom": Choose(); return true;
            case "FaceRight" or "Back" or "Start": Close(); return true;
        }

        return false;
    }

    private void Move(int dx, int dy)
    {
        if (_entries.Count == 0)
            return;
        // vertical lists (sidebar) move with up / down, everything else with left / right; the other axis also works as next / previous
        var step = _layout == ProfilePageLayout.Sidebar ? (dy != 0 ? dy : dx) : (dx != 0 ? dx : dy);
        _index = (_index + step + _entries.Count) % _entries.Count;
        Build();
    }

    private void Choose()
    {
        if (_entries.Count == 0)
            return;
        var entry = _entries[_index];
        Close();
        _choose(entry);
    }

    // ── drawing ──
    private Bitmap? Image(ProfilePickerEntry e)
    {
        if (string.IsNullOrWhiteSpace(e.ImagePath) || !File.Exists(e.ImagePath))
            return null;
        if (_images.TryGetValue(e.ImagePath, out var cached))
            return cached;
        try
        {
            using var fs = File.OpenRead(e.ImagePath);
            return _images[e.ImagePath] = Bitmap.DecodeToWidth(fs, 512);
        }
        catch { return _images[e.ImagePath] = null; }
    }

    private static string Initials(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? "?" : parts.Length == 1 ? parts[0][..1].ToUpperInvariant() : (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
    }

    private static Color ColorFor(string name)
    {
        var h = Math.Abs(name.Aggregate(17, (a, c) => (a * 31) + c)) % 360;
        // simple HSV(h, .55, .75)
        double s = .55, v = .75, c2 = v * s, x = c2 * (1 - Math.Abs((h / 60.0 % 2) - 1)), m = v - c2;
        var (r, g, b) = h switch { < 60 => (c2, x, 0.0), < 120 => (x, c2, 0.0), < 180 => (0.0, c2, x), < 240 => (0.0, x, c2), < 300 => (x, 0.0, c2), _ => (c2, 0.0, x) };
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }

    /// <summary>The profile picture: the user's image, or their initials on a coloured shape.</summary>
    private Control Avatar(ProfilePickerEntry e, double size, bool circle)
    {
        var radius = circle ? size / 2 : Math.Min(_p.Radius, size / 3);
        var host = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), ClipToBounds = true };
        if (Image(e) is { } bmp)
        {
            host.Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill };
        }
        else
        {
            host.Background = new SolidColorBrush(e.Kind == ProfileEntryKind.AddNew ? Color.Parse("#3B4252") : e.Kind == ProfileEntryKind.Automatic ? Color.Parse("#4B5563") : ColorFor(e.Name));
            if (e.Kind == ProfileEntryKind.AddNew)
            {
                host.BorderBrush = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));
                host.BorderThickness = new Thickness(2);
            }
            host.Child = new TextBlock
            {
                Text = e.Kind == ProfileEntryKind.AddNew ? "+" : e.Kind == ProfileEntryKind.Automatic ? "A" : Initials(e.Name),
                FontSize = size * 0.38,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        return host;
    }

    private TextBlock Label(string text, double size, bool bold = false, double opacity = 1) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
        Foreground = new SolidColorBrush(_p.Text),
        Opacity = opacity,
        HorizontalAlignment = HorizontalAlignment.Center,
        TextAlignment = TextAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis
    };

    private Control Chip(ProfilePickerEntry e) => new Border
    {
        Background = new SolidColorBrush(_p.Accent),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(8, 2),
        HorizontalAlignment = HorizontalAlignment.Center,
        IsVisible = e.IsActive || e.Kind == ProfileEntryKind.Look,
        Child = new TextBlock { Text = e.IsActive ? "In use" : "Look", FontSize = 11, Foreground = Brushes.Black }
    };

    private void Build()
    {
        var h = Math.Max(Bounds.Height, 700);
        var ku = h / 900.0;
        _root.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(_p.Top, 0), new GradientStop(_p.Bottom, 1) }
        };
        var title = _style switch
        {
            MenuStyleMode.PlayStation5 or MenuStyleMode.PlayStation4 or MenuStyleMode.PlayStation3 => "Who's playing?",
            MenuStyleMode.XboxOne or MenuStyleMode.Xbox360 or MenuStyleMode.XboxApp => "Choose who's playing",
            _ => "Choose a profile"
        };
        var hint = new PageHintsBar { Ink = new SolidColorBrush(_p.Text), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 28) };
        var move = _layout == ProfilePageLayout.Sidebar ? new PageHintsBar.Hint("Choose", "↑ ↓", "Dpad") : new PageHintsBar.Hint("Choose", "← →", "Dpad");
        hint.Set(move, new PageHintsBar.Hint("Select", "Enter", "FaceBottom"), new PageHintsBar.Hint("Back", "Esc / Backspace", "FaceRight"));
        var body = _entries.Count == 0
            ? Label("No profiles yet. Add users or context-aware profiles in Settings → Profiles.", 20 * ku + 6)
            : _layout switch
            {
                ProfilePageLayout.Row => RowLayout(ku),
                ProfilePageLayout.Mosaic => MosaicLayout(ku),
                ProfilePageLayout.Bar => BarLayout(ku),
                ProfilePageLayout.Sidebar => SidebarLayout(ku),
                ProfilePageLayout.TopTabs => TopTabsLayout(ku),
                _ => RadialLayout(ku)
            };
        var heading = Label(title, 38 * ku + 8, bold: true);
        heading.VerticalAlignment = VerticalAlignment.Top;
        heading.Margin = new Thickness(0, 54 * ku, 0, 0);
        _root.Child = new Grid { Children = { heading, body, hint } };
    }

    private Control Clickable(Control c, int i)
    {
        c.Cursor = new Cursor(StandardCursorType.Hand);
        c.PointerPressed += (_, _) => { if (_index == i) Choose(); else { _index = i; Build(); } };
        return c;
    }

    // PlayStation 5 / 4, Carousel: a row of big cards, the selected one larger with its name underneath
    private Control RowLayout(double ku)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 36 * ku, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var sel = i == _index;
            var size = (sel ? 240 : 170) * ku;
            var card = new StackPanel { Spacing = 14 * ku, VerticalAlignment = VerticalAlignment.Bottom, Opacity = sel ? 1 : 0.7 };
            var frame = new Border { CornerRadius = new CornerRadius(Math.Min(_p.Radius, 30) + 4), Padding = new Thickness(sel ? 5 : 0), Background = sel ? new SolidColorBrush(Colors.White) : Brushes.Transparent, Child = Avatar(e, size, circle: false) };
            card.Children.Add(frame);
            card.Children.Add(Label(e.Name, (sel ? 26 : 19) * ku + 2, sel));
            card.Children.Add(Chip(e));
            row.Children.Add(Clickable(card, i));
        }

        return row;
    }

    // Xbox One, Xbox 360, Windows 8 tiles: a grid of square tiles
    private Control MosaicLayout(double ku)
    {
        var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, MaxWidth = 1300 * ku + 100 };
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var sel = i == _index;
            var size = 230 * ku;
            var tile = new Border
            {
                Width = size, Height = size, Margin = new Thickness(8 * ku),
                Background = new SolidColorBrush(_p.Card),
                CornerRadius = new CornerRadius(Math.Min(_p.Radius, 8)),
                BorderBrush = new SolidColorBrush(sel ? Colors.White : Colors.Transparent),
                BorderThickness = new Thickness(sel ? 4 : 0),
                ClipToBounds = true,
                Child = new Grid
                {
                    Children =
                    {
                        new Border { Child = Avatar(e, size, circle: false), CornerRadius = new CornerRadius(0) },
                        new Border { VerticalAlignment = VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)), Padding = new Thickness(10, 8), Child = Label(e.Name + (e.IsActive ? "  ●" : string.Empty), 20 * ku + 2, true) }
                    }
                }
            };
            wrap.Children.Add(Clickable(tile, i));
        }

        return wrap;
    }

    // PlayStation 3 XMB, Dock bar: round avatars on a horizontal bar with the name under the selected one
    private Control BarLayout(double ku)
    {
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 48 * ku, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var sel = i == _index;
            var size = (sel ? 170 : 110) * ku;
            var col = new StackPanel { Spacing = 10 * ku, VerticalAlignment = VerticalAlignment.Bottom, Opacity = sel ? 1 : 0.65 };
            col.Children.Add(new Border { CornerRadius = new CornerRadius(size), BorderBrush = new SolidColorBrush(sel ? _p.Accent : Colors.Transparent), BorderThickness = new Thickness(sel ? 4 : 0), Child = Avatar(e, size, circle: true), HorizontalAlignment = HorizontalAlignment.Center });
            col.Children.Add(Label(sel ? e.Name : string.Empty, 24 * ku + 2, true));
            bar.Children.Add(Clickable(col, i));
        }

        var line = new Border { Height = 2, Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 90 * ku, 0, 0) };
        return new Grid { VerticalAlignment = VerticalAlignment.Center, Children = { line, bar } };
    }

    // Xbox app, Epic, GOG, EA, Battle.net, Classic: a list on the left, a big preview on the right
    private Control SidebarLayout(double ku)
    {
        var list = new StackPanel { Spacing = 8 * ku, Width = 440 * ku };
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var sel = i == _index;
            var line = new Border
            {
                Padding = new Thickness(14 * ku),
                CornerRadius = new CornerRadius(Math.Min(_p.Radius, 12)),
                Background = new SolidColorBrush(sel ? _p.Accent : _p.Card),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 16 * ku,
                    Children =
                    {
                        Avatar(e, 64 * ku, circle: true),
                        new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { new TextBlock { Text = e.Name, FontSize = 22 * ku + 2, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(sel ? Colors.Black : _p.Text) }, new TextBlock { Text = e.Subtitle, FontSize = 13, Opacity = 0.7, Foreground = new SolidColorBrush(sel ? Colors.Black : _p.Text) } } }
                    }
                }
            };
            list.Children.Add(Clickable(line, i));
        }

        var current = _entries[_index];
        var preview = new StackPanel { Spacing = 18 * ku, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(80 * ku, 0, 0, 0), Children = { Avatar(current, 300 * ku, circle: false), Label(current.Name, 34 * ku + 4, true), Label(current.Subtitle, 16, opacity: 0.7) } };
        return new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { new ScrollViewer { Content = list, MaxHeight = 640 * ku, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden }, preview } };
    }

    // Steam Big Picture, Rockstar, Ubisoft, Spotlight: tabs along the top, one large card below
    private Control TopTabsLayout(double ku)
    {
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 26 * ku, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            var sel = i == _index;
            var tab = new Border
            {
                Padding = new Thickness(6 * ku, 4 * ku, 6 * ku, 10 * ku),
                BorderBrush = new SolidColorBrush(sel ? _p.Accent : Colors.Transparent),
                BorderThickness = new Thickness(0, 0, 0, 4),
                Opacity = sel ? 1 : 0.6,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { Avatar(e, 42 * ku, circle: true), new TextBlock { Text = e.Name, FontSize = 22 * ku + 2, Foreground = new SolidColorBrush(_p.Text), VerticalAlignment = VerticalAlignment.Center } } }
            };
            tabs.Children.Add(Clickable(tab, i));
        }

        var current = _entries[_index];
        var card = new Border
        {
            Width = 560 * ku, Padding = new Thickness(40 * ku), CornerRadius = new CornerRadius(Math.Min(_p.Radius, 16)), Background = new SolidColorBrush(_p.Card),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = new StackPanel { Spacing = 18 * ku, Children = { new Border { HorizontalAlignment = HorizontalAlignment.Center, Child = Avatar(current, 240 * ku, circle: false) }, Label(current.Name, 34 * ku + 4, true), Label(current.Subtitle, 16, opacity: 0.7), Chip(current) } }
        };
        return new StackPanel { Spacing = 60 * ku, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 80 * ku, 0, 0), Children = { tabs, card } };
    }

    // Radial: avatars on a ring around a hub that names the selected one
    private Control RadialLayout(double ku)
    {
        var size = 760 * ku;
        var canvas = new Canvas { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var centre = size / 2;
        var radius = size * 0.38;
        var n = _entries.Count;
        for (var i = 0; i < n; i++)
        {
            var angle = (-Math.PI / 2) + (2 * Math.PI * i / n);
            var sel = i == _index;
            var a = (sel ? 150 : 110) * ku;
            var avatar = new Border { Width = a, Height = a, CornerRadius = new CornerRadius(a), BorderThickness = new Thickness(sel ? 5 : 0), BorderBrush = new SolidColorBrush(_p.Accent), Child = Avatar(_entries[i], a - (sel ? 10 : 0), circle: true), Opacity = sel ? 1 : 0.7 };
            Canvas.SetLeft(avatar, centre + (radius * Math.Cos(angle)) - (a / 2));
            Canvas.SetTop(avatar, centre + (radius * Math.Sin(angle)) - (a / 2));
            canvas.Children.Add(Clickable(avatar, i));
        }

        var hubSize = 300 * ku;
        var current = _entries[_index];
        var hub = new Border
        {
            Width = hubSize, Height = hubSize, CornerRadius = new CornerRadius(hubSize), Background = new SolidColorBrush(_p.Card), BorderBrush = new SolidColorBrush(_p.Accent), BorderThickness = new Thickness(3),
            Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 6, Children = { Label(current.Name, 28 * ku + 4, true), Label(current.Subtitle, 14, opacity: 0.7), Chip(current) } }
        };
        Canvas.SetLeft(hub, centre - (hubSize / 2));
        Canvas.SetTop(hub, centre - (hubSize / 2));
        canvas.Children.Add(Clickable(hub, _index));
        return canvas;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.NewSize.Height > 0)
            Build();
    }
}
