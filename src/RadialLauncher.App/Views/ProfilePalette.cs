using Avalonia.Media;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>The colours of a menu style, shared by the profile pages: a console / launcher uses its own palette, every other menu the app's accent.</summary>
public sealed record ProfilePalette(Color Top, Color Bottom, Color Accent, Color Card, Color Text, double Radius)
{
    public static ProfilePalette For(AppSettings s, MenuStyleMode style)
    {
        Color C(string hex, string fallback) => Color.TryParse(hex, out var c) ? c : Color.Parse(fallback);
        if (ConsoleStyles.IsConsole(style))
        {
            var cs = s.ConsoleStyleFor(style);
            return new ProfilePalette(C(cs.BackgroundTop, "#101216"), C(cs.BackgroundBottom, "#000000"), C(cs.Accent, "#38BDF8"), C(cs.Card, "#2f343c"), C(cs.Text, "#FFFFFF"), cs.CornerRadiusPx);
        }

        var accent = C(string.IsNullOrWhiteSpace(s.AccentColorHex) ? "#F59E0B" : s.AccentColorHex, "#F59E0B");
        return new ProfilePalette(Color.Parse("#1B1F27"), Color.Parse("#0E1116"), accent, Color.Parse("#2F343C"), Colors.White, 14);
    }

    /// <summary>A readable ink for text drawn on a given background.</summary>
    public static Color InkOn(Color background) => ((0.299 * background.R) + (0.587 * background.G) + (0.114 * background.B)) > 150 ? Color.Parse("#14181D") : Colors.White;
}
