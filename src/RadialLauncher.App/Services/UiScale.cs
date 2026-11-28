using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Media;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// Applies the "UI scale" setting (desktop-theater / TV use) to menu windows by scaling the whole window
/// content through a layout transform, so the window grows/shrinks with it.
/// Call before <see cref="WindowFocusHelper.ConfigureWindowBlur"/> so the blurred backdrop stays outside the scaled area.
/// </summary>
internal static class UiScale
{
    private static readonly ConditionalWeakTable<Window, LayoutTransformControl> Hosts = new();

    public static void Apply(Window window, AppSettings settings, double? baseWidth = null, double? baseHeight = null)
    {
        ScreenScale.ResolveInto(window, settings);
        var factor = Math.Clamp(settings.EffectiveUiScalePercent / 100.0, 0.5, 5.5);

        if (!Hosts.TryGetValue(window, out var host))
        {
            var child = window.Content as Control;
            window.Content = null;
            host = new LayoutTransformControl { Child = child };
            window.Content = host;
            Hosts.Add(window, host);
        }

        host.LayoutTransform = new ScaleTransform(factor, factor);

        // Never grow a window past the screen it opens on.
        double maxW = double.PositiveInfinity, maxH = double.PositiveInfinity;
        try
        {
            if (window.Screens.Primary is { } screen)
            {
                var unit = WindowFocusHelper.UnitsPerDip(screen.Scaling);
                maxW = screen.WorkingArea.Width / unit;
                maxH = screen.WorkingArea.Height / unit;
            }
        }
        catch { }

        if (baseWidth is { } w)
            window.Width = Math.Min(w * factor, maxW);
        if (baseHeight is { } h)
            window.Height = Math.Min(h * factor, maxH);
    }
}
