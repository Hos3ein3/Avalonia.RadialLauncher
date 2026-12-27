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
        var bgOpacity = settings.HighContrastTheme
            ? 1.0
            : Math.Clamp(settings.MenuBackgroundOpacityPercent / 100.0, 0.0, 1.0);
        // When menu background opacity is 100%, never show background blur.
        var wantsBlur = !settings.HighContrastTheme && bgOpacity < 0.999 && settings.BlurStrengthPercent > 0 && blurSupported;
        var opacity = settings.HighContrastTheme ? 1.0 : Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);
        var fullBleed = surfaceBorder is null || fullScreenBlurBackdrop;
        var menuBg = ResolveMenuBackgroundColor(settings);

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
        var osBlur = fallbackBlur && OperatingSystem.IsWindows();

        window.TransparencyLevelHint = osBlur
            ? new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent }
            : new[] { WindowTransparencyLevel.Transparent };

        if (fullBleed)
        {
            if (bgOpacity >= 0.999)
            {
                window.Background = new SolidColorBrush(menuBg);
            }
            else if (fallbackBlur)
            {
                var blurAlpha = (byte)Math.Clamp(Math.Round(6 + (settings.BlurStrengthPercent / 100.0) * 90), 6, 96);
                window.Background = new SolidColorBrush(Color.FromArgb(blurAlpha, menuBg.R, menuBg.G, menuBg.B));
            }
            else if (ThemeService.MenuBackgroundColorOverride is not null && bgOpacity > 0.0)
            {
                var bgAlpha = (byte)Math.Clamp(Math.Round(bgOpacity * 255.0), 0, 255);
                window.Background = new SolidColorBrush(Color.FromArgb(bgAlpha, menuBg.R, menuBg.G, menuBg.B));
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

        var cardAlpha = (byte)Math.Clamp(Math.Round(bgOpacity * 255.0), 0, 255);
        surfaceBorder!.Background = new SolidColorBrush(Color.FromArgb(cardAlpha, menuBg.R, menuBg.G, menuBg.B));
        surfaceBorder.Opacity = opacity;
    }

    private static Color ResolveMenuBackgroundColor(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.BackgroundColorHex) &&
            Color.TryParse(settings.BackgroundColorHex.Trim(), out var parsed))
            return parsed;
        return ThemeService.MenuBackgroundColorOverride ?? ResolveThemeSurfaceColor();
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
        var bgOpacity = settings.HighContrastTheme
            ? 1.0
            : Math.Clamp(settings.MenuBackgroundOpacityPercent / 100.0, 0.0, 1.0);
        var opacity = Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);
        if (bgOpacity >= 0.999)
        {
            BackdropBlur.Remove(window);
            window.Background = new SolidColorBrush(ResolveMenuBackgroundColor(settings));
            window.Opacity = opacity;
            return;
        }
        var applied = BackdropBlur.Apply(window, window, settings, fillOpacity: bgOpacity);
        if (!applied && ThemeService.MenuBackgroundColorOverride is { } bg)
            window.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(bgOpacity * 255), bg.R, bg.G, bg.B));
        window.Opacity = applied ? 1.0 : opacity;
    }

    /// <summary>
    /// Makes a full-screen menu window cover the OS taskbar / panel (Windows, Linux). macOS keeps its menu bar and Dock
    /// because real full screen there moves the window to its own Space.
    /// </summary>
    public static void ApplyHideShell(Window window, AppSettings settings)
    {
        if (OperatingSystem.IsMacOS())
            return;

        window.WindowState = settings.HideTaskbarWhileMenuOpen ? WindowState.FullScreen : WindowState.Normal;
    }

    /// <summary>Full-page prompts and pages (profiles, confirmations) always cover the taskbar / panel on Windows and Linux.</summary>
    public static void ApplyFullScreenPage(Window window)
    {
        if (!OperatingSystem.IsMacOS())
            window.WindowState = WindowState.FullScreen;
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
    /// <summary>
    /// A notification is above every other window of the app, the menus included, without taking the focus: it is raised to the top of the
    /// topmost windows now, and again every half second while it is on screen (a menu that opens or is activated meanwhile would cover it).
    /// </summary>
    public static void KeepOnTop(Window window)
    {
        void Raise()
        {
            try
            {
                if (!window.IsVisible)
                    return;
                if (OperatingSystem.IsWindows() && window.TryGetPlatformHandle()?.Handle is { } hwnd && hwnd != IntPtr.Zero)
                    SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);      // HWND_TOPMOST, no move, no size, no activation
                else
                {
                    window.Topmost = false;                                                         // other systems: topmost off and on puts it in front
                    window.Topmost = true;
                }
            }
            catch
            {
                // a window being closed: nothing to raise
            }
        }

        Raise();
        var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) =>
        {
            if (!window.IsVisible)
            {
                timer.Stop();
                return;
            }

            Raise();
        };
        window.Closed += (_, _) => timer.Stop();
        timer.Start();
    }

    /// <summary>
    /// Brings a page to the front now and again a moment later: the window that was in front (the menu, or the page that has just closed) can
    /// take the focus back while the new page is opening and would cover it - this puts the new page above it again.
    /// </summary>
    public static void BringToFrontSoon(Window window)
    {
        BringToFront(window);
        foreach (var delay in new[] { 120, 350 })
        {
            var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delay) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                if (window.IsVisible)
                    BringToFront(window);
            };
            timer.Start();
        }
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

    // ── Overlay native window flags & self-test probes ───────────────────────

    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080L;
    private const long WsExNoActivate = 0x08000000L;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;
    private const uint WmMouseActivate = 0x0021;
    private static readonly IntPtr MaNoActivate = new(3);
    private static readonly IntPtr HwndTopmost = new(-1);

    /// <summary>
    /// Applies OS-specific non-activating topmost overlay flags to <paramref name="window"/>
    /// without injecting into or hooking any other process.
    /// </summary>
    public static void ApplyOverlayWindowFlags(Window window, bool noActivate = true)
    {
        window.Topmost = true;
        window.ShowActivated = !noActivate;
        window.ShowInTaskbar = false;

        if (OperatingSystem.IsWindows())
        {
            ApplyWindowsOverlayFlags(window, noActivate);
        }
        else if (OperatingSystem.IsLinux())
        {
            ApplyX11OverlayHints(window);
        }
        else if (OperatingSystem.IsMacOS())
        {
            ApplyMacOverlayWindowLevel(window);
        }
    }

    private static void ApplyWindowsOverlayFlags(Window window, bool noActivate)
    {
        try
        {
            if (noActivate)
            {
                Win32Properties.AddWndProcHookCallback(window, OverlayWndProcHook);
            }

            var hwnd = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (hwnd == IntPtr.Zero)
                return;

            var exStyle = GetWindowLongPtrCompat(hwnd, GwlExStyle).ToInt64();
            exStyle |= WsExToolWindow;
            if (noActivate)
                exStyle |= WsExNoActivate;
            SetWindowLongPtrCompat(hwnd, GwlExStyle, new IntPtr(exStyle));
            SetWindowPos(hwnd, HwndTopmost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpFrameChanged);
        }
        catch
        {
            // Best-effort Win32 flags.
        }
    }

    private static IntPtr OverlayWndProcHook(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmMouseActivate)
        {
            handled = true;
            return MaNoActivate;
        }
        return IntPtr.Zero;
    }

    public static bool IsWindowVisibleNative(IntPtr hwnd) =>
        OperatingSystem.IsWindows() && hwnd != IntPtr.Zero && IsWindowVisible(hwnd);

    public static bool IsWindowCloakedDwm(IntPtr hwnd)
    {
        if (!OperatingSystem.IsWindows() || hwnd == IntPtr.Zero)
            return false;
        try
        {
            const int DwmwaCloaked = 14;
            if (DwmGetWindowAttribute(hwnd, DwmwaCloaked, out int cloaked, sizeof(int)) == 0)
                return cloaked != 0;
        }
        catch
        {
            // Ignore if DWM unavailable.
        }
        return false;
    }

    public static bool IsWindowAboveInZOrder(IntPtr upperHwnd, IntPtr lowerHwnd)
    {
        if (!OperatingSystem.IsWindows() || upperHwnd == IntPtr.Zero || lowerHwnd == IntPtr.Zero)
            return false;
        const uint GwHwndNext = 2;
        var cur = upperHwnd;
        var guard = 0;
        while (cur != IntPtr.Zero && guard++ < 512)
        {
            cur = GetWindow(cur, GwHwndNext);
            if (cur == lowerHwnd)
                return true;
        }
        return false;
    }

    private static IntPtr GetWindowLongPtrCompat(IntPtr hWnd, int nIndex) =>
        IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));

    private static IntPtr SetWindowLongPtrCompat(IntPtr hWnd, int nIndex, IntPtr dwNewLong) =>
        IntPtr.Size == 8 ? SetWindowLongPtr64(hWnd, nIndex, dwNewLong) : new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    // ── Linux X11 libX11 P/Invoke ────────────────────────────────────────────

    private static void ApplyX11OverlayHints(Window window)
    {
        try
        {
            var displayEnv = Environment.GetEnvironmentVariable("DISPLAY");
            if (string.IsNullOrWhiteSpace(displayEnv))
                return;

            var handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero)
                return;

            var dpy = XOpenDisplay(IntPtr.Zero);
            if (dpy == IntPtr.Zero)
                return;
            try
            {
                var atomType = XInternAtom(dpy, "_NET_WM_WINDOW_TYPE", false);
                var atomUtility = XInternAtom(dpy, "_NET_WM_WINDOW_TYPE_UTILITY", false);
                var atomAtom = XInternAtom(dpy, "ATOM", false);
                if (atomType != IntPtr.Zero && atomUtility != IntPtr.Zero && atomAtom != IntPtr.Zero)
                {
                    var prop = atomUtility;
                    XChangeProperty(dpy, handle, atomType, atomAtom, 32, 0 /* PropModeReplace */, ref prop, 1);
                }

                var atomState = XInternAtom(dpy, "_NET_WM_STATE", false);
                var atomAbove = XInternAtom(dpy, "_NET_WM_STATE_ABOVE", false);
                if (atomState != IntPtr.Zero && atomAbove != IntPtr.Zero && atomAtom != IntPtr.Zero)
                {
                    var prop = atomAbove;
                    XChangeProperty(dpy, handle, atomState, atomAtom, 32, 0, ref prop, 1);
                }

                var hints = new XWMHints
                {
                    flags = new IntPtr(1), // InputHint
                    input = 0              // false
                };
                XSetWMHints(dpy, handle, ref hints);
                XFlush(dpy);
            }
            finally
            {
                XCloseDisplay(dpy);
            }
        }
        catch
        {
            // Ignore when running under pure Wayland or if libX11 is unavailable.
        }
    }

    public static bool? CheckX11StateAbove(Window window)
    {
        if (!OperatingSystem.IsLinux())
            return null;
        try
        {
            var displayEnv = Environment.GetEnvironmentVariable("DISPLAY");
            if (string.IsNullOrWhiteSpace(displayEnv))
                return null;
            var handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero)
                return null;

            var dpy = XOpenDisplay(IntPtr.Zero);
            if (dpy == IntPtr.Zero)
                return null;
            try
            {
                var atomState = XInternAtom(dpy, "_NET_WM_STATE", false);
                var atomAbove = XInternAtom(dpy, "_NET_WM_STATE_ABOVE", false);
                if (atomState == IntPtr.Zero || atomAbove == IntPtr.Zero)
                    return false;

                var rc = XGetWindowProperty(dpy, handle, atomState, IntPtr.Zero, new IntPtr(64), false, IntPtr.Zero,
                    out _, out var actualFormat, out var nitems, out _, out var propPtr);
                if (rc != 0 || propPtr == IntPtr.Zero)
                    return false;
                try
                {
                    var count = nitems.ToInt32();
                    if (actualFormat == 32)
                    {
                        for (var i = 0; i < count; i++)
                        {
                            var val = Marshal.ReadIntPtr(propPtr, i * IntPtr.Size);
                            if (val == atomAbove)
                                return true;
                        }
                    }
                    return false;
                }
                finally
                {
                    XFree(propPtr);
                }
            }
            finally
            {
                XCloseDisplay(dpy);
            }
        }
        catch
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XWMHints
    {
        public IntPtr flags;
        public int input;
        public int initial_state;
        public IntPtr icon_pixmap;
        public IntPtr icon_window;
        public int icon_x;
        public int icon_y;
        public IntPtr icon_mask;
        public IntPtr window_group;
    }

    [DllImport("libX11.so.6")]
    private static extern IntPtr XOpenDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern IntPtr XInternAtom(IntPtr display, string atomName, [MarshalAs(UnmanagedType.I1)] bool onlyIfExists);

    [DllImport("libX11.so.6")]
    private static extern int XChangeProperty(IntPtr display, IntPtr w, IntPtr property, IntPtr type, int format, int mode, ref IntPtr data, int nelements);

    [DllImport("libX11.so.6")]
    private static extern int XSetWMHints(IntPtr display, IntPtr w, ref XWMHints wmhints);

    [DllImport("libX11.so.6")]
    private static extern int XFlush(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XGetWindowProperty(IntPtr display, IntPtr w, IntPtr property, IntPtr longOffset, IntPtr longLength,
        [MarshalAs(UnmanagedType.I1)] bool delete, IntPtr reqType, out IntPtr actualTypeReturn, out int actualFormatReturn,
        out IntPtr nitemsReturn, out IntPtr bytesAfterReturn, out IntPtr propReturn);

    [DllImport("libX11.so.6")]
    private static extern int XFree(IntPtr data);

    // ── macOS NSWindow overlay level & collectionBehavior (needs verification on a real Mac) ──

    private static IntPtr ResolveMacNsWindow(Window window)
    {
        var handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero)
            return IntPtr.Zero;

        // Avalonia's macOS platform handle may be NSWindow* or NSView*; check respondsToSelector:@selector(window)
        var respondsSel = ObjCRegisterSelector("respondsToSelector:");
        var windowSel = ObjCRegisterSelector("window");
        if (ObjCSendBoolIntPtr(handle, respondsSel, windowSel))
        {
            var win = ObjCSendIntPtr(handle, windowSel);
            if (win != IntPtr.Zero)
                return win;
        }
        return handle;
    }

    public static void ApplyMacOverlayWindowLevel(Window window)
    {
        if (!OperatingSystem.IsMacOS())
            return;
        try
        {
            var nsWin = ResolveMacNsWindow(window);
            if (nsWin == IntPtr.Zero)
                return;

            // needs verification on a real Mac: NSFloatingWindowLevel = 3, NSStatusWindowLevel = 25
            ObjCSendVoidNInt(nsWin, ObjCRegisterSelector("setLevel:"), 25);
            // NSWindowCollectionBehaviorCanJoinAllSpaces (1 << 0) | NSWindowCollectionBehaviorFullScreenAuxiliary (1 << 8) = 257
            ObjCSendVoidNUInt(nsWin, ObjCRegisterSelector("setCollectionBehavior:"), (nuint)257);
        }
        catch
        {
            // Ignore if native handle unavailable.
        }
    }

    public static (long? Level, ulong? CollectionBehavior) ReadMacOverlayWindowState(Window window)
    {
        if (!OperatingSystem.IsMacOS())
            return (null, null);
        try
        {
            var nsWin = ResolveMacNsWindow(window);
            if (nsWin == IntPtr.Zero)
                return (null, null);

            var level = (long)ObjCSendNInt(nsWin, ObjCRegisterSelector("level"));
            var behavior = ObjCSendNUInt(nsWin, ObjCRegisterSelector("collectionBehavior"));
            return (level, behavior);
        }
        catch
        {
            return (null, null);
        }
    }

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool ObjCSendBoolIntPtr(IntPtr receiver, IntPtr selector, IntPtr arg);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern void ObjCSendVoidNInt(IntPtr receiver, IntPtr selector, nint arg);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern void ObjCSendVoidNUInt(IntPtr receiver, IntPtr selector, nuint arg);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint ObjCSendNInt(IntPtr receiver, IntPtr selector);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern nuint ObjCSendNUInt(IntPtr receiver, IntPtr selector);
}
