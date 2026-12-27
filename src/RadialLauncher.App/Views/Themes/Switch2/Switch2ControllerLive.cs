using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Models;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// The live view of a controller for the Controllers page: the picture of the controller itself (from the controller pictures in Assets), or a board of buttons when there is none, every button, both sticks and both triggers
/// lighting up as they are used, with the names of what is pressed under it. It listens to the controller while it is on screen (so
/// "press a button to test it" needs nothing else) and stops when it leaves.
/// </summary>
public sealed class Switch2ControllerLive : UserControl
{
    // the theme (light / dark) must be chosen before the fields below are built: they read its colours
    private readonly bool _themed = Switch2Tokens.Prepare();

    private const double BoardWidth = 960;
    private const double BoardHeight = 380;
    private const double StickRadius = 58;

    private readonly IGamepadInputService? _pad;
    private readonly Dictionary<string, Border> _chips = new();
    private readonly Dictionary<string, Border> _bars = new();
    private readonly Dictionary<string, (Border Dot, Border Ring)> _sticks = new();
    private readonly TextBlock _pressed = Switch2Ui.Text("Press a button on the controller", 26, color: Switch2Tokens.TextSecondary);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private GamepadSnapshot? _latest;
    private bool _dirty;

    public IReadOnlyCollection<string> PressedNow { get; private set; } = Array.Empty<string>();
    public string Summary => _pressed.Text ?? string.Empty;

    // the picture of the real controller, with one see-through hotspot per button drawn over it
    private readonly Dictionary<string, List<Avalonia.Controls.Shapes.Path>> _spots = new();
    private readonly Dictionary<string, (Border Dot, Point Centre)> _stickDots = new();
    private readonly bool _picture;

    /// <summary>The catalog id of the controller picture for a device name ("DualSense Wireless Controller" → dualsense).</summary>
    public static string CatalogIdFor(string? deviceName)
    {
        var n = (deviceName ?? string.Empty).ToLowerInvariant();
        if (n.Length == 0) return "switch_pro";
        if (n.Contains("dualsense") || n.Contains("ps5")) return "dualsense";
        if (n.Contains("dualshock") || n.Contains("ps4") || n.Contains("wireless controller") && !n.Contains("xbox")) return "dualshock4";
        if (n.Contains("360")) return "xbox_360";
        if (n.Contains("xbox one")) return "xbox_one";
        if (n.Contains("xbox") || n.Contains("microsoft")) return "xbox_series";
        if (n.Contains("joy-con") || n.Contains("joycon")) return "switch_joycons";
        if (n.Contains("switch") || n.Contains("pro controller") || n.Contains("nintendo")) return "switch_pro";
        if (n.Contains("steam deck")) return "steam_deck";
        if (n.Contains("steam")) return "steam_controller";
        if (n.Contains("arcade") || n.Contains("stick")) return "arcade_stick";
        return "simple_gamepad";
    }

    private static readonly Dictionary<string, string[]> CatalogNames = new()
    {
        ["FaceBottom"] = new[] { "South" }, ["FaceRight"] = new[] { "East" }, ["FaceLeft"] = new[] { "West" }, ["FaceTop"] = new[] { "North" },
        ["DpadUp"] = new[] { "DPadUp" }, ["DpadDown"] = new[] { "DPadDown" }, ["DpadLeft"] = new[] { "DPadLeft" }, ["DpadRight"] = new[] { "DPadRight" },
        ["LB"] = new[] { "LeftBumper" }, ["RB"] = new[] { "RightBumper" }, ["LT"] = new[] { "LeftTrigger" }, ["RT"] = new[] { "RightTrigger" },
        ["L3"] = new[] { "LeftStick" }, ["R3"] = new[] { "RightStick" },
        ["Back"] = new[] { "Share", "Select" }, ["Start"] = new[] { "Start" }, ["Guide"] = new[] { "Guide" }, ["Touchpad"] = new[] { "Touchpad" }
    };

