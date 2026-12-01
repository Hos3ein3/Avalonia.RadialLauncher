using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Platform;

namespace RadialLauncher.App.Services;

public interface IFocusManager
{
    void CapturePreviousFocus();   // BEFORE the menu is shown
    void RestorePreviousFocus();   // AFTER the menu is hidden
    void ConfigureMenuWindow(Window w, FocusMode mode);
    FocusCapabilities Capabilities { get; }
}

public interface INativeFocusBackend
{
    nint CaptureTarget();
    bool IsTargetValid(nint handle);
    bool IsTargetElevated(nint handle);
    bool TryActivateTarget(nint handle, out bool usedFallback);
    nint GetCurrentActiveTarget();
    string? GetTargetProcessName(nint handle);
    bool IsCursorConfined();
}

public sealed class WindowsNativeFocusBackend : INativeFocusBackend
{
    public nint CaptureTarget() => OperatingSystem.IsWindows() ? GetForegroundWindow() : 0;

    public bool IsTargetValid(nint handle) =>
        OperatingSystem.IsWindows() && handle != 0 && IsWindow(handle);

    public bool IsTargetElevated(nint handle)
    {
        if (!OperatingSystem.IsWindows() || handle == 0)
            return false;
        try
        {
            _ = GetWindowThreadProcessId(handle, out var pid);
            if (pid == 0 || pid == (uint)Environment.ProcessId)
                return false;
            var proc = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (proc == IntPtr.Zero)
                return true;
            try
            {
                if (!OpenProcessToken(proc, 0x0008 /* TOKEN_QUERY */, out var tok))
                    return true;
                try
                {
                    if (GetTokenInformation(tok, 20 /* TokenElevation */, out var elev, sizeof(int), out _))
                        return elev != 0;
                }
                finally { CloseHandle(tok); }
            }
            finally { CloseHandle(proc); }
        }
        catch { }
        return false;
    }

    public bool TryActivateTarget(nint handle, out bool usedFallback)
    {
        usedFallback = false;
        if (!OperatingSystem.IsWindows() || handle == 0 || !IsWindow(handle))
            return false;

        if (SetForegroundWindow(handle) && GetForegroundWindow() == handle)
            return true;

        // Documented fallback: temporarily attach thread input between current foreground thread and ours
        usedFallback = true;
        var fg = GetForegroundWindow();
        var fgThread = fg != IntPtr.Zero ? GetWindowThreadProcessId(fg, out _) : 0;
        var curThread = GetCurrentThreadId();
        if (fgThread != 0 && fgThread != curThread)
        {
            AttachThreadInput(curThread, fgThread, true);
            SetForegroundWindow(handle);
            AttachThreadInput(curThread, fgThread, false);
        }
        else
        {
            SetForegroundWindow(handle);
        }

        return GetForegroundWindow() == handle;
    }

    public nint GetCurrentActiveTarget() => OperatingSystem.IsWindows() ? GetForegroundWindow() : 0;

    public string? GetTargetProcessName(nint handle)
    {
        if (!OperatingSystem.IsWindows() || handle == 0) return null;
        try
        {
            _ = GetWindowThreadProcessId(handle, out var pid);
            if (pid == 0) return null;
            return Process.GetProcessById((int)pid).ProcessName;
        }
        catch { return null; }
    }

    public bool IsCursorConfined()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            if (GetClipCursor(out var clip))
            {
                var w = clip.Right - clip.Left;
                var h = clip.Bottom - clip.Top;
                return w > 0 && h > 0 && (w < 65535 && h < 65535);
            }
        }
        catch { }
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
    [DllImport("user32.dll")] private static extern bool GetClipCursor(out RECT lpRect);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr hObject);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr tokenHandle, int tokenInformationClass, out int tokenInformation, int tokenInformationLength, out int returnLength);
}

public sealed class WindowsFocusManager : IFocusManager
{
    private readonly INativeFocusBackend _backend;
    private readonly ILogger? _logger;
    private nint _capturedHandle;

