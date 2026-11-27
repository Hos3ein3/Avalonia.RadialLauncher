using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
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
        }
        else
        {
            app.Resources.Remove("ThemeAccentColor");
            app.Resources.Remove("ThemeAccentBrush");
        }
    }
}
