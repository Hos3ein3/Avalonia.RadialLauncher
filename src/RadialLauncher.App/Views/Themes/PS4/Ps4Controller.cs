using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.PS4;

/// <summary>
/// The DualShock 4 buttons as the PS4 theme shows them: the PlayStation pictures of the button pack in Assets/Controllers (Cross, Circle, Square,
/// Triangle, L1, R1, L2, R2, Create, Options, PS, D-pad) whichever controller is connected, because the theme is a PS4 screen. A button the
/// pack has no picture for is drawn as a round badge with its name, so a hint is never empty. Buttons are named with the launcher's logical keys
/// (FaceBottom, FaceRight, FaceLeft, FaceTop, LB, RB, LT, RT, Back, Start, Guide, DpadUp ...).
/// </summary>
public static class Ps4Controller
{
    private const string Model = "PS4";

    /// <summary>The name of a logical button: the PlayStation one ("Cross", "Circle", "L1", "Options" ...), or the connected PlayStation 4 / other pad's while that is what is in use.</summary>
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