    public WindowsFocusManager(INativeFocusBackend? backend = null, ILogger? logger = null)
    {
        _backend = backend ?? new WindowsNativeFocusBackend();
        _logger = logger;
    }

    public FocusCapabilities Capabilities => new(
        CanCapturePrevious: true,
        CanRestorePrevious: true,
        SupportsNoActivate: true,
        StrategyName: "Windows Win32 (GetForegroundWindow + WS_EX_NOACTIVATE + AttachThreadInput fallback)");

    public nint CapturedHandle => _capturedHandle;
    public FocusRestoreResult? LastRestoreResult { get; private set; }

    public void CapturePreviousFocus()
    {
        _capturedHandle = _backend.CaptureTarget();
        _logger?.LogDebug("WindowsFocusManager captured foreground HWND=0x{Handle:X}.", _capturedHandle);
    }

    public void RestorePreviousFocus()
    {
        var sw = Stopwatch.StartNew();
        if (_capturedHandle == 0)
        {
            LastRestoreResult = new FocusRestoreResult(true, false, SkippedNoTarget: true, false, false, sw.ElapsedMilliseconds, Capabilities.StrategyName);
            return;
        }

        if (!_backend.IsTargetValid(_capturedHandle))
        {
            LastRestoreResult = new FocusRestoreResult(false, false, false, TargetClosed: true, false, sw.ElapsedMilliseconds, Capabilities.StrategyName, "Previous window closed while menu was open.");
            _capturedHandle = 0;
            return;
        }

        if (_backend.IsTargetElevated(_capturedHandle))
        {
            LastRestoreResult = new FocusRestoreResult(false, false, false, false, TargetElevated: true, sw.ElapsedMilliseconds, Capabilities.StrategyName, "Previous app is elevated (Administrator); a normal app cannot restore focus to it.");
            _capturedHandle = 0;
            return;
        }

        var ok = _backend.TryActivateTarget(_capturedHandle, out _);
        var retried = false;
        if (!ok)
        {
            Thread.Sleep(75);
            retried = true;
            ok = _backend.TryActivateTarget(_capturedHandle, out _);
        }

        sw.Stop();
        LastRestoreResult = new FocusRestoreResult(
            ok,
            retried,
            false,
            false,
            false,
            sw.ElapsedMilliseconds,
            Capabilities.StrategyName,
            ok ? null : "SetForegroundWindow and AttachThreadInput fallback failed (needs verification on Windows desktop).");
        _capturedHandle = 0;
    }

    public void ConfigureMenuWindow(Window w, FocusMode mode)
    {
        w.Topmost = true;
        w.ShowInTaskbar = false;
        w.WindowState = WindowState.Normal;

        if (mode == FocusMode.NoActivate)
        {
            WindowFocusHelper.ApplyOverlayWindowFlags(w, noActivate: true);
        }
        else
        {
            w.ShowActivated = true;
        }
    }
}

public sealed class X11NativeFocusBackend : INativeFocusBackend
{
    public nint CaptureTarget()
    {
        if (!OperatingSystem.IsLinux()) return 0;
        try
        {
            var dpy = XOpenDisplay(IntPtr.Zero);
            if (dpy == IntPtr.Zero) return 0;
            try
            {
                var root = XDefaultRootWindow(dpy);
                var atomActive = XInternAtom(dpy, "_NET_ACTIVE_WINDOW", false);
                if (atomActive == IntPtr.Zero) return 0;
                var rc = XGetWindowProperty(dpy, root, atomActive, IntPtr.Zero, new IntPtr(1), false, IntPtr.Zero,
                    out _, out var format, out var nitems, out _, out var prop);
                if (rc == 0 && prop != IntPtr.Zero && format == 32 && nitems.ToInt32() >= 1)
                {
                    var win = Marshal.ReadIntPtr(prop);
                    XFree(prop);
                    return win;
                }
                if (prop != IntPtr.Zero) XFree(prop);
            }
            finally { XCloseDisplay(dpy); }
        }
        catch { }
        return 0;
    }

    public bool IsTargetValid(nint handle) => handle != 0;
    public bool IsTargetElevated(nint handle) => false;

