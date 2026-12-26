using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>
/// A read-only overview of a controller profile: the controller drawn with its buttons, and next to every button what it does
/// (changed buttons stand out; untouched ones say "Default"). Left-side controls are listed on the left, right-side ones on the right.
/// </summary>
public sealed class RemapPreviewControl : UserControl
{
    public const double CanvasWidth = 980;
    public const double CanvasHeight = 560;

    private readonly Canvas _canvas = new() { Width = CanvasWidth, Height = CanvasHeight };
    private readonly TextBlock _title = new() { FontSize = 15, FontWeight = FontWeight.SemiBold };
    public CheckBox ShiftLayer { get; } = new() { Content = "Show the shift layer", IsVisible = false, MinHeight = 36 };
    private ControllerRemapProfile? _profile;
    private ControllerButtonLabels.Family _family = ControllerButtonLabels.Family.Xbox;

    /// <summary>Where each control sits on the controller picture (x, y inside the 380 x 300 body) and which side its label is on.</summary>
    private static readonly (string Key, double X, double Y, bool Left)[] Layout =
    {
        ("LT", 70, 6, true), ("LB", 88, 44, true), ("Back", 160, 96, true),
        ("DpadUp", 95, 100, true), ("DpadLeft", 65, 130, true), ("DpadRight", 125, 130, true), ("DpadDown", 95, 160, true),
        ("L3", 150, 200, true),
        ("RT", 310, 6, false), ("RB", 292, 44, false), ("Start", 220, 96, false),
        ("FaceTop", 285, 98, false), ("FaceRight", 315, 128, false), ("FaceLeft", 255, 128, false), ("FaceBottom", 285, 158, false),
        ("R3", 230, 200, false),
    };

