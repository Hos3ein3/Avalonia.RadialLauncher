using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.PS5;

/// <summary>
/// The DualSense buttons as the PS5 theme shows them: the PlayStation pictures of the button pack in Assets/Controllers (Cross, Circle, Square,
/// Triangle, L1, R1, L2, R2, Create, Options, PS, D-pad) whichever controller is connected, because the theme is a PS5 screen. A button the
/// pack has no picture for is drawn as a round badge with its name, so a hint is never empty. Buttons are named with the launcher's logical keys
/// (FaceBottom, FaceRight, FaceLeft, FaceTop, LB, RB, LT, RT, Back, Start, Guide, DpadUp ...).
/// </summary>
public static class Ps5Controller
{
    private const string Model = "PS5";

    /// <summary>The name of a logical button: the PlayStation one ("Cross", "Circle", "L1", "Options" ...), or the connected Xbox / other pad's while that is what is in use.</summary>
    public static string Name(string buttonKey) => InputPrompts.PadName(InputPrompts.Resolve(ControllerButtonLabels.Family.PlayStation, Model).Family, buttonKey);

    /// <summary>A short text for the badge fallback: "✕", "○", "□", "△", "L1" ...</summary>
    public static string Symbol(string buttonKey) => buttonKey switch
    {
        "FaceBottom" => "✕",
        "FaceRight" => "○",
        "FaceLeft" => "□",
        "FaceTop" => "△",
        "Dpad" or "DpadUp" or "DpadDown" or "DpadLeft" or "DpadRight" => "✥",
        "Back" => "▤",
        "Start" => "≡",
        _ => Name(buttonKey)
    };

    /// <summary>The picture of a button from the pack, or null when the pack has none (or is not installed).</summary>
    public static IImage? Glyph(string buttonKey)
    {
        var (family, model) = InputPrompts.Resolve(ControllerButtonLabels.Family.PlayStation, Model);
        return ControllerPromptIcons.Get(family, model, buttonKey);
    }

    /// <summary>The pack file (relative to the pack) that shows a button, for tests and diagnostics.</summary>
    public static string? GlyphFile(string buttonKey)
    {
        var (family, model) = InputPrompts.Resolve(ControllerButtonLabels.Family.PlayStation, Model);
        return ControllerPromptIcons.ResolveFile(family, model, buttonKey);
    }

    /// <summary>A button as a control: its picture, or a round badge with its symbol.</summary>
    public static Control Button(string buttonKey, double size = 34)
    {
        if (Glyph(buttonKey) is { } image)
            return new Image { Source = image, Width = size, Height = size, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };

        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = Symbol(buttonKey),
                FontSize = size * (Symbol(buttonKey).Length > 1 ? 0.36 : 0.55),
                FontWeight = FontWeight.SemiBold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    /// <summary>True while the user is on a controller (the hints show its buttons), false on keyboard and mouse (they show the keys).</summary>
    public static bool InUse => InputDeviceTracker.CurrentDevice != InputDeviceKind.KeyboardMouse;
}

/// <summary>
/// The hint line at the bottom of a PS5 page: the DualSense pictures while a controller is in use, the keys of the keyboard otherwise;
/// it changes by itself when the user switches device.
/// </summary>
public sealed class Ps5HintsBar : StackPanel
{
    /// <summary>What a button does: the action, the key on the keyboard, and the logical controller button.</summary>
    public sealed record Hint(string Action, string Key, string PadButton);

    private IReadOnlyList<Hint> _hints = Array.Empty<Hint>();
    private TopLevel? _top;
    public IBrush Ink { get; set; } = Brushes.White;

    public Ps5HintsBar()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 34;
        HorizontalAlignment = HorizontalAlignment.Center;
        IsHitTestVisible = false;
        AttachedToVisualTree += (_, _) =>
        {
            InputDeviceTracker.DeviceChanged += OnDeviceChanged;
            _top = TopLevel.GetTopLevel(this);
            _top?.AddHandler(InputElement.KeyDownEvent, OnKeyboard, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            _top?.AddHandler(InputElement.PointerPressedEvent, OnKeyboard, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            Rebuild();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            InputDeviceTracker.DeviceChanged -= OnDeviceChanged;
            _top?.RemoveHandler(InputElement.KeyDownEvent, OnKeyboard);
            _top?.RemoveHandler(InputElement.PointerPressedEvent, OnKeyboard);
            _top = null;
        };
    }

    private static void OnKeyboard(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => InputDeviceTracker.NotifyKeyboardOrMouse();

    private void OnDeviceChanged(InputDeviceKind _) => Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);

    public void Set(params Hint[] hints)
    {
        _hints = hints;
        Rebuild();
    }

    public void Rebuild()
    {
        Children.Clear();
        var controller = Ps5Controller.InUse;
        foreach (var h in _hints)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            if (controller)
                item.Children.Add(Ps5Tokens.Current.Glyph(h.PadButton, 34));
            else
                item.Children.Add(new Border
                {
                    MinWidth = 36,
                    Height = 30,
                    Padding = new Thickness(10, 0),
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = h.Key, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }
                });
            item.Children.Add(new TextBlock { Text = h.Action, FontSize = 20, Foreground = Ink, Opacity = 0.9, VerticalAlignment = VerticalAlignment.Center });
            Children.Add(item);
        }
    }
}