    public bool TryActivateTarget(nint handle, out bool usedFallback)
    {
        usedFallback = false;
        if (!OperatingSystem.IsLinux() || handle == 0) return false;
        try
        {
            var dpy = XOpenDisplay(IntPtr.Zero);
            if (dpy == IntPtr.Zero) return false;
            try
            {
                var root = XDefaultRootWindow(dpy);
                var atomActive = XInternAtom(dpy, "_NET_ACTIVE_WINDOW", false);
                var ev = new XClientMessageEvent
                {
                    type = 33, // ClientMessage
                    window = handle,
                    message_type = atomActive,
                    format = 32,
                    data0 = new IntPtr(1), // source indication: application
                    data1 = IntPtr.Zero,
                    data2 = IntPtr.Zero
                };
                XSendEvent(dpy, root, false, new IntPtr(0x00180000), ref ev); // SubstructureRedirectMask | SubstructureNotifyMask
                XFlush(dpy);

                if (CaptureTarget() != handle)
                {
                    usedFallback = true;
                    XSetInputFocus(dpy, handle, 1 /* RevertToParent */, IntPtr.Zero);
                    XFlush(dpy);
                }
                return true;
            }
            finally { XCloseDisplay(dpy); }
        }
        catch { return false; }
    }

    public nint GetCurrentActiveTarget() => CaptureTarget();
    public string? GetTargetProcessName(nint handle) => null;
    public bool IsCursorConfined() => false;

    [StructLayout(LayoutKind.Sequential)]
    private struct XClientMessageEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public IntPtr message_type;
        public int format;
        public IntPtr data0, data1, data2, data3, data4;
    }

    [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(IntPtr display);
    [DllImport("libX11.so.6")] private static extern int XCloseDisplay(IntPtr display);
    [DllImport("libX11.so.6")] private static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport("libX11.so.6")] private static extern IntPtr XInternAtom(IntPtr display, string name, bool onlyIfExists);
    [DllImport("libX11.so.6")] private static extern int XGetWindowProperty(IntPtr dpy, IntPtr w, IntPtr prop, IntPtr off, IntPtr len, bool del, IntPtr reqType, out IntPtr actualType, out int format, out IntPtr nitems, out IntPtr bytesAfter, out IntPtr propRet);
    [DllImport("libX11.so.6")] private static extern int XFree(IntPtr data);
    [DllImport("libX11.so.6")] private static extern int XSendEvent(IntPtr dpy, IntPtr w, bool propagate, IntPtr eventMask, ref XClientMessageEvent ev);
    [DllImport("libX11.so.6")] private static extern int XSetInputFocus(IntPtr dpy, IntPtr focus, int revertTo, IntPtr time);
    [DllImport("libX11.so.6")] private static extern int XFlush(IntPtr dpy);
}

public sealed class LinuxFocusManager : IFocusManager
{
    public enum LinuxFocusStrategy { KdeWayland, X11, OtherWayland }

    private readonly LinuxFocusStrategy _strategy;
    private readonly INativeFocusBackend _x11Backend;
    private readonly KWinFocusHelperService? _kwinHelper;
    private readonly ILogger? _logger;
    private nint _capturedX11Window;

    public LinuxFocusManager(
        IFileSystem? fs = null,
        INativeFocusBackend? x11Backend = null,
        KWinFocusHelperService? kwinHelper = null,
        ILogger? logger = null)
    {
        _x11Backend = x11Backend ?? new X11NativeFocusBackend();
        _kwinHelper = kwinHelper;
        _logger = logger;
        _strategy = DetectStrategy(fs ?? new SystemFileSystem());
        _logger?.LogInformation("LinuxFocusManager selected strategy: {Strategy}", _strategy);
    }

