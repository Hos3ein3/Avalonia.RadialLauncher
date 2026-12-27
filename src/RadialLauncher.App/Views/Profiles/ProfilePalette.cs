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
            if (style == MenuStyleMode.NintendoSwitch2)
                return Switch2(s, cs);
            if (style == MenuStyleMode.NintendoSwitch)
                return Switch1(s, cs);
            return new ProfilePalette(C(cs.BackgroundTop, "#101216"), C(cs.BackgroundBottom, "#000000"), C(cs.Accent, "#38BDF8"), C(cs.Card, "#2f343c"), C(cs.Text, "#FFFFFF"), cs.CornerRadiusPx);
        }

        var accent = C(string.IsNullOrWhiteSpace(s.AccentColorHex) ? "#F59E0B" : s.AccentColorHex, "#F59E0B");
        return new ProfilePalette(Color.Parse("#1B1F27"), Color.Parse("#0E1116"), accent, Color.Parse("#2F343C"), Colors.White, 14);
    }

    /// <summary>
    /// Switch 2: the Dark / Light setting decides between the dark (#1A1A20 / #26262E) and the light (#F2F2F4 / white) surfaces while the colours are the
    /// default ones; a colour preset the user picked keeps its own background, and the ink follows how light that background is.
    /// </summary>
    private static ProfilePalette Switch2(AppSettings s, ConsoleStyleSettings cs)
    {
        Color C(string hex, string fallback) => Color.TryParse(hex, out var c) ? c : Color.Parse(fallback);
        var isDefault = cs.SameAs(ConsoleStyles.Default(MenuStyleMode.NintendoSwitch2));
        var light = RadialLauncher.App.Views.Switch2.Switch2Tokens.IsLight(s);
        if (isDefault)
            return light
                ? new ProfilePalette(Color.Parse("#F2F2F4"), Color.Parse("#DADAE0"), Color.Parse("#007D97"), Colors.White, Color.Parse("#1E1E24"), 14)
                : new ProfilePalette(Color.Parse("#26262E"), Color.Parse("#1A1A20"), Color.Parse("#00C3E3"), Color.Parse("#2E2E38"), Colors.White, 14);
        var top = C(cs.BackgroundTop, "#26262E");
        var ink = InkOn(top);
        return new ProfilePalette(top, C(cs.BackgroundBottom, "#1A1A20"), C(cs.Accent, "#00C3E3"), ink == Colors.White ? Color.FromArgb(70, 255, 255, 255) : Colors.White, ink, cs.CornerRadiusPx);
    }

    /// <summary>Switch: Basic White (#EBEBEB, white panels) or Basic Black (#2D2D2D, #3C3C3C panels), cyan focus; a colour preset keeps its own background and the ink follows it.</summary>
    private static ProfilePalette Switch1(AppSettings s, ConsoleStyleSettings cs)
    {
        Color C(string hex, string fallback) => Color.TryParse(hex, out var c) ? c : Color.Parse(fallback);
        var isDefault = cs.SameAs(ConsoleStyles.Default(MenuStyleMode.NintendoSwitch));
        var light = RadialLauncher.App.Views.Switch.SwitchTokens.IsLight(s);
        if (isDefault)
            return light
                ? new ProfilePalette(Color.Parse("#EBEBEB"), Color.Parse("#EBEBEB"), Color.Parse("#007D97"), Colors.White, Color.Parse("#2D2D2D"), 4)
                : new ProfilePalette(Color.Parse("#2D2D2D"), Color.Parse("#2D2D2D"), Color.Parse("#00C3E3"), Color.Parse("#3C3C3C"), Colors.White, 4);
        var top = C(cs.BackgroundTop, "#2D2D2D");
        var ink = InkOn(top);
        return new ProfilePalette(top, C(cs.BackgroundBottom, "#2D2D2D"), C(cs.Accent, "#00C3E3"), ink == Colors.White ? Color.FromArgb(70, 255, 255, 255) : Colors.White, ink, cs.CornerRadiusPx);
    }

    /// <summary>A readable ink for text drawn on a given background.</summary>
    public static Color InkOn(Color background) => ((0.299 * background.R) + (0.587 * background.G) + (0.114 * background.B)) > 150 ? Color.Parse("#14181D") : Colors.White;
}
