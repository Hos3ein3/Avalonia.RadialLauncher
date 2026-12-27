using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// The Switch 2 controller: the Nintendo button pictures of the pack in Assets/Controllers (A, B, X, Y, L, R, ZL, ZR, -, +, Home, the D-pad and
/// the stick clicks) whichever controller is connected, because the theme is a Nintendo screen. A button the pack has no picture for is drawn
/// as a round badge with its letter, so a hint is never empty. Buttons are named with the launcher's logical keys (FaceBottom, FaceRight,
/// FaceLeft, FaceTop, LB, RB, LT, RT, Back, Start, Guide, DpadUp ...).
/// </summary>
public static class Switch2Controller
{
    /// <summary>The name of a logical button: the Xbox one ("A", "B", "View", "Menu" ...), or the connected PlayStation / other pad's while that is what is in use.</summary>
    public static string Name(string buttonKey)
    {
        var family = InputPrompts.Resolve(ControllerButtonLabels.Family.Nintendo, string.Empty).Family;
        return InputPrompts.PadName(family, buttonKey);
    }

    /// <summary>A short text for the badge fallback.</summary>
    public static string Symbol(string buttonKey) => buttonKey switch
    {
        "Back" => "−",
        "Start" => "+",
        "Guide" => "⌂",
        "Dpad" or "DpadUp" or "DpadDown" or "DpadLeft" or "DpadRight" => "✥",
        "L3" => "L3",
        "R3" => "R3",
        _ => Name(buttonKey)
    };

    /// <summary>The picture of a button from the pack, or null when the pack has none (or is not installed).</summary>
    public static IImage? Glyph(string buttonKey) => GlyphOf(buttonKey);

    private static IImage? GlyphOf(string buttonKey)
    {
        var (family, model) = InputPrompts.Resolve(ControllerButtonLabels.Family.Nintendo, string.Empty);
        return ControllerPromptIcons.Get(family, model, buttonKey);
    }

    /// <summary>The pack file (relative to the pack) that shows a button, for tests and diagnostics.</summary>
    public static string? GlyphFile(string buttonKey) => ControllerPromptIcons.ResolveFile(InputPrompts.Resolve(ControllerButtonLabels.Family.Nintendo, string.Empty).Family, InputPrompts.Resolve(ControllerButtonLabels.Family.Nintendo, string.Empty).Model, buttonKey);

    /// <summary>A button as a control: its picture, or a round badge with its letter.</summary>
    public static Control Button(string buttonKey, double size = 34)
    {
        if (Glyph(buttonKey) is { } image)
            return new Image { Source = image, Width = size, Height = size, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };

        var color = buttonKey switch
        {
            "FaceBottom" or "FaceRight" or "FaceLeft" or "FaceTop" => Color.Parse("#3B3B44"),
            _ => Color.FromArgb(120, 90, 90, 100)
        };
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(color),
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
}