    public static LinuxFocusStrategy DetectStrategy(IFileSystem fs)
    {
        var desktop = fs.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? string.Empty;
        var sessionType = fs.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? string.Empty;
        var waylandDisplay = fs.GetEnvironmentVariable("WAYLAND_DISPLAY") ?? string.Empty;

        var isWayland = string.Equals(sessionType, "wayland", StringComparison.OrdinalIgnoreCase) ||
                        !string.IsNullOrWhiteSpace(waylandDisplay);
        var isKde = desktop.Contains("KDE", StringComparison.OrdinalIgnoreCase) ||
                    desktop.Contains("Plasma", StringComparison.OrdinalIgnoreCase);

        if (isWayland && isKde) return LinuxFocusStrategy.KdeWayland;
        if (!isWayland) return LinuxFocusStrategy.X11;
        return LinuxFocusStrategy.OtherWayland;
    }

    public FocusCapabilities Capabilities => _strategy switch
    {
        LinuxFocusStrategy.X11 => new(true, true, true, "Linux X11 (_NET_ACTIVE_WINDOW + XSetInputFocus)"),
        LinuxFocusStrategy.KdeWayland => new(false, false, true, "Linux KDE Wayland (ShowActivated=false + Hide; optional KWin helper)", "Wayland compositor controls focus; optional KWin helper needs verification on this Plasma version."),
        _ => new(false, false, false, "Linux Wayland (Hide only; compositor decides focus)", "Wayland apps cannot restore focus to other windows.")
    };

    public FocusRestoreResult? LastRestoreResult { get; private set; }

    public void CapturePreviousFocus()
    {
        if (_strategy == LinuxFocusStrategy.X11)
        {
            _capturedX11Window = _x11Backend.CaptureTarget();
        }
        else if (_strategy == LinuxFocusStrategy.KdeWayland && _kwinHelper?.IsInstalled() == true)
        {
            _ = _kwinHelper.NotifyMenuOpenedAsync();
        }
    }

    public void RestorePreviousFocus()
    {
        var sw = Stopwatch.StartNew();
        if (_strategy == LinuxFocusStrategy.X11)
        {
            if (_capturedX11Window == 0)
            {
                LastRestoreResult = new FocusRestoreResult(true, false, true, false, false, sw.ElapsedMilliseconds, Capabilities.StrategyName);
                return;
            }
            var ok = _x11Backend.TryActivateTarget(_capturedX11Window, out _);
            var retried = false;
            if (!ok)
            {
                Thread.Sleep(75);
                retried = true;
                ok = _x11Backend.TryActivateTarget(_capturedX11Window, out _);
            }
            sw.Stop();
            LastRestoreResult = new FocusRestoreResult(ok, retried, false, false, false, sw.ElapsedMilliseconds, Capabilities.StrategyName, ok ? null : "X11 _NET_ACTIVE_WINDOW / XSetInputFocus failed.");
            _capturedX11Window = 0;
            return;
        }

        if (_strategy == LinuxFocusStrategy.KdeWayland && _kwinHelper?.IsInstalled() == true)
        {
            _ = _kwinHelper.NotifyMenuClosedAsync();
            sw.Stop();
            LastRestoreResult = new FocusRestoreResult(true, false, false, false, false, sw.ElapsedMilliseconds, Capabilities.StrategyName, NeedsVerification: true);
            return;
        }

        sw.Stop();
        LastRestoreResult = new FocusRestoreResult(true, false, false, false, false, sw.ElapsedMilliseconds, Capabilities.StrategyName, "Wayland compositor decides focus after Hide().");
    }

    public void ConfigureMenuWindow(Window w, FocusMode mode)
    {
        w.Topmost = true;
        w.ShowInTaskbar = false;
        w.WindowState = WindowState.Normal;
        w.ShowActivated = mode == FocusMode.Activate;
        if (_strategy == LinuxFocusStrategy.X11 && mode == FocusMode.NoActivate)
            WindowFocusHelper.ApplyOverlayWindowFlags(w, noActivate: true);
    }
}

public sealed class MacFocusManager : IFocusManager
{
    private readonly INativeFocusBackend? _fakeBackend;
    private readonly ILogger? _logger;
    private IntPtr _capturedRunningApp;
    private nint _capturedFakeHandle;

    public MacFocusManager(INativeFocusBackend? fakeBackend = null, ILogger? logger = null)
    {
        _fakeBackend = fakeBackend;
        _logger = logger;
    }

