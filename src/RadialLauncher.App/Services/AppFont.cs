using Avalonia;
using Avalonia.Media;

namespace RadialLauncher.App.Services;

/// <summary>The font chosen in Settings, for custom-drawn text that doesn't inherit it from a window.</summary>
internal static class AppFont
{
    public static FontFamily Current =>
        Application.Current is { } app &&
        app.TryGetResource("AppFontFamily", app.ActualThemeVariant, out var value) &&
        value is FontFamily family
            ? family
            : FontFamily.Default;
}
