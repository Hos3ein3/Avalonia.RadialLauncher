using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>
/// Always-on-top control panel that never takes focus: media buttons, remote keys, mouse and a keyboard. The app in front
/// (YouTube, Spotify ...) keeps running and receives what is pressed here. No background unless the user wants one.
/// </summary>
public sealed class FloatingControlWindow : Window
{
    private sealed class Tab
    {
        public required string Title { get; init; }
        public required Control Content { get; init; }
        public required List<List<Button>> Rows { get; init; }
    }

    private readonly ISyntheticInputService _input;
    private readonly IMediaControlService _media;
    private readonly List<Tab> _tabs = new();
    private readonly Border _surface = new();
    private readonly LayoutTransformControl _scaleHost = new();
    private readonly ContentControl _body = new();
    private readonly StackPanel _tabBar = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly List<Button> _tabButtons = new();
    private readonly Button _collapseButton;
    private readonly List<(Button Button, char Letter)> _letterKeys = new();

    private AppSettings _settings = new();
    private int _tab;
    private int _row;
    private int _col;
    private bool _collapsed;
    private bool _controllerActive;
    private bool _shift;
    private bool _userMoved;

    public bool ControllerActive => _controllerActive;

    public FloatingControlWindow(ISyntheticInputService input, IMediaControlService media)
    {
        _input = input;
        _media = media;

        Title = "RadialLauncher — Controls";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        ExtendClientAreaTitleBarHeightHint = -1;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _tabs.Add(BuildMediaTab());
        _tabs.Add(BuildRemoteTab());
        _tabs.Add(BuildMouseTab());
        _tabs.Add(BuildKeyboardTab());

        _collapseButton = MakeButton(Icon("ui:chevron_left", 16), ToggleCollapsed, 44);
        ToolTip.SetTip(_collapseButton, "Collapse / expand");

        for (var i = 0; i < _tabs.Count; i++)
        {
            var index = i;
            var b = MakeButton(_tabs[i].Title, () => SelectTab(index), 78);
            _tabButtons.Add(b);
            _tabBar.Children.Add(b);
        }

        var grip = new Border
        {
            Padding = new Thickness(10, 6),
            CornerRadius = new CornerRadius(10),
            Cursor = new Cursor(StandardCursorType.SizeAll),
            Child = new TextBlock { Text = "Controls", FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }
        };
        Chip(grip);
        grip.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed)
            {
                _userMoved = true;
                BeginMoveDrag(e);
            }
        };

        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { grip, _tabBar, _collapseButton } };
        var column = new StackPanel { Spacing = 8, Children = { header, _body } };

        _surface.CornerRadius = new CornerRadius(18);
        _surface.Padding = new Thickness(10);
        _surface.Child = column;
        _scaleHost.Child = _surface;
        Content = _scaleHost;

        SelectTab(0);
        SizeChanged += (_, _) => { if (!_userMoved) PositionToCorner(); };
    }

    // ── public API ───────────────────────────────────────────────────────────

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        var scale = Math.Clamp(settings.FloatingControlScalePercent / 100.0, 0.6, 2.5);
        _scaleHost.LayoutTransform = new ScaleTransform(scale, scale);

        var alpha = (byte)Math.Round(Math.Clamp(settings.FloatingControlBackgroundOpacityPercent, 0, 100) * 2.55);
        var c = WindowFocusHelper.ResolveThemeSurfaceColor();
        _surface.Background = alpha == 0 ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));

        _userMoved = false;
        PositionToCorner();
    }

    public void ShowFloating()
    {
        if (!IsVisible)
        {
            Show();
            WindowFocusHelper.ApplyOverlayWindowFlags(this, noActivate: true);
        }

        PositionToCorner();
    }

    public void SetControllerActive(bool active)
    {
        _controllerActive = active;
        if (active && _collapsed)
            ToggleCollapsed();
        RefreshHighlight();
    }

    public void Navigate(MenuNavAction action)
    {
        var rows = _tabs[_tab].Rows;
        if (rows.Count == 0)
            return;

        switch (action)
        {
            case MenuNavAction.Up: _row = (_row - 1 + rows.Count) % rows.Count; break;
            case MenuNavAction.Down: _row = (_row + 1) % rows.Count; break;
            case MenuNavAction.Left: _col = (_col - 1 + rows[_row].Count) % rows[_row].Count; break;
            case MenuNavAction.Right: _col = (_col + 1) % rows[_row].Count; break;
        }

        _row = Math.Clamp(_row, 0, rows.Count - 1);
        _col = Math.Clamp(_col, 0, rows[_row].Count - 1);
        RefreshHighlight();
    }

    public void ActivateSelected()
    {
        var rows = _tabs[_tab].Rows;
        if (_row < rows.Count && _col < rows[_row].Count)
            rows[_row][_col].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    public void NextTab() => SelectTab((_tab + 1) % _tabs.Count);
    public void PreviousTab() => SelectTab((_tab - 1 + _tabs.Count) % _tabs.Count);

    // ── layout ───────────────────────────────────────────────────────────────

    private void SelectTab(int index)
    {
        _tab = Math.Clamp(index, 0, _tabs.Count - 1);
        _body.Content = _tabs[_tab].Content;
        _row = 0;
        _col = 0;
        for (var i = 0; i < _tabButtons.Count; i++)
            _tabButtons[i].Opacity = i == _tab ? 1.0 : 0.65;
        RefreshHighlight();
    }

    private void ToggleCollapsed()
    {
        _collapsed = !_collapsed;
        _body.IsVisible = !_collapsed;
        _tabBar.IsVisible = !_collapsed;
        _collapseButton.Content = Icon(_collapsed ? "ui:chevron_right" : "ui:chevron_left", 16);
    }

    private void RefreshHighlight()
    {
        var accent = Application.Current?.FindResource("ThemeAccentBrush") as IBrush ?? Brushes.Orange;
        var border = Application.Current?.FindResource("ThemeBorderBrush") as IBrush ?? Brushes.Gray;
        var rows = _tabs[_tab].Rows;
        for (var r = 0; r < rows.Count; r++)
            for (var c = 0; c < rows[r].Count; c++)
            {
                var selected = _controllerActive && r == _row && c == _col;
                rows[r][c].BorderBrush = selected ? accent : border;
                rows[r][c].BorderThickness = new Thickness(selected ? 3 : 1);
            }
    }

    public void PositionToCorner()
    {
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen is null || !IsVisible)
            return;

        var unit = WindowFocusHelper.UnitsPerDip(screen.Scaling);
        var area = screen.WorkingArea;
        var w = (int)Math.Round(Bounds.Width * unit);
        var h = (int)Math.Round(Bounds.Height * unit);
        if (w <= 0 || h <= 0)
            return;

        var margin = (int)Math.Round(16 * unit);
        var left = _settings.FloatingControlCorner is ScreenCorner.TopLeft or ScreenCorner.BottomLeft;
        var top = _settings.FloatingControlCorner is ScreenCorner.TopLeft or ScreenCorner.TopRight;
        var x = left ? area.X + margin : area.Right - w - margin;
        var y = top ? area.Y + margin : area.Bottom - h - margin;
        Position = new PixelPoint(x, y);
    }

    // ── tabs ─────────────────────────────────────────────────────────────────

    private Tab BuildMediaTab()
    {
        var rows = new List<List<Button>>
        {
            new()
            {
                MakeButton(Icon("builtin:media_prev", 20), () => Media(MediaAction.PreviousTrack)),
                MakeButton("-10s", () => Media(MediaAction.SeekBack10)),
                MakeButton(Icon("builtin:media_playpause", 22), () => Media(MediaAction.PlayPause), 72),
                MakeButton("+10s", () => Media(MediaAction.SeekForward10)),
                MakeButton(Icon("builtin:media_next", 20), () => Media(MediaAction.NextTrack))
            },
            new()
            {
                MakeButton(Icon("builtin:media_vol_down", 20), () => Media(MediaAction.VolumeDown)),
                MakeButton(Icon("builtin:media_mute", 20), () => Media(MediaAction.Mute)),
                MakeButton(Icon("builtin:media_vol_up", 20), () => Media(MediaAction.VolumeUp)),
                MakeButton("Full", () => Key("F")),
                MakeButton("CC", () => Key("C"))
            },
            new()
            {
                MakeButton("Space", () => Key("Space"), 72),
                MakeButton("Esc", () => Key("Escape")),
                MakeButton("-5s", () => Key("Left")),
                MakeButton("+5s", () => Key("Right")),
                MakeButton("Mini", () => Key("I"))
            }
        };
        return new Tab { Title = "Media", Content = Grid(rows), Rows = rows };
    }

    private Tab BuildRemoteTab()
    {
        var rows = new List<List<Button>>
        {
            new() { MakeButton("Esc", () => Key("Escape")), MakeButton(Icon("ui:chevron_left", 18), () => Key("Backspace")), MakeButton("Tab", () => Key("Tab")), MakeButton("Space", () => Key("Space"), 72) },
            new() { MakeButton("Home", () => Key("Home")), MakeButton(Icon("ui:arrow_up", 18), () => Key("Up")), MakeButton("End", () => Key("End")), MakeButton("PgUp", () => Key("PageUp")) },
            new() { MakeButton(Icon("ui:chevron_left", 18), () => Key("Left")), MakeButton("OK", () => Key("Enter")), MakeButton(Icon("ui:chevron_right", 18), () => Key("Right")), MakeButton("PgDn", () => Key("PageDown")) },
            new() { MakeButton("F5", () => Key("F5")), MakeButton(Icon("ui:arrow_down", 18), () => Key("Down")), MakeButton("F11", () => Key("F11")), MakeButton("Del", () => Key("Delete")) }
        };
        return new Tab { Title = "Remote", Content = Grid(rows), Rows = rows };
    }

    private Tab BuildMouseTab()
    {
        const int step = 60;
        var rows = new List<List<Button>>
        {
            new() { MakeButton("Scroll up", () => _input.MouseWheel(120), 80), MakeButton(Icon("ui:arrow_up", 18), () => _input.MoveMouseRelative(0, -step)), MakeButton("Scroll down", () => _input.MouseWheel(-120), 80) },
            new() { MakeButton(Icon("ui:chevron_left", 18), () => _input.MoveMouseRelative(-step, 0)), MakeButton("Click", () => Click(false)), MakeButton(Icon("ui:chevron_right", 18), () => _input.MoveMouseRelative(step, 0)) },
            new() { MakeButton("Right click", () => Click(true), 100), MakeButton(Icon("ui:arrow_down", 18), () => _input.MoveMouseRelative(0, step)), MakeButton("Double", () => { Click(false); Click(false); }, 80) }
        };
        return new Tab { Title = "Mouse", Content = Grid(rows), Rows = rows };
    }

    private Tab BuildKeyboardTab()
    {
        var rows = new List<List<Button>>();

        List<Button> LetterRow(string letters)
        {
            var row = new List<Button>();
            foreach (var ch in letters)
            {
                var c = ch;
                var b = MakeButton(c.ToString(), () => TypeChar(c), 44);
                row.Add(b);
                if (char.IsLetter(c))
                    _letterKeys.Add((b, c));
            }
            return row;
        }

        rows.Add(LetterRow("1234567890"));
        rows.Add(LetterRow("qwertyuiop"));
        rows.Add(LetterRow("asdfghjkl"));
        var shiftRow = new List<Button>();
        var shift = MakeButton(Icon("ui:shift", 18), () => { _shift = !_shift; RefreshLetters(); }, 56);
        shiftRow.Add(shift);
        shiftRow.AddRange(LetterRow("zxcvbnm"));
        shiftRow.Add(MakeButton(Icon("ui:backspace", 20), () => Key("Backspace"), 56));
        rows.Add(shiftRow);
        rows.Add(new List<Button>
        {
            MakeButton(".", () => TypeChar('.'), 44), MakeButton(",", () => TypeChar(','), 44), MakeButton("@", () => TypeChar('@'), 44),
            MakeButton("Space", () => Key("Space"), 150), MakeButton("-", () => TypeChar('-'), 44), MakeButton("/", () => TypeChar('/'), 44),
            MakeButton(Icon("ui:enter", 20), () => Key("Enter"), 56)
        });

        return new Tab { Title = "Keyboard", Content = Grid(rows), Rows = rows };
    }

    private void TypeChar(char c) => _input.SendText((_shift && char.IsLetter(c) ? char.ToUpperInvariant(c) : c).ToString());

    private void RefreshLetters()
    {
        foreach (var (button, letter) in _letterKeys)
            button.Content = (_shift ? char.ToUpperInvariant(letter) : letter).ToString();
    }

    // ── actions ──────────────────────────────────────────────────────────────

    private void Media(MediaAction action) => _ = _media.ExecuteAsync(action);

    private void Key(string name) => _input.SendKeyTap(name);

    private void Click(bool right)
    {
        _input.MouseButton(right, true);
        _input.MouseButton(right, false);
    }

    // ── building blocks ──────────────────────────────────────────────────────

    private static Control Icon(string key, double size) => new PathIcon { Data = BuiltInIcons.GetGeometry(key), Width = size, Height = size };

    /// <summary>Each button carries its own surface, so the panel stays readable with no background at all.</summary>
    private static Button MakeButton(object content, Action onClick, double width = 56)
    {
        var button = new Button
        {
            Content = content,
            MinWidth = width,
            Height = 46,
            Padding = new Thickness(8, 0),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Focusable = false,
            IsTabStop = false,
            FontWeight = FontWeight.SemiBold
        };
        Chip(button);
        button.Click += (_, _) => onClick();
        return button;
    }

    private static void Chip(Control control)
    {
        var card = Application.Current?.FindResource("ThemeCardBrush") as ISolidColorBrush;
        var color = card?.Color ?? Color.Parse("#2F343C");
        var fill = new SolidColorBrush(Color.FromArgb(235, color.R, color.G, color.B));
        switch (control)
        {
            case Button b:
                b.Background = fill;
                b.BorderBrush = Application.Current?.FindResource("ThemeBorderBrush") as IBrush ?? Brushes.Gray;
                b.Foreground = Application.Current?.FindResource("ThemeTextBrush") as IBrush ?? Brushes.White;
                break;
            case Border bd:
                bd.Background = fill;
                bd.BorderBrush = Application.Current?.FindResource("ThemeBorderBrush") as IBrush ?? Brushes.Gray;
                bd.BorderThickness = new Thickness(1);
                break;
        }
    }

    private static Control Grid(List<List<Button>> rows)
    {
        var column = new StackPanel { Spacing = 6 };
        foreach (var row in rows)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var b in row)
                line.Children.Add(b);
            column.Children.Add(line);
        }

        return column;
    }
}
