using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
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
        var wantsBlur = !settings.HighContrastTheme && settings.BlurStrengthPercent > 0 && blurSupported;
        var opacity = settings.HighContrastTheme ? 1.0 : Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);
        var fullBleed = surfaceBorder is null || fullScreenBlurBackdrop;

        var snapshotBlur = false;
        if (wantsBlur)
        {
            snapshotBlur = fullBleed
                ? BackdropBlur.Apply(window, window, settings, fillOpacity: null)
                : BackdropBlur.Apply(window, surfaceBorder!, settings, fillOpacity: opacity);
        }
        else
        {
            BackdropBlur.Remove(window);
            if (surfaceBorder is not null)
                BackdropBlur.Remove(surfaceBorder);
        }

        // Snapshot failed (e.g. no Screen Recording permission on macOS). Acrylic/vibrancy renders solid black on
        // macOS, so there the fallback is a plain translucent tint over the live desktop.
        window.Opened -= OnWindowOpenedReassertTransparency;
        window.Opened += OnWindowOpenedReassertTransparency;

        var fallbackBlur = wantsBlur && !snapshotBlur;
        var osBlur = fallbackBlur && !OperatingSystem.IsMacOS();

        window.TransparencyLevelHint = osBlur
            ? new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent }
            : new[] { WindowTransparencyLevel.Transparent };

        if (fullBleed)
        {
            if (fallbackBlur)
            {
                var blurAlpha = (byte)Math.Clamp(Math.Round(6 + (settings.BlurStrengthPercent / 100.0) * 90), 6, 96);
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
            surfaceBorder!.Background = Brushes.Transparent;
            surfaceBorder.Opacity = opacity;
            return;
        }

        if (snapshotBlur)
        {
            surfaceBorder!.Background = Brushes.Transparent;
            surfaceBorder.Opacity = 1.0;
            return;
        }

        surfaceBorder!.Background = new SolidColorBrush(ResolveThemeSurfaceColor());
        surfaceBorder.Opacity = opacity;
    }

    // macOS can ignore a transparency hint that was set before the native window existed, leaving a black
    // window. Re-apply it once the window is open, and log what the OS actually granted.
    private static void OnWindowOpenedReassertTransparency(object? sender, EventArgs e)
    {
        if (sender is not Window w)
            return;

        var hint = w.TransparencyLevelHint;
        if (hint.Count > 0 && hint[0] == WindowTransparencyLevel.Transparent)
            w.TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };

        BackdropBlur.DebugLog($"{w.GetType().Name} opened: hint={string.Join(",", hint)} actual={w.ActualTransparencyLevel} background={w.Background}");
    }

    public static void ConfigureClassicBlur(Window window, AppSettings settings)
    {
        var opacity = Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);
        var applied = BackdropBlur.Apply(window, window, settings, fillOpacity: opacity);
        window.Opacity = applied ? 1.0 : opacity;
    }

    /// <summary>Sizes and positions a window to cover the preferred (or primary) screen.</summary>
    public static void PositionFullScreen(Window window, AppSettings settings)
    {
        Screen? screen = null;
        if (settings.ScreenMode == ScreenPreference.SpecificScreen && !string.IsNullOrWhiteSpace(settings.PreferredScreenName))
        {
            screen = window.Screens.All.FirstOrDefault(s =>
                string.Equals(s.DisplayName, settings.PreferredScreenName, StringComparison.OrdinalIgnoreCase));
        }

        screen ??= window.Screens.Primary ?? window.Screens.All.FirstOrDefault();
        if (screen is null)
            return;

        var scale = UnitsPerDip(screen.Scaling);
        var bounds = screen.Bounds;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Position = new PixelPoint(bounds.X, bounds.Y);
        window.Width = bounds.Width / scale;
        window.Height = Math.Max(400, (bounds.Height / scale) - 1);
    }

    /// <summary>Avalonia screen/window coordinates are device pixels on Windows/Linux but points on macOS.</summary>
    internal static double UnitsPerDip(double scaling)
    {
        if (OperatingSystem.IsMacOS())
            return 1.0;
        return scaling <= 0 ? 1.0 : scaling;
    }

    internal static Color ResolveThemeSurfaceColor()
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
                AllowSetForegroundWindow(-1); // ASFW_ANY
                BringWindowToTop(hwnd);
                if (!SetForegroundWindow(hwnd) || GetForegroundWindow() != hwnd)
                {
                    var fg = GetForegroundWindow();
                    var fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;
                    var curThread = GetCurrentThreadId();
                    if (fgThread != 0 && fgThread != curThread)
                    {
                        AttachThreadInput(curThread, fgThread, true);
                        BringWindowToTop(hwnd);
                        SetForegroundWindow(hwnd);
                        AttachThreadInput(curThread, fgThread, false);
                    }
                }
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
                AllowSetForegroundWindow(-1); // ASFW_ANY
                BringWindowToTop(hwnd);
                if (!SetForegroundWindow(hwnd) || GetForegroundWindow() != hwnd)
                {
                    var fg = GetForegroundWindow();
                    var fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;
                    var curThread = GetCurrentThreadId();
                    if (fgThread != 0 && fgThread != curThread)
                    {
                        AttachThreadInput(curThread, fgThread, true);
                        BringWindowToTop(hwnd);
                        SetForegroundWindow(hwnd);
                        AttachThreadInput(curThread, fgThread, false);
                    }
                }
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

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ObjCSendBoolNInt(IntPtr receiver, IntPtr selector, nint arg);

    public static void ApplyTaskbarVisibility(bool showInTaskbar, params Window?[] windows)
    {
        foreach (var win in windows)
        {
            if (win is not null)
                win.ShowInTaskbar = showInTaskbar;
        }

        if (OperatingSystem.IsMacOS())
        {
            try
            {
                var nsAppCls = ObjCGetClass("NSApplication");
                var sharedSel = ObjCRegisterSelector("sharedApplication");
                var nsApp = ObjCSendIntPtr(nsAppCls, sharedSel);
                if (nsApp != IntPtr.Zero)
                {
                    var policySel = ObjCRegisterSelector("setActivationPolicy:");
                    // 0 = NSApplicationActivationPolicyRegular (in Dock), 1 = Accessory (hidden from Dock)
                    ObjCSendBoolNInt(nsApp, policySel, showInTaskbar ? 0 : 1);
                }
            }
            catch
            {
                // Ignore if unavailable.
            }
        }
    }

    public static bool DidForegroundActivationSucceed(Window window)
    {
        if (OperatingSystem.IsWindows())
        {
            var hwnd = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            return hwnd != IntPtr.Zero && GetForegroundWindow() == hwnd;
        }
        return window.IsActive;
    }

    public static bool IsExclusiveFullscreenForeground(Window? ownWindow)
    {
        if (!OperatingSystem.IsWindows())
            return false;

        try
        {
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero)
                return false;
            var ownHwnd = ownWindow?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (ownHwnd != IntPtr.Zero && fg == ownHwnd)
                return false;

            if (!GetWindowRect(fg, out var rect))
                return false;

            var mon = MonitorFromWindow(fg, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (mon == IntPtr.Zero)
                return false;

            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(mon, ref mi))
                return false;

            return rect.Left <= mi.rcMonitor.Left &&
                   rect.Top <= mi.rcMonitor.Top &&
                   rect.Right >= mi.rcMonitor.Right &&
                   rect.Bottom >= mi.rcMonitor.Bottom;
        }
        catch
        {
            return false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int dwProcessId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
}