    /// <summary>The picture of the controller with its hotspots, or null when the catalog has none (then the board is used).</summary>
    private Control? BuildPicture(string? deviceName)
    {
        ControllerMapDefinition? def;
        try
        {
            def = ControllerMapCatalog.GetControllers().FirstOrDefault(c => c.Id == CatalogIdFor(deviceName));
        }
        catch
        {
            return null;
        }

        if (def is null || string.IsNullOrWhiteSpace(def.Image) || def.Width <= 0)
            return null;

        var stage = new Grid { Width = def.Width, Height = def.Height };
        try
        {
            stage.Children.Add(new Avalonia.Svg.Skia.Svg(new Uri("avares://RadialLauncher.App/")) { Path = def.Image, Stretch = Stretch.Uniform, IsHitTestVisible = false });
        }
        catch
        {
            return null;
        }

        var spots = new Canvas { Width = def.Width, Height = def.Height, IsHitTestVisible = false };
        foreach (var (logical, names) in CatalogNames)
        {
            foreach (var button in def.Buttons.Where(b => names.Contains(b.Name) && !string.IsNullOrWhiteSpace(b.PathData)))
            {
                Geometry geometry;
                try { geometry = Geometry.Parse(button.PathData); }
                catch { continue; }
                var shape = new Avalonia.Controls.Shapes.Path { Data = geometry, Fill = Brushes.Transparent, StrokeThickness = 8, StrokeJoin = PenLineJoin.Round };
                spots.Children.Add(shape);
                if (!_spots.TryGetValue(logical, out var list))
                    _spots[logical] = list = new List<Avalonia.Controls.Shapes.Path>();
                list.Add(shape);
                if (logical is "L3" or "R3" && !_stickDots.ContainsKey(logical))
                {
                    var b = geometry.Bounds;
                    var dot = new Border { Width = 70, Height = 70, CornerRadius = new CornerRadius(35), Background = new SolidColorBrush(Switch2Tokens.Ink(200)), IsHitTestVisible = false };
                    Canvas.SetLeft(dot, b.Center.X - 35);
                    Canvas.SetTop(dot, b.Center.Y - 35);
                    _stickDots[logical] = (dot, b.Center);
                }
            }
        }

        foreach (var (dot, _) in _stickDots.Values)
            spots.Children.Add(dot);
        stage.Children.Add(spots);
        return new Viewbox { Stretch = Stretch.Uniform, Height = 400, Child = stage };
    }

    public Switch2ControllerLive(IGamepadInputService? pad, string? deviceName = null)
    {
        _pad = pad;
        var pictureView = BuildPicture(deviceName);
        _picture = pictureView is not null;
        var board = new Canvas { Width = BoardWidth, Height = BoardHeight };

        Chip(board, "LB", 60, 40);
        Chip(board, "DpadUp", 134, 100);
        Chip(board, "DpadLeft", 88, 146);
        Chip(board, "DpadRight", 180, 146);
        Chip(board, "DpadDown", 134, 192);
        Bar(board, "LT", 60, 6);
        Stick(board, "L", "L3", 150, 308);

        Chip(board, "Back", 420, 100);
        Chip(board, "Start", 500, 100);
        Chip(board, "Guide", 460, 190);
        Touch(board);

        Chip(board, "RB", 860, 40);
        Chip(board, "FaceTop", 784, 100);
        Chip(board, "FaceLeft", 738, 146);
        Chip(board, "FaceRight", 830, 146);
        Chip(board, "FaceBottom", 784, 192);
        Bar(board, "RT", 680, 6);
        Stick(board, "R", "R3", 810, 308);

        _pressed.HorizontalAlignment = HorizontalAlignment.Center;
        _pressed.Margin = new Thickness(0, 6, 0, 0);
        Content = new StackPanel
        {
            Spacing = 4,
            Children = { pictureView ?? new Viewbox { Stretch = Stretch.Uniform, Height = 390, Child = board }, _pressed }
        };

        _timer.Tick += (_, _) =>
        {
            if (_dirty && _latest is { } snap)
            {
                _dirty = false;
                Apply(snap);
            }
        };
        AttachedToVisualTree += (_, _) =>
        {
            if (_pad is not null)
                _pad.SnapshotUpdated += OnSnapshot;
            _timer.Start();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (_pad is not null)
                _pad.SnapshotUpdated -= OnSnapshot;
            _timer.Stop();
        };
    }

    private void OnSnapshot(GamepadSnapshot snap)
    {
        _latest = snap;
        _dirty = true;                       // drawn by the timer on the UI thread (the controller is read on another thread)
    }

