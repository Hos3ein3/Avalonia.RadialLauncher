using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// Per-screen UI scale. When "save scale per screen" is on, the scale stored for the screen a window
/// opens on replaces the global UI scale for that window (via <see cref="AppSettings.RuntimeUiScaleOverride"/>).
/// </summary>
internal static class ScreenScale
{
    /// <summary>Global cursor position provider, used to find the pointer's screen.</summary>
    public static Func<(int X, int Y)?>? CursorProvider { get; set; }

    public static string NameOf(Screens screens, Screen screen)
    {
        if (!string.IsNullOrWhiteSpace(screen.DisplayName))
            return screen.DisplayName!;

        var index = 0;
        foreach (var s in screens.All)
        {
            if (ReferenceEquals(s, screen) || s.Bounds == screen.Bounds)
                return $"Screen {index + 1}";
            index++;
        }
        return "Screen 1";
    }

    public static Screen? ResolveTargetScreen(Screens screens, AppSettings settings)
    {
        Screen? screen = null;
        if (settings.ScreenMode == ScreenPreference.SpecificScreen && !string.IsNullOrWhiteSpace(settings.PreferredScreenName))
        {
            screen = screens.All
                .Select((s, i) => (s, name: string.IsNullOrWhiteSpace(s.DisplayName) ? $"Screen {i + 1}" : s.DisplayName!))
                .FirstOrDefault(x => string.Equals(x.name, settings.PreferredScreenName, StringComparison.OrdinalIgnoreCase)).s;
        }
        else if (settings.ScreenMode == ScreenPreference.PointerScreen && CursorProvider?.Invoke() is { } cursor)
        {
            screen = screens.ScreenFromPoint(new PixelPoint(cursor.X, cursor.Y));
        }

        return screen ?? screens.Primary ?? screens.All.FirstOrDefault();
    }

    /// <summary>Sets (or clears) the runtime scale override for the screen this window will appear on.</summary>
    /// <summary>The menu style a window represents; non-menu windows follow the configured style.</summary>
    public static MenuStyleMode StyleOf(Window window, AppSettings settings) => window.GetType().Name switch
    {
        "RadialMenuWindow" => MenuStyleMode.Radial,
        "ClassicMenuWindow" => MenuStyleMode.Classic,
        "TileMenuWindow" => MenuStyleMode.Windows8Tiles,
        "SpotlightMenuWindow" => MenuStyleMode.Spotlight,
        "DockMenuWindow" => MenuStyleMode.DockBar,
        "CarouselMenuWindow" => MenuStyleMode.Carousel,
        _ => settings.MenuStyle == MenuStyleMode.Auto ? MenuStyleMode.Radial : settings.MenuStyle
    };

    public static void ResolveInto(Window window, AppSettings settings)
    {
        settings.RuntimeUiScaleOverride = null;
        if (!settings.SaveScalePerScreen || settings.UiScaleByScreen is not { Count: > 0 })
            return;

        try
        {
            var screens = window.Screens;
            var screen = ResolveTargetScreen(screens, settings);
            if (screen is null)
                return;

            var name = NameOf(screens, screen);
            // Most specific first: this screen + this menu style, then a screen-wide value saved by an older version.
            if (settings.UiScaleByScreen.TryGetValue(AppSettings.ScaleKey(name, StyleOf(window, settings)), out var percent) ||
                settings.UiScaleByScreen.TryGetValue(name, out percent))
            {
                settings.RuntimeUiScaleOverride = Math.Clamp(percent, AppSettings.MinUiScalePercent, AppSettings.MaxUiScalePercent);
            }
        }
        catch
        {
            // Screens can be unavailable before the platform window exists; fall back to the global scale.
        }
    }
}
