using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

internal static class WindowFocusHelper
{
    public static void ConfigureWindowBlur(
        Window window,
        Border? surfaceBorder,
        AppSettings settings,
        ICapabilityService? capabilities,
        bool fullScreenBlurBackdrop = false)
    {
        var blurSupported = capabilities?.IsBlurSupported() ?? false;
        var wantsBlur = settings.BlurStrengthPercent > 0 && blurSupported;
        var opacity = Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);

        window.TransparencyLevelHint = wantsBlur
            ? new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent }
            : new[] { WindowTransparencyLevel.Transparent };

        if (surfaceBorder is null || fullScreenBlurBackdrop)
        {
            if (wantsBlur)
            {
                var blurAlpha = (byte)Math.Clamp(Math.Round(12 + (settings.BlurStrengthPercent / 100.0) * 115), 12, 130);
                var backdropColor = ResolveThemeSurfaceColor();
                window.Background = new SolidColorBrush(Color.FromArgb(blurAlpha, backdropColor.R, backdropColor.G, backdropColor.B));
            }
            else
            {
                window.Background = Brushes.Transparent;
            }

            if (surfaceBorder is null)
                return;
        }
        else
        {
            window.Background = Brushes.Transparent;
        }

        if (fullScreenBlurBackdrop)
        {
            surfaceBorder.Background = Brushes.Transparent;
            surfaceBorder.Opacity = opacity;
            return;
        }

        var baseColor = ResolveThemeSurfaceColor();
        surfaceBorder.Background = new SolidColorBrush(baseColor);
        surfaceBorder.Opacity = opacity;
    }

    private static Color ResolveThemeSurfaceColor()
    {
        var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        var fallback = isDark ? Color.Parse("#23262B") : Color.Parse("#F5F3EE");
        if (Application.Current?.Resources.TryGetResource("ThemeSurfaceBrush", Application.Current.ActualThemeVariant, out var res) == true &&
            res is ISolidColorBrush solid)
        {
            return solid.Color;
        }

        return fallback;
    }
    public static void BringToFront(Window window, IInputElement? focusTarget = null)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
                ActivateMacOsApp();
            else if (OperatingSystem.IsWindows() && window.TryGetPlatformHandle()?.Handle is { } hwnd && hwnd != IntPtr.Zero)
            {
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }
        }
        catch
        {
            // Best-effort OS foreground activation.
        }

        window.Activate();
        window.Focus();
        focusTarget?.Focus();

        Dispatcher.UIThread.Post(() => ActivateAndFocus(window, focusTarget), DispatcherPriority.Input);
        _ = RetryFocusAsync(window, focusTarget);
    }

    private static async Task RetryFocusAsync(Window window, IInputElement? focusTarget)
    {
        int[] delays = [120, 160];
        foreach (var delay in delays)
        {
            await Task.Delay(delay);
            if (!window.IsVisible)
                return;
            await Dispatcher.UIThread.InvokeAsync(() => ActivateAndFocus(window, focusTarget));
        }
    }

    private static void ActivateAndFocus(Window window, IInputElement? focusTarget)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
                ActivateMacOsApp();
            else if (OperatingSystem.IsWindows() && window.TryGetPlatformHandle()?.Handle is { } hwnd && hwnd != IntPtr.Zero)
            {
                BringWindowToTop(hwnd);
                SetForegroundWindow(hwnd);
            }

            window.Activate();
            window.Focus();
            focusTarget?.Focus();
        }
        catch
        {
            // Ignore if window already closed.
        }
    }

    private static void ActivateMacOsApp()
    {
        var nsAppClass = ObjCGetClass("NSApplication");
        if (nsAppClass == IntPtr.Zero)
            return;

        var sharedApp = ObjCSendIntPtr(nsAppClass, ObjCRegisterSelector("sharedApplication"));
        if (sharedApp == IntPtr.Zero)
            return;

        ObjCSendVoidBool(sharedApp, ObjCRegisterSelector("activateIgnoringOtherApps:"), true);
    }

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_getClass")]
    private static extern IntPtr ObjCGetClass(string name);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "sel_registerName")]
    private static extern IntPtr ObjCRegisterSelector(string name);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr ObjCSendIntPtr(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern void ObjCSendVoidBool(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.I1)] bool arg);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);
}