    private void Chip(Canvas board, string key, double x, double y)
    {
        var chip = new Border
        {
            Width = 58,
            Height = 58,
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Switch2Tokens.Ink(36)),
            Opacity = 0.55,
            Child = Switch2Controller.Button(key, 38)
        };
        chip.RenderTransformOrigin = RelativePoint.Center;
        Canvas.SetLeft(chip, x);
        Canvas.SetTop(chip, y);
        board.Children.Add(chip);
        _chips[key] = chip;
    }

    private void Touch(Canvas board)
    {
        var pad = new Border
        {
            Width = 190,
            Height = 70,
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Switch2Tokens.Ink(30)),
            Opacity = 0.55,
            Child = new TextBlock { Text = "Touchpad", FontSize = 22, Foreground = new SolidColorBrush(Switch2Tokens.TextPrimary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        Canvas.SetLeft(pad, 385);
        Canvas.SetTop(pad, 14);
        board.Children.Add(pad);
        _chips["Touchpad"] = pad;
    }

    private void Bar(Canvas board, string key, double x, double y)
    {
        var fill = new Border { Height = 24, Width = 0, CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Switch2Tokens.TextPrimary), HorizontalAlignment = HorizontalAlignment.Left };
        var track = new Border
        {
            Width = 220,
            Height = 24,
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Switch2Tokens.Ink(40)),
            Child = fill
        };
        var label = new TextBlock { Text = Switch2Controller.Name(key), FontSize = 20, Foreground = new SolidColorBrush(Switch2Tokens.TextPrimary), Opacity = 0.8 };
        Canvas.SetLeft(track, x);
        Canvas.SetTop(track, y);
        Canvas.SetLeft(label, x + 232);
        Canvas.SetTop(label, y - 2);
        board.Children.Add(track);
        board.Children.Add(label);
        _bars[key] = fill;
    }

    private void Stick(Canvas board, string side, string clickKey, double cx, double cy)
    {
        var ring = new Border
        {
            Width = StickRadius * 2,
            Height = StickRadius * 2,
            CornerRadius = new CornerRadius(StickRadius),
            Background = new SolidColorBrush(Switch2Tokens.Ink(30)),
            BorderBrush = new SolidColorBrush(Switch2Tokens.Ink(120)),
            BorderThickness = new Thickness(3)
        };
        var dot = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Switch2Tokens.TextPrimary) };
        Canvas.SetLeft(ring, cx - StickRadius);
        Canvas.SetTop(ring, cy - StickRadius);
        Canvas.SetLeft(dot, cx - 20);
        Canvas.SetTop(dot, cy - 20);
        board.Children.Add(ring);
        board.Children.Add(dot);
        var name = new TextBlock { Text = side + "3", FontSize = 20, Foreground = new SolidColorBrush(Switch2Tokens.TextPrimary), Opacity = 0.7 };
        Canvas.SetLeft(name, cx - 14);
        Canvas.SetTop(name, cy + StickRadius + 6);
        board.Children.Add(name);
        _sticks[side] = (dot, ring);
        _ = clickKey;
    }

    /// <summary>Draws one reading of the controller.</summary>
    public void Apply(GamepadSnapshot snap)
    {
        var pressed = new List<string>();
        foreach (var (key, chip) in _chips)
        {
            var on = snap.Buttons.Contains(key);
            chip.Opacity = on ? 1 : 0.55;
            chip.Background = new SolidColorBrush(on ? Color.FromArgb(150, Switch2Tokens.Accent.R, Switch2Tokens.Accent.G, Switch2Tokens.Accent.B) : Switch2Tokens.Ink(36));
            chip.RenderTransform = Switch2Ui.Scale(on ? 1.15 : 1);
            if (on)
                pressed.Add(Switch2Controller.Name(key));
        }

        _bars["LT"].Width = 220 * Math.Clamp(snap.LT, 0, 1);
        _bars["RT"].Width = 220 * Math.Clamp(snap.RT, 0, 1);
        if (_picture)
            LightPicture(snap);
        if (snap.LT > 0.1) pressed.Add($"L2 {snap.LT * 100:0}%");
        if (snap.RT > 0.1) pressed.Add($"R2 {snap.RT * 100:0}%");

        MoveStick("L", snap.LX, snap.LY, snap.Buttons.Contains("L3"), pressed);
        MoveStick("R", snap.RX, snap.RY, snap.Buttons.Contains("R3"), pressed);

        PressedNow = pressed;
        _pressed.Text = pressed.Count == 0 ? "Press a button on the controller" : "Pressed: " + string.Join("  +  ", pressed);
        _pressed.Foreground = new SolidColorBrush(pressed.Count == 0 ? Switch2Tokens.TextSecondary : Switch2Tokens.TextPrimary);
    }

    private void LightPicture(GamepadSnapshot snap)
    {
        foreach (var (key, shapes) in _spots)
        {
            var amount = key == "LT" ? snap.LT : key == "RT" ? snap.RT : snap.Buttons.Contains(key) ? 1 : 0;
            var on = amount > 0.1;
            foreach (var shape in shapes)
            {
                shape.Fill = new SolidColorBrush(on ? Color.FromArgb((byte)(90 + 130 * Math.Clamp(amount, 0, 1)), 0, 140, 255) : Colors.Transparent);
                shape.Stroke = on ? new SolidColorBrush(Switch2Tokens.TextPrimary) : null;
            }
        }

        foreach (var (side, (dot, centre)) in _stickDots)
        {
            var (x, y) = side == "L3" ? (snap.LX, snap.LY) : (snap.RX, snap.RY);
            dot.RenderTransform = Switch2Ui.Translate(Math.Clamp(x, -1, 1) * 45, Math.Clamp(y, -1, 1) * 45);
        }
    }

    private void MoveStick(string side, double x, double y, bool clicked, List<string> pressed)
    {
        if (!_sticks.TryGetValue(side, out var parts))
            return;
        var (dot, ring) = parts;
        var travel = StickRadius - 22;
        dot.RenderTransform = Switch2Ui.Translate(Math.Clamp(x, -1, 1) * travel, Math.Clamp(y, -1, 1) * travel);
        ring.BorderBrush = new SolidColorBrush(clicked ? Switch2Tokens.Accent : Color.FromArgb(120, 255, 255, 255));
        if (clicked)
            pressed.Add(side + "3");
        else if (Math.Abs(x) > 0.25 || Math.Abs(y) > 0.25)
            pressed.Add($"{side} stick");
    }
}
