using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// Builds modal dialogs that behave like the menu windows: a full-screen transparent window carrying the
/// blurred backdrop (Blur setting), with the dialog card centered in it, scaled by the UI scale setting
/// and tinted by the Opacity setting.
/// </summary>
internal static class DialogOverlay
{
    /// <summary>Card background that follows the Opacity setting (text/buttons stay fully opaque).</summary>
    public static IBrush CardSurfaceBrush(AppSettings settings)
    {
        var c = WindowFocusHelper.ResolveThemeSurfaceColor();
        var opacity = settings.HighContrastTheme ? 1.0 : Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);
        return new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * opacity), c.R, c.G, c.B));
    }

    public static Window Create(
        string title,
        Control card,
        AppSettings settings,
        ICapabilityService? capabilities,
        Window? owner = null,
        bool topmost = true)
    {
        var window = new Window
        {
            Title = title,
            CanResize = false,
            SystemDecorations = SystemDecorations.None,
            ExtendClientAreaToDecorationsHint = true,
            ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome,
            ExtendClientAreaTitleBarHeightHint = -1,
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
            Background = Brushes.Transparent,
            Topmost = topmost,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.Manual
        };

        PositionFullScreen(window, settings, owner);

        ScreenScale.ResolveInto(window, settings);
        var factor = Math.Clamp(settings.EffectiveUiScalePercent / 100.0, 0.5, 5.5);
        card.HorizontalAlignment = HorizontalAlignment.Center;
        card.VerticalAlignment = VerticalAlignment.Center;
        window.Content = new Grid
        {
            Children =
            {
                new LayoutTransformControl
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    LayoutTransform = new ScaleTransform(factor, factor),
                    Child = card
                }
            }
        };

        // Must run after Content is set and the window is positioned on its screen.
        WindowFocusHelper.ConfigureWindowBlur(window, null, settings, capabilities);
        if (settings.BlurStrengthPercent <= 0 || !(capabilities?.IsBlurSupported() ?? false) || settings.HighContrastTheme)
            window.Background = new SolidColorBrush(Color.FromArgb(settings.HighContrastTheme ? (byte)200 : (byte)64, 0, 0, 0));

        return window;
    }

    private static void PositionFullScreen(Window window, AppSettings settings, Window? owner)
    {
        Screen? screen = null;
        if (owner is not null)
        {
            try { screen = owner.Screens.ScreenFromWindow(owner); } catch { }
        }
        else if (settings.ScreenMode == ScreenPreference.SpecificScreen && !string.IsNullOrWhiteSpace(settings.PreferredScreenName))
        {
            screen = window.Screens.All.FirstOrDefault(s =>
                string.Equals(s.DisplayName, settings.PreferredScreenName, StringComparison.OrdinalIgnoreCase));
        }

        screen ??= window.Screens.Primary ?? window.Screens.All.FirstOrDefault();
        if (screen is null)
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }

        var scale = WindowFocusHelper.UnitsPerDip(screen.Scaling);
        var bounds = screen.Bounds;
        window.Position = new PixelPoint(bounds.X, bounds.Y);
        window.Width = bounds.Width / scale;
        window.Height = Math.Max(400, (bounds.Height / scale) - 1);
    }
}