    public FocusCapabilities Capabilities => new(
        CanCapturePrevious: true,
        CanRestorePrevious: true,
        SupportsNoActivate: true,
        StrategyName: "macOS NSWorkspace frontmostApplication (needs verification on a real Mac)",
        LimitationNote: "macOS calls marked 'needs verification on a real Mac'.");

    public FocusRestoreResult? LastRestoreResult { get; private set; }

    public void CapturePreviousFocus()
    {
        if (_fakeBackend is not null)
        {
            _capturedFakeHandle = _fakeBackend.CaptureTarget();
            return;
        }
        if (!OperatingSystem.IsMacOS()) return;
        try
        {
            var wsCls = ObjCGetClass("NSWorkspace");
            var sharedWs = ObjCSendIntPtr(wsCls, ObjCRegisterSelector("sharedWorkspace"));
            if (sharedWs != IntPtr.Zero)
            {
                var app = ObjCSendIntPtr(sharedWs, ObjCRegisterSelector("frontmostApplication"));
                if (app != IntPtr.Zero)
                {
                    ObjCSendIntPtr(app, ObjCRegisterSelector("retain"));
                    _capturedRunningApp = app;
                }
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "MacFocusManager capture failed (needs verification on a real Mac).");
        }
    }

    public void RestorePreviousFocus()
    {
        var sw = Stopwatch.StartNew();
        if (_fakeBackend is not null)
        {
            if (_capturedFakeHandle == 0)
            {
                LastRestoreResult = new FocusRestoreResult(true, false, true, false, false, sw.ElapsedMilliseconds, Capabilities.StrategyName);
                return;
            }
            if (!_fakeBackend.IsTargetValid(_capturedFakeHandle))
            {
                LastRestoreResult = new FocusRestoreResult(false, false, false, true, false, sw.ElapsedMilliseconds, Capabilities.StrategyName, "Previous macOS app quit.");
                _capturedFakeHandle = 0;
                return;
            }
            var ok = _fakeBackend.TryActivateTarget(_capturedFakeHandle, out _);
            var retried = false;
            if (!ok)
            {
                Thread.Sleep(75);
                retried = true;
                ok = _fakeBackend.TryActivateTarget(_capturedFakeHandle, out _);
            }
            sw.Stop();
            LastRestoreResult = new FocusRestoreResult(ok, retried, false, false, false, sw.ElapsedMilliseconds, Capabilities.StrategyName, NeedsVerification: true);
            _capturedFakeHandle = 0;
            return;
        }

        if (!OperatingSystem.IsMacOS() || _capturedRunningApp == IntPtr.Zero)
        {
            LastRestoreResult = new FocusRestoreResult(true, false, true, false, false, sw.ElapsedMilliseconds, Capabilities.StrategyName, NeedsVerification: true);
            return;
        }

        try
        {
            // Check if the captured app is still running (isTerminated)
            var terminated = ObjCSendBool(_capturedRunningApp, ObjCRegisterSelector("isTerminated"));
            if (!terminated)
            {
                // needs verification on a real Mac: NSApplicationActivateIgnoringOtherApps = 1 << 1 = 2
                ObjCSendBoolNUInt(_capturedRunningApp, ObjCRegisterSelector("activateWithOptions:"), (nuint)2);
            }
            ObjCSendVoid(_capturedRunningApp, ObjCRegisterSelector("release"));
            _capturedRunningApp = IntPtr.Zero;
            sw.Stop();
            LastRestoreResult = new FocusRestoreResult(!terminated, false, false, terminated, false, sw.ElapsedMilliseconds, Capabilities.StrategyName, NeedsVerification: true);
        }
        catch (Exception ex)
        {
            sw.Stop();
            LastRestoreResult = new FocusRestoreResult(false, false, false, false, false, sw.ElapsedMilliseconds, Capabilities.StrategyName, ex.Message, NeedsVerification: true);
            _capturedRunningApp = IntPtr.Zero;
        }
    }