    public RemapPreviewControl()
    {
        ShiftLayer.IsCheckedChanged += (_, _) => Draw();
        Content = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Mapping preview", FontSize = 17, FontWeight = FontWeight.SemiBold },
                _title,
                ShiftLayer,
                new ScrollViewer { Content = _canvas, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }
            }
        };
    }

    private string? _mapId;

    /// <summary>Shows the profile on the picture of the controller from the assets (<paramref name="mapId"/> is a controllers.json id such as "dualsense").</summary>
    public void Show(ControllerRemapProfile profile, ControllerButtonLabels.Family family, string? mapId = null)
    {
        _profile = profile;
        _family = family;
        _mapId = string.IsNullOrWhiteSpace(mapId)
            ? family switch { ControllerButtonLabels.Family.PlayStation => "dualsense", ControllerButtonLabels.Family.Nintendo => "switch_pro", ControllerButtonLabels.Family.SteamDeck => "steam_deck", _ => "xbox_series" }
            : mapId;
        ShiftLayer.IsVisible = !string.IsNullOrWhiteSpace(profile.ShiftButton) && profile.ShiftButtons.Count > 0;
        if (!ShiftLayer.IsVisible)
            ShiftLayer.IsChecked = false;
        Draw();
    }

    /// <summary>What a button does in a profile (or "Default").</summary>
    public static string BindingText(ControllerRemapProfile p, string key, bool shift)
    {
        var map = shift ? p.ShiftButtons : p.Buttons;
        return map.TryGetValue(key, out var b) && !b.IsDefault ? b.Describe() : "Default";
    }

    public static string StickText(string name, StickRemap s) => s.Mode switch
    {
        StickMode.Default => $"{name}: default",
        StickMode.Disabled => $"{name}: off",
        StickMode.Mouse => $"{name}: moves the mouse ({s.SensitivityPercent}%, dead zone {s.DeadZonePercent}%)",
        StickMode.Wasd => $"{name}: W A S D",
        StickMode.Arrows => $"{name}: arrow keys",
        StickMode.Scroll => $"{name}: scrolls",
        _ => $"{name}: {s.Mode}"
    };

    private void Draw()
    {
        _canvas.Children.Clear();
        if (_profile is null)
            return;
        var shift = ShiftLayer.IsChecked == true;
        _title.Text = $"{_profile.Name}{(shift ? "  (while holding " + ControllerButtonLabels.LabelFor(_profile.ShiftButton, _family) + ")" : string.Empty)}";
        var accent = (Application.Current?.FindResource("ThemeAccentBrush") as IBrush) ?? Brushes.DodgerBlue;

        var def = RadialLauncher.App.Services.ControllerMapCatalog.FindById(_mapId);
        if (def is null || def.Width <= 0 || def.Height <= 0)
        {
            _canvas.Height = 80;
            _canvas.Children.Add(new TextBlock { Text = "The controller picture could not be loaded.", Opacity = 0.7, Margin = new Thickness(20) });
            return;
        }

        // the controller picture from the assets, scaled into the middle
        const double boxW = 520, boxH = 340;
        var scale = Math.Min(boxW / def.Width, boxH / def.Height);
        var imgW = def.Width * scale;
        var imgH = def.Height * scale;
        var ox = (CanvasWidth - imgW) / 2;
        var oy = 24.0;

        var stage = new Grid { Width = def.Width, Height = def.Height };
        stage.Children.Add(new Avalonia.Svg.Skia.Svg(new Uri("avares://RadialLauncher.App/")) { Path = def.Image, Stretch = Stretch.Uniform, IsHitTestVisible = false });
        var overlay = new Canvas { Width = def.Width, Height = def.Height, IsHitTestVisible = false };
        stage.Children.Add(overlay);
        var view = new Viewbox { Width = imgW, Height = imgH, Stretch = Stretch.Uniform, Child = stage };
        Canvas.SetLeft(view, ox);
        Canvas.SetTop(view, oy);
        _canvas.Children.Add(view);

        // each control that has a spot on the picture: where it is, and what it does
        var entries = new List<(string Key, Point Center, bool Left)>();
        foreach (var key in Layout.Select(l => l.Key).Concat(_family == ControllerButtonLabels.Family.PlayStation ? new[] { "Touchpad" } : Array.Empty<string>()).Concat(new[] { "Guide" }).Distinct())
        {
            var names = ControllerRemapPanel.MapProfileKeyToNormalizedAll(key).ToList();
            var button = def.Buttons.FirstOrDefault(b => names.Contains(b.Name, StringComparer.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(b.PathData));
            if (button is null)
                continue;
            Geometry geometry;
            try { geometry = Geometry.Parse(button.PathData); }
            catch { continue; }
            var bounds = geometry.Bounds;
            var changed = BindingText(_profile, key, shift) != "Default";
            overlay.Children.Add(new Avalonia.Controls.Shapes.Path
            {
                Data = geometry,
                Fill = changed ? new SolidColorBrush(Color.FromArgb(120, 56, 189, 248)) : Brushes.Transparent,
                Stroke = changed ? accent : null,
                StrokeThickness = changed ? 10 : 0
            });
            var center = new Point(ox + (bounds.Center.X * scale), oy + (bounds.Center.Y * scale));
            entries.Add((key, center, bounds.Center.X < def.Width / 2));
        }

        const double rowH = 50, boxWidth = 222;
        var maxRows = Math.Max(entries.Count(e => e.Left), entries.Count(e => !e.Left)) ;
        _canvas.Height = Math.Max(oy + imgH + 90, 20 + (maxRows * rowH)) + 70;

        foreach (var left in new[] { true, false })
        {
            var side = entries.Where(e => e.Left == left).OrderBy(e => e.Center.Y).ToList();
            var by = 12.0;
            foreach (var (key, center, _) in side)
            {
                var binding = BindingText(_profile, key, shift);
                var changed = binding != "Default";
                var bx = left ? 10.0 : CanvasWidth - 10 - boxWidth;
                var line = new Line
                {
                    StartPoint = new Point(left ? bx + boxWidth : bx, by + (rowH / 2) - 4),
                    EndPoint = center,
                    Stroke = changed ? accent : new SolidColorBrush(Color.FromArgb(80, 160, 170, 185)),
                    StrokeThickness = changed ? 1.6 : 1
                };
                _canvas.Children.Add(line);
                var glyph = new ControllerButtonGlyph(key, _family) { Width = 30, Height = 30, VerticalAlignment = VerticalAlignment.Center };
                var texts = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = ControllerButtonLabels.LabelFor(key, _family), FontSize = 11, Opacity = 0.7, TextTrimming = TextTrimming.CharacterEllipsis },
                        new TextBlock { Text = binding, FontSize = 13, FontWeight = changed ? FontWeight.SemiBold : FontWeight.Normal, Opacity = changed ? 1 : 0.6, TextTrimming = TextTrimming.CharacterEllipsis }
                    }
                };
                var label = new Border
                {
                    Width = boxWidth, Height = rowH - 8, Padding = new Thickness(8, 4), CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(changed ? Color.FromArgb(46, 56, 189, 248) : Color.FromArgb(24, 128, 128, 128)),
                    BorderBrush = changed ? accent : Brushes.Transparent, BorderThickness = new Thickness(changed ? 1.2 : 0),
                    Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { glyph, texts } }
                };
                Canvas.SetLeft(label, bx);
                Canvas.SetTop(label, by);
                _canvas.Children.Add(label);
                by += rowH;
            }
        }

        void Info(string t, double y)
        {
            var tb = new TextBlock { Text = t, FontSize = 13, Opacity = 0.85, Width = 560, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            Canvas.SetLeft(tb, (CanvasWidth - 560) / 2);
            Canvas.SetTop(tb, y);
            _canvas.Children.Add(tb);
        }

        var info = oy + imgH + 14;
        Info(StickText("Left stick", _profile.LeftStick) + "   ·   " + StickText("Right stick", _profile.RightStick), info);
        Info($"Triggers count as pressed at {_profile.TriggerThresholdPercent}%", info + 44);
    }
}
