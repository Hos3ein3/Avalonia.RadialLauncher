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

    public void Show(ControllerRemapProfile profile, ControllerButtonLabels.Family family)
    {
        _profile = profile;
        _family = family;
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

        var bodyW = 380.0;
        var bodyH = 300.0;
        var ox = (CanvasWidth - bodyW) / 2;
        var oy = 80.0;
        var accent = (Application.Current?.FindResource("ThemeAccentBrush") as IBrush) ?? Brushes.DodgerBlue;
        
        // the controller body: the gamepad icon enlarged
        var body = new Avalonia.Controls.Shapes.Path
        {
            Data = BuiltInIcons.GetGeometry("builtin:gamepad_alt"),
            Fill = new SolidColorBrush(Color.FromArgb(40, 128, 140, 160)),
            Stroke = new SolidColorBrush(Color.FromArgb(120, 128, 140, 160)),
            StrokeThickness = 0.3,
            Width = bodyW,
            Height = bodyH * 0.8,
            Stretch = Stretch.Uniform
        };
        Canvas.SetLeft(body, ox);
        Canvas.SetTop(body, oy + 20);
        _canvas.Children.Add(body);

        double leftY = 20, rightY = 20;
        const double rowH = 52;
        foreach (var (key, x, y, left) in Layout)
        {
            var binding = BindingText(_profile, key, shift);
            var changed = binding != "Default";
            var gx = ox + x;
            var gy = oy + y;

            // the label box on the matching side
            var bx = left ? 20.0 : CanvasWidth - 20 - 300;
            var by = left ? leftY : rightY;
            if (left) leftY += rowH; else rightY += rowH;

            var line = new Line
            {
                StartPoint = new Point(left ? bx + 300 : bx, by + (rowH / 2) - 4),
                EndPoint = new Point(gx + 15, gy + 12),
                Stroke = changed ? accent : new SolidColorBrush(Color.FromArgb(70, 160, 170, 185)),
                StrokeThickness = changed ? 1.6 : 1
            };
            _canvas.Children.Add(line);

            var glyph = new ControllerButtonGlyph(key, _family);
            Canvas.SetLeft(glyph, gx);
            Canvas.SetTop(glyph, gy);
            _canvas.Children.Add(glyph);

            var label = new Border
            {
                Width = 300,
                Height = rowH - 8,
                Padding = new Thickness(10, 4),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(changed ? Color.FromArgb(46, 56, 189, 248) : Color.FromArgb(20, 128, 128, 128)),
                BorderBrush = changed ? accent : Brushes.Transparent,
                BorderThickness = new Thickness(changed ? 1.2 : 0),
                Child = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = ControllerButtonLabels.LabelFor(key, _family), FontSize = 11, Opacity = 0.7, HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right },
                        new TextBlock { Text = binding, FontSize = 14, FontWeight = changed ? FontWeight.SemiBold : FontWeight.Normal, Opacity = changed ? 1 : 0.6, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right }
                    }
                }
            };
            Canvas.SetLeft(label, bx);
            Canvas.SetTop(label, by);
            _canvas.Children.Add(label);
        }

        // sticks and triggers
        void Info(string t, double x, double y)
        {
            var tb = new TextBlock { Text = t, FontSize = 13, Opacity = 0.85, Width = 420, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            _canvas.Children.Add(tb);
        }

        Info(StickText("Left stick", _profile.LeftStick) + "   ·   " + StickText("Right stick", _profile.RightStick), (CanvasWidth - 420) / 2, 20 + (8 * rowH) + 24);
        Info($"Triggers count as pressed at {_profile.TriggerThresholdPercent}%", (CanvasWidth - 420) / 2, 20 + (8 * rowH) + 70);
    }
}