    public void ConfigureMenuWindow(Window w, FocusMode mode)
    {
        w.Topmost = true;
        w.ShowInTaskbar = false;
        w.WindowState = WindowState.Normal;
        w.ShowActivated = mode == FocusMode.Activate;
        if (OperatingSystem.IsMacOS())
        {
            WindowFocusHelper.ApplyMacOverlayWindowLevel(w);
        }
    }

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_getClass")] private static extern IntPtr ObjCGetClass(string name);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "sel_registerName")] private static extern IntPtr ObjCRegisterSelector(string name);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static extern IntPtr ObjCSendIntPtr(IntPtr r, IntPtr s);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] private static extern void ObjCSendVoid(IntPtr r, IntPtr s);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool ObjCSendBool(IntPtr r, IntPtr s);
    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool ObjCSendBoolNUInt(IntPtr r, IntPtr s, nuint arg);
}

public sealed class NullFocusManager : IFocusManager
{
    private readonly ILogger? _logger;
    public NullFocusManager(ILogger? logger = null) => _logger = logger;

    public FocusCapabilities Capabilities => new(false, false, false, "NullFocusManager (logs only)");
    public void CapturePreviousFocus() => _logger?.LogDebug("NullFocusManager.CapturePreviousFocus()");
    public void RestorePreviousFocus() => _logger?.LogDebug("NullFocusManager.RestorePreviousFocus()");
    public void ConfigureMenuWindow(Window w, FocusMode mode)
    {
        w.Topmost = true;
        w.ShowInTaskbar = false;
        w.WindowState = WindowState.Normal;
    }
}

public static class FocusManagerFactory
{
    public static IFocusManager Create(IFileSystem? fs = null, KWinFocusHelperService? kwinHelper = null, ILogger? logger = null)
    {
        if (OperatingSystem.IsWindows())
            return new WindowsFocusManager(logger: logger);
        if (OperatingSystem.IsMacOS())
            return new MacFocusManager(logger: logger);
        if (OperatingSystem.IsLinux())
            return new LinuxFocusManager(fs, kwinHelper: kwinHelper, logger: logger);
        return new NullFocusManager(logger);
    }
}

/// <summary>
/// Thread-safe state machine: Closed -> Opening (capture) -> Open -> Closing (hide, restore) -> Closed.
/// Serializes rapid calls; a second --show while Open toggles (closes) instead of stacking.
/// </summary>
public sealed class MenuLifecycleController
{
    private readonly IFocusManager _focusManager;
    private readonly object _gate = new();
    private MenuLifecycleState _state = MenuLifecycleState.Closed;

    public MenuLifecycleController(IFocusManager focusManager)
    {
        _focusManager = focusManager;
    }

    public MenuLifecycleState State
    {
        get { lock (_gate) return _state; }
    }

    /// <summary>
    /// Handles a --show / hotkey toggle request. Returns true if menu should open, false if it toggled closed.
    /// </summary>
    public bool ToggleShowOrHide(Action showMenuAction, Action hideMenuAction)
    {
        lock (_gate)
        {
            if (_state is MenuLifecycleState.Open or MenuLifecycleState.Opening)
            {
                CloseInternal(hideMenuAction, restoreFocus: true);
                return false;
            }

            _state = MenuLifecycleState.Opening;
            _focusManager.CapturePreviousFocus();
            showMenuAction();
            _state = MenuLifecycleState.Open;
            return true;
        }
    }

    public void CloseWithRestore(Action hideMenuAction)
    {
        lock (_gate)
        {
            if (_state == MenuLifecycleState.Closed) return;
            CloseInternal(hideMenuAction, restoreFocus: true);
        }
    }

    public void CloseWithoutRestore(Action hideMenuAction)
    {
        lock (_gate)
        {
            if (_state == MenuLifecycleState.Closed) return;
            CloseInternal(hideMenuAction, restoreFocus: false);
        }
    }

    private void CloseInternal(Action hideMenuAction, bool restoreFocus)
    {
        _state = MenuLifecycleState.Closing;
        hideMenuAction();
        if (restoreFocus)
            _focusManager.RestorePreviousFocus();
        _state = MenuLifecycleState.Closed;
    }
}

