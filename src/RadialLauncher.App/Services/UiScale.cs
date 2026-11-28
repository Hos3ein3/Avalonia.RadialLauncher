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
        var factor = Math.Clamp(settings.UiScalePercent / 100.0, 0.5, 3.0);

        if (!Hosts.TryGetValue(window, out var host))
        {
            var child = window.Content as Control;
            window.Content = null;
            host = new LayoutTransformControl { Child = child };
            window.Content = host;
            Hosts.Add(window, host);
        }

        host.LayoutTransform = new ScaleTransform(factor, factor);

        if (baseWidth is { } w)
            window.Width = w * factor;
        if (baseHeight is { } h)
            window.Height = h * factor;
    }
}
