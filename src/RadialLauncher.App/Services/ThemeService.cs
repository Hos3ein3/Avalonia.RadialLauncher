using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

public static class ThemeService
{
    public static ThemeVariant ToThemeVariant(ThemePreference preference) => preference switch
    {
        ThemePreference.Light => ThemeVariant.Light,
        ThemePreference.Dark => ThemeVariant.Dark,
        _ => ThemeVariant.Default
    };

    private static ThemePreference _lastPreference = ThemePreference.FollowSystem;
    private static string? _backgroundHex;

    private static readonly string[] BackgroundKeys =
    [
        "ThemeSurfaceColor", "ThemeSurfaceBrush", "ThemeCardBrush", "ThemeSliceColor", "ThemeCategoryColor", "ThemeHubColor",
        "ThemeHoverColor", "ThemeBorderColor", "ThemeBorderBrush", "ThemeTextColor", "ThemeTextBrush", "ThemeMutedTextColor",
        "ThemeMutedTextBrush", "ThemeDisabledColor", "ThemeLabelBackingColor", "SystemControlBackgroundAltHighBrush", "SystemRegionBrush"
    ];

    public static void ApplyTheme(ThemePreference preference, string? accentHex = null)
    {
        if (Application.Current is null)
            return;

        _lastPreference = preference;
        Application.Current.RequestedThemeVariant = TryParseBackground(_backgroundHex, out var bg)
            ? (IsLight(bg) ? ThemeVariant.Light : ThemeVariant.Dark)
            : ToThemeVariant(preference);
        ApplyAccentColor(accentHex);
    }

    private static bool TryParseBackground(string? hex, out Color color)
    {
        color = default;
        return !string.IsNullOrWhiteSpace(hex) && Color.TryParse(hex.Trim(), out color);
    }

    private static bool IsLight(Color c) => ((0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B)) / 255.0 > 0.55;

    private static Color Blend(Color a, Color b, double t) => Color.FromArgb(
        255,
        (byte)Math.Round(a.R + ((b.R - a.R) * t)),
        (byte)Math.Round(a.G + ((b.G - a.G) * t)),
        (byte)Math.Round(a.B + ((b.B - a.B) * t)));