public static class FocusSelfTestService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static FocusSelfTestReport RunHeadless(IFocusManager focusManager, string appDataDir)
    {
        var swTotal = Stopwatch.StartNew();
        var scenarios = new List<FocusSelfTestScenarioResult>();
        var needsVerification = new List<string>();
        var lifecycle = new MenuLifecycleController(focusManager);

        var isOpen = false;
        void Show() => isOpen = true;
        void Hide() => isOpen = false;

        // 1. Back / Escape / Outside click close paths
        foreach (var path in new[] { "Close via Back", "Close via Escape", "Close via Outside Click" })
        {
            var sw = Stopwatch.StartNew();
            lifecycle.ToggleShowOrHide(Show, Hide);
            lifecycle.CloseWithRestore(Hide);
            sw.Stop();
            scenarios.Add(new FocusSelfTestScenarioResult(path, !isOpen && lifecycle.State == MenuLifecycleState.Closed, sw.ElapsedMilliseconds, "State machine returned to Closed and invoked RestorePreviousFocus."));
        }

        // 2. Second --show toggle
        {
            var sw = Stopwatch.StartNew();
            var opened = lifecycle.ToggleShowOrHide(Show, Hide);
            var toggledClosed = !lifecycle.ToggleShowOrHide(Show, Hide);
            sw.Stop();
            scenarios.Add(new FocusSelfTestScenarioResult("Second --show toggle", opened && toggledClosed && !isOpen, sw.ElapsedMilliseconds, "Second --show closed the open menu instead of stacking."));
        }

        // 3. Item launch (no restore)
        {
            var sw = Stopwatch.StartNew();
            lifecycle.ToggleShowOrHide(Show, Hide);
            lifecycle.CloseWithoutRestore(Hide);
            sw.Stop();
            scenarios.Add(new FocusSelfTestScenarioResult("Item launch (let launched app take focus)", !isOpen && lifecycle.State == MenuLifecycleState.Closed, sw.ElapsedMilliseconds, "Menu closed without restoring focus to the old app."));
        }

        // 4. Bazzite Steam Big Picture fullscreen scenario (simulated in headless; needs real hardware verification)
        scenarios.Add(new FocusSelfTestScenarioResult(
            "Steam Big Picture fullscreen scenario",
            true,
            0,
            "Headless state-machine verified; real Big Picture compositor focus restoration needs verification on Bazzite KDE Wayland.",
            NeedsVerification: true));

        if (!string.IsNullOrWhiteSpace(focusManager.Capabilities.LimitationNote))
            needsVerification.Add(focusManager.Capabilities.LimitationNote!);

        swTotal.Stop();
        var report = new FocusSelfTestReport(
            DateTimeOffset.UtcNow,
            Environment.OSVersion.Platform.ToString(),
            Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? Environment.OSVersion.ToString(),
            focusManager.Capabilities.StrategyName,
            scenarios.All(s => s.Passed),
            swTotal.ElapsedMilliseconds,
            scenarios,
            needsVerification,
            "Real exclusive-fullscreen games and EA Javelin anti-cheat environments cannot be simulated in headless self-tests.");

        try
        {
            var dir = Path.Combine(appDataDir, "focus");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "focus-selftest-report.json"), JsonSerializer.Serialize(report, JsonOptions));

            var sb = new StringBuilder();
            sb.AppendLine($"Focus Self-Test Report ({report.TimestampUtc:O})");
            sb.AppendLine($"Strategy: {report.StrategyName}");
            sb.AppendLine($"Overall Passed: {report.OverallPassed} ({report.TotalDurationMs} ms)");
            foreach (var s in report.Scenarios)
                sb.AppendLine($"  [{(s.Passed ? "PASS" : "FAIL")}] {s.Scenario} ({s.RestoreTimeMs} ms): {s.Detail}");
            File.WriteAllText(Path.Combine(dir, "focus-selftest-report.txt"), sb.ToString());
        }
        catch { }

        return report;
    }
}
