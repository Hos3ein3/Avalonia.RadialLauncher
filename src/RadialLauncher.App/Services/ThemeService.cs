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

    public static void ApplyTheme(ThemePreference preference, string? accentHex = null)
    {
        if (Application.Current is null)
            return;

        Application.Current.RequestedThemeVariant = ToThemeVariant(preference);
        ApplyAccentColor(accentHex);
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

    public static void ApplyAccessibilityAndFonts(
        string? languageCode,
        string? englishFontFamily,
        string? persianFontFamily,
        int fontScalePercent,
        bool highContrastTheme,
        ColorBlindAccentPreset colorBlindAccent,
        string? fallbackAccentHex = null)
    {
        var app = Application.Current;
        if (app is null)
            return;

        var isPersian = string.Equals(languageCode, "fa", StringComparison.OrdinalIgnoreCase);
        var fontName = isPersian ? persianFontFamily : englishFontFamily;
        if (!string.IsNullOrWhiteSpace(fontName))
            app.Resources["AppFontFamily"] = new FontFamily($"{fontName}, Inter, Segoe UI, sans-serif");

        app.Resources["AppBaseFontSize"] = Math.Round(14.0 * Math.Clamp(fontScalePercent, 80, 200) / 100.0, 1);

        if (highContrastTheme)
        {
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
            fallbackAccent);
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