    /// <summary>
    /// Re-colors every surface (windows, cards, radial slices, dialogs) from one background color.
    /// Text and border colors are derived for contrast, and the Fluent light/dark variant follows the color's brightness.
    /// An empty value restores the normal theme.
    /// </summary>
    public static void ApplyBackground(string? backgroundHex)
    {
        var app = Application.Current;
        if (app is null)
            return;

        foreach (var key in BackgroundKeys)
            app.Resources.Remove(key);

        _backgroundHex = backgroundHex;
        if (!TryParseBackground(backgroundHex, out var bg))
        {
            app.RequestedThemeVariant = ToThemeVariant(_lastPreference);
            return;
        }

        var light = IsLight(bg);
        var text = light ? Color.Parse("#1B1D21") : Color.Parse("#F2F4F7");
        var muted = light ? Color.Parse("#4B5058") : Color.Parse("#B5BCC8");
        var card = Blend(bg, light ? Colors.Black : Colors.White, 0.07);
        var border = Blend(bg, text, 0.28);
        var hub = light ? Blend(bg, Colors.White, 0.35) : Blend(bg, Colors.Black, 0.25);

        void Set(string name, Color color)
        {
            app.Resources[name + "Color"] = color;
            app.Resources[name + "Brush"] = new SolidColorBrush(color);
        }

        app.Resources["ThemeSurfaceColor"] = bg;
        app.Resources["ThemeSurfaceBrush"] = new SolidColorBrush(bg);
        app.Resources["ThemeCardBrush"] = new SolidColorBrush(card);
        app.Resources["ThemeSliceColor"] = Blend(bg, text, 0.10);
        app.Resources["ThemeCategoryColor"] = Blend(bg, text, 0.17);
        app.Resources["ThemeHubColor"] = hub;
        app.Resources["ThemeHoverColor"] = Blend(bg, text, 0.24);
        app.Resources["ThemeBorderColor"] = border;
        app.Resources["ThemeBorderBrush"] = new SolidColorBrush(border);
        app.Resources["ThemeTextColor"] = text;
        app.Resources["ThemeTextBrush"] = new SolidColorBrush(text);
        app.Resources["ThemeMutedTextColor"] = muted;
        app.Resources["ThemeMutedTextBrush"] = new SolidColorBrush(muted);
        app.Resources["ThemeDisabledColor"] = Blend(bg, text, 0.05);
        app.Resources["ThemeLabelBackingColor"] = Color.FromArgb(0xCC, bg.R, bg.G, bg.B);
        app.Resources["SystemControlBackgroundAltHighBrush"] = new SolidColorBrush(card);
        app.Resources["SystemRegionBrush"] = new SolidColorBrush(card);

        app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    public static void ApplyAccentColor(string? accentHex)
    {
        var app = Application.Current;
        if (app is null)
            return;

        if (!string.IsNullOrWhiteSpace(accentHex) && Color.TryParse(accentHex.Trim(), out var custom))
        {
            app.Resources["ThemeAccentColor"] = custom;
            app.Resources["ThemeAccentBrush"] = new SolidColorBrush(custom);
            app.Resources["SystemAccentColor"] = custom;
            ApplyFluentAccent(app, custom);
        }
        else
        {
            app.Resources.Remove("ThemeAccentColor");
            app.Resources.Remove("ThemeAccentBrush");
            app.Resources.Remove("SystemAccentColor");
            ApplyFluentAccent(app, null);
        }
    }

    private const string BundledVazirmatn = "avares://RadialLauncher.App/Assets/Fonts#Vazirmatn";

    /// <summary>Maps a font name to the bundled resource when we ship it (Vazirmatn), otherwise leaves it as an installed font name.</summary>
    private static string ExpandFont(string name) =>
        string.Equals(name.Trim(), "Vazirmatn", StringComparison.OrdinalIgnoreCase) ? BundledVazirmatn : name.Trim();

    public static void ApplyAccessibilityAndFonts(
        string? languageCode,
        string? englishFontFamily,
        string? persianFontFamily,
        int fontScalePercent,
        bool highContrastTheme,
        ColorBlindAccentPreset colorBlindAccent,
        string? fallbackAccentHex = null,
        string? backgroundHex = null)
    {
        var app = Application.Current;
        if (app is null)
            return;

        var isPersian = string.Equals(languageCode, "fa", StringComparison.OrdinalIgnoreCase) ||
                        ((string.IsNullOrWhiteSpace(languageCode) || string.Equals(languageCode, "auto", StringComparison.OrdinalIgnoreCase)) &&
                         System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "fa");
        // The chosen font for the UI language comes first, the other language's font second, so mixed
        // Persian/English text (app names, paths) always finds glyphs. Bundled Vazirmatn is the last Arabic-script fallback.
        var primary = isPersian ? persianFontFamily : englishFontFamily;
        var secondary = isPersian ? englishFontFamily : persianFontFamily;
        if (!string.IsNullOrWhiteSpace(primary))
        {
            var chain = new List<string> { ExpandFont(primary) };
            if (!string.IsNullOrWhiteSpace(secondary))
                chain.Add(ExpandFont(secondary));
            chain.AddRange([ExpandFont("Vazirmatn"), "Inter", "Segoe UI", "Tahoma", "sans-serif"]);
            app.Resources["AppFontFamily"] = new FontFamily(string.Join(", ", chain.Distinct(StringComparer.OrdinalIgnoreCase)));
        }

        app.Resources["AppBaseFontSize"] = Math.Round(14.0 * Math.Clamp(fontScalePercent, 80, 200) / 100.0, 1);

        if (highContrastTheme)
        {
            _backgroundHex = null;
            var hcAccent = Color.Parse("#FFD700");
            app.Resources["ThemeSurfaceColor"] = Color.Parse("#000000");
            app.Resources["ThemeAccentColor"] = hcAccent;
            app.Resources["ThemeSurfaceBrush"] = new SolidColorBrush(Color.Parse("#000000"));
            app.Resources["ThemeCardBrush"] = new SolidColorBrush(Color.Parse("#141414"));
            app.Resources["ThemeTextBrush"] = new SolidColorBrush(Color.Parse("#FFFFFF"));
            app.Resources["ThemeBorderBrush"] = new SolidColorBrush(hcAccent);
            app.Resources["ThemeAccentBrush"] = new SolidColorBrush(hcAccent);
            app.Resources["SystemAccentColor"] = hcAccent;
            ApplyFluentAccent(app, hcAccent);
            return;
        }

        // Restore normal Dark/Light ThemeDictionaries when High Contrast is disabled
        app.Resources.Remove("ThemeSurfaceColor");
        app.Resources.Remove("ThemeSurfaceBrush");
        app.Resources.Remove("ThemeCardBrush");
        app.Resources.Remove("ThemeTextBrush");
        app.Resources.Remove("ThemeBorderBrush");

        string? effectiveAccentHex = colorBlindAccent switch
        {
            ColorBlindAccentPreset.OkabeItoBlue => "#0072B2",
            ColorBlindAccentPreset.OkabeItoOrange => "#E69F00",
            ColorBlindAccentPreset.OkabeItoVermilion => "#D55E00",
            _ => fallbackAccentHex
        };

        ApplyAccentColor(effectiveAccentHex);
        ApplyBackground(backgroundHex);
    }

    public static void ApplyAccessibilityAndFonts(AppSettings settings, string? profileAccentOverride = null)
    {
        var fallbackAccent = !string.IsNullOrWhiteSpace(profileAccentOverride)
            ? profileAccentOverride
            : settings.AccentColorHex;

        ApplyAccessibilityAndFonts(
            settings.LanguageCode,
            settings.EnglishFontFamily,
            settings.PersianFontFamily,
            settings.FontScalePercent,
            settings.HighContrastTheme,
            settings.ColorBlindAccent,
            fallbackAccent,
            settings.BackgroundColorHex);
    }

    /// <summary>Accent actually in effect: high contrast, then color-blind preset, then the user's custom accent.</summary>
    public static string? ResolveAccentHex(AppSettings? settings)
    {
        if (settings is null)
            return null;
        if (settings.HighContrastTheme)
            return "#FFD700";
        return settings.ColorBlindAccent switch
        {
            ColorBlindAccentPreset.OkabeItoBlue => "#0072B2",
            ColorBlindAccentPreset.OkabeItoOrange => "#E69F00",
            ColorBlindAccentPreset.OkabeItoVermilion => "#D55E00",
            _ => string.IsNullOrWhiteSpace(settings.AccentColorHex) ? null : settings.AccentColorHex.Trim()
        };
    }

    private static void ApplyFluentAccent(Application app, Color? accentColor)
    {
        foreach (var style in app.Styles)
        {
            if (style is not FluentTheme fluent)
                continue;

            if (accentColor is { } color)
            {
                fluent.Palettes[ThemeVariant.Dark] = new ColorPaletteResources { Accent = color };
                fluent.Palettes[ThemeVariant.Light] = new ColorPaletteResources { Accent = color };
            }
            else
            {
                fluent.Palettes.Remove(ThemeVariant.Dark);
                fluent.Palettes.Remove(ThemeVariant.Light);
            }
        }
    }
}
