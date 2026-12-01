using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;

namespace RadialLauncher.App.Services;

/// <summary>
/// Registers the user's configured "Open Menu Hotkey" (e.g. Ctrl+Alt+R) globally on macOS (Carbon RegisterEventHotKey)
/// and Windows (Win32 RegisterHotKey). Both are documented OS APIs (no low-level hooks, no injection).
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private readonly ILogger<GlobalHotkeyService>? _logger;
    private Action? _onHotkeyPressed;

    // macOS Carbon state
    private IntPtr _macHotKeyRef;
    private IntPtr _macHandlerRef;
    private EventHandlerDelegate? _macCallbackDelegate;

    // Windows Win32 state
    private Window? _winHostWindow;
    private bool _winRegistered;
    private const int WinHotKeyId = 0x524C; // 'RL'
    private const uint WmHotkey = 0x0312;

    // Linux X11 state
    private CancellationTokenSource? _x11LoopCts;

    public GlobalHotkeyService(ILogger<GlobalHotkeyService>? logger = null)
    {
        _logger = logger;
    }

    public void Register(string? shortcut, Action onPressed)
    {
        Unregister();
        _onHotkeyPressed = onPressed;

        if (string.IsNullOrWhiteSpace(shortcut))
            return;

        if (!TryParseShortcut(shortcut, out var ctrl, out var alt, out var shift, out var meta, out var key))
        {
            _logger?.LogWarning("Could not parse OpenMenuShortcut '{Shortcut}'.", shortcut);
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            RegisterMacHotkey(ctrl, alt, shift, meta, key);
        }
        else if (OperatingSystem.IsWindows())
        {
            RegisterWindowsHotkey(ctrl, alt, shift, meta, key);
        }
        else if (OperatingSystem.IsLinux())
        {
            RegisterLinuxHotkey(ctrl, alt, shift, meta, key, shortcut);
        }
    }

    public void Unregister()
    {
        if (OperatingSystem.IsMacOS())
        {
            if (_macHotKeyRef != IntPtr.Zero)
            {
                try { UnregisterEventHotKey(_macHotKeyRef); } catch { }
                _macHotKeyRef = IntPtr.Zero;
            }
            if (_macHandlerRef != IntPtr.Zero)
            {
                try { RemoveEventHandler(_macHandlerRef); } catch { }
                _macHandlerRef = IntPtr.Zero;
            }
        }
        else if (OperatingSystem.IsWindows())
        {
            if (_winRegistered && _winHostWindow is not null)
            {
                try
                {
                    var hwnd = _winHostWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                    if (hwnd != IntPtr.Zero)
                        UnregisterHotKey(hwnd, WinHotKeyId);
                }
                catch { }
                _winRegistered = false;
            }
        }
        else if (OperatingSystem.IsLinux())
        {
            _x11LoopCts?.Cancel();
            _x11LoopCts?.Dispose();
            _x11LoopCts = null;
        }
    }

    public void Dispose()
    {
        Unregister();
        if (_winHostWindow is not null)
        {
            try { _winHostWindow.Close(); } catch { }
            _winHostWindow = null;
        }
    }

    internal static bool TryParseShortcut(string shortcut, out bool ctrl, out bool alt, out bool shift, out bool meta, out string key)
    {
        ctrl = alt = shift = meta = false;
        key = string.Empty;

        var parts = shortcut.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return false;

        foreach (var raw in parts)
        {
            var token = raw.Trim();
            if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                ctrl = true;
            }
            else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase) ||
                     token.Equals("Option", StringComparison.OrdinalIgnoreCase))
            {
                alt = true;
            }
            else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                shift = true;
            }
            else if (token.Equals("Cmd", StringComparison.OrdinalIgnoreCase) ||
                     token.Equals("Command", StringComparison.OrdinalIgnoreCase) ||
                     token.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
                     token.Equals("Super", StringComparison.OrdinalIgnoreCase) ||
                     token.Equals("Meta", StringComparison.OrdinalIgnoreCase))
            {
                meta = true;
            }
            else
            {
                key = token;
            }
        }

        return !string.IsNullOrWhiteSpace(key);
    }

    // ── macOS Carbon RegisterEventHotKey ─────────────────────────────────────

    private void RegisterMacHotkey(bool ctrl, bool alt, bool shift, bool meta, string key)
    {
        if (!TryMapMacKeyCode(key, out var vk))
        {
            _logger?.LogWarning("Unsupported macOS global hotkey key '{Key}'.", key);
            return;
        }

        // Carbon modifier masks: cmdKey=256, shiftKey=512, optionKey=2048, controlKey=4096
        uint mods = 0;
        if (meta) mods |= 256;
        if (shift) mods |= 512;
        if (alt) mods |= 2048;
        if (ctrl) mods |= 4096;

        try
        {
            var target = GetApplicationEventTarget();
            var eventSpec = new EventTypeSpec
            {
                EventClass = 0x6B657962, // 'keyb' (kEventClassKeyboard)
                EventKind = 6            // kEventHotKeyPressed
            };

            _macCallbackDelegate ??= OnMacHotKeyEvent;
            var status = InstallEventHandler(target, _macCallbackDelegate, 1, ref eventSpec, IntPtr.Zero, out _macHandlerRef);
            if (status != 0)
            {
                _logger?.LogWarning("InstallEventHandler failed with OSStatus {Status}.", status);
                return;
            }

            var hotKeyId = new EventHotKeyID { Signature = 0x524C484B /* 'RLHK' */, Id = 1 };
            status = RegisterEventHotKey(vk, mods, hotKeyId, target, 0, out _macHotKeyRef);
            if (status != 0)
            {
                _logger?.LogWarning("RegisterEventHotKey failed for '{Key}' with OSStatus {Status}.", key, status);
                return;
            }

            _logger?.LogInformation("Registered macOS global hotkey (vk={Vk}, mods={Mods}).", vk, mods);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to register macOS global hotkey.");
        }
    }

    private int OnMacHotKeyEvent(IntPtr nextHandler, IntPtr theEvent, IntPtr userData)
    {
        Dispatcher.UIThread.Post(() => _onHotkeyPressed?.Invoke());
        return 0;
    }

    private static bool TryMapMacKeyCode(string key, out uint vk)
    {
        vk = key.ToUpperInvariant() switch
        {
            "A" => 0x00, "S" => 0x01, "D" => 0x02, "F" => 0x03, "H" => 0x04, "G" => 0x05,
            "Z" => 0x06, "X" => 0x07, "C" => 0x08, "V" => 0x09, "B" => 0x0B, "Q" => 0x0C,
            "W" => 0x0D, "E" => 0x0E, "R" => 0x0F, "Y" => 0x10, "T" => 0x11, "1" => 0x12,
            "2" => 0x13, "3" => 0x14, "4" => 0x15, "6" => 0x16, "5" => 0x17, "9" => 0x19,
            "7" => 0x1A, "8" => 0x1C, "0" => 0x1D, "O" => 0x1F, "U" => 0x20, "I" => 0x22,
            "P" => 0x23, "ENTER" => 0x24, "RETURN" => 0x24, "L" => 0x25, "J" => 0x26,
            "K" => 0x28, "N" => 0x2D, "M" => 0x2E, "TAB" => 0x30, "SPACE" => 0x31,
            "BACKSPACE" => 0x33, "ESCAPE" => 0x35, "ESC" => 0x35,
            "F1" => 0x7A, "F2" => 0x78, "F3" => 0x63, "F4" => 0x76, "F5" => 0x60, "F6" => 0x61,
            "F7" => 0x62, "F8" => 0x64, "F9" => 0x65, "F10" => 0x6D, "F11" => 0x67, "F12" => 0x6F,
            "LEFT" => 0x7B, "RIGHT" => 0x7C, "DOWN" => 0x7D, "UP" => 0x7E,
            _ => uint.MaxValue
        };
        return vk != uint.MaxValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTypeSpec
    {
        public uint EventClass;
        public uint EventKind;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventHotKeyID
    {
        public uint Signature;
        public uint Id;
    }

    private delegate int EventHandlerDelegate(IntPtr nextHandler, IntPtr theEvent, IntPtr userData);

    private const string CarbonLib = "/System/Library/Frameworks/Carbon.framework/Carbon";

    [DllImport(CarbonLib)]
    private static extern IntPtr GetApplicationEventTarget();

    [DllImport(CarbonLib)]
    private static extern int InstallEventHandler(IntPtr target, EventHandlerDelegate handler, uint numTypes, ref EventTypeSpec list, IntPtr userData, out IntPtr handlerRef);

    [DllImport(CarbonLib)]
    private static extern int RemoveEventHandler(IntPtr handlerRef);

    [DllImport(CarbonLib)]
    private static extern int RegisterEventHotKey(uint inHotKeyCode, uint inHotKeyModifiers, EventHotKeyID inHotKeyID, IntPtr inTarget, uint inOptions, out IntPtr outRef);

    [DllImport(CarbonLib)]
    private static extern int UnregisterEventHotKey(IntPtr inHotKey);

    // ── Windows Win32 RegisterHotKey (EA Javelin safe) ───────────────────────

    private void RegisterWindowsHotkey(bool ctrl, bool alt, bool shift, bool meta, string key)
    {
        if (!TryMapWindowsVk(key, out var vk))
            return;

        uint mods = 0x4000; // MOD_NOREPEAT
        if (alt) mods |= 0x0001;
        if (ctrl) mods |= 0x0002;
        if (shift) mods |= 0x0004;
        if (meta) mods |= 0x0008;

        Dispatcher.UIThread.Post(() =>
        {
            if (_winHostWindow is null)
            {
                _winHostWindow = new Window
                {
                    Width = 1,
                    Height = 1,
                    ShowInTaskbar = false,
                    SystemDecorations = SystemDecorations.None,
                    Opacity = 0,
                    IsHitTestVisible = false
                };
                _winHostWindow.Show();
                _winHostWindow.Hide();
                Win32Properties.AddWndProcHookCallback(_winHostWindow, WinHotKeyWndProc);
            }

            var hwnd = _winHostWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (hwnd != IntPtr.Zero)
                _winRegistered = RegisterHotKey(hwnd, WinHotKeyId, mods, vk);
        });
    }

    private IntPtr WinHotKeyWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == WinHotKeyId)
        {
            handled = true;
            Dispatcher.UIThread.Post(() => _onHotkeyPressed?.Invoke());
        }
        return IntPtr.Zero;
    }

    private static bool TryMapWindowsVk(string key, out uint vk)
    {
        if (key.Length == 1 && char.IsLetterOrDigit(key[0]))
        {
            vk = char.ToUpperInvariant(key[0]);
            return true;
        }
        vk = key.ToUpperInvariant() switch
        {
            "SPACE" => 0x20, "ENTER" => 0x0D, "RETURN" => 0x0D, "TAB" => 0x09, "ESCAPE" => 0x1B, "ESC" => 0x1B,
            "LEFT" => 0x25, "UP" => 0x26, "RIGHT" => 0x27, "DOWN" => 0x28,
            "F1" => 0x70, "F2" => 0x71, "F3" => 0x72, "F4" => 0x73, "F5" => 0x74, "F6" => 0x75,
            "F7" => 0x76, "F8" => 0x77, "F9" => 0x78, "F10" => 0x79, "F11" => 0x7A, "F12" => 0x7B,
            _ => 0
        };
        return vk != 0;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    // ── Linux (Bazzite KDE Wayland + X11 XGrabKey) ───────────────────────────

    private void RegisterLinuxHotkey(bool ctrl, bool alt, bool shift, bool meta, string key, string rawShortcut)
    {
        var session = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? string.Empty;
        var wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") ?? string.Empty;
        var desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? string.Empty;
        var isWayland = string.Equals(session, "wayland", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(wayland);
        var isKde = desktop.Contains("KDE", StringComparison.OrdinalIgnoreCase) || desktop.Contains("Plasma", StringComparison.OrdinalIgnoreCase);

        if (isWayland && isKde)
        {
            _ = Task.Run(() => RegisterBazziteKdeGlobalShortcutAsync(ctrl, alt, shift, meta, key, rawShortcut));
            return;
        }

        if (!isWayland)
        {
            StartX11GrabLoop(ctrl, alt, shift, meta, key);
        }
        else
        {
            _logger?.LogInformation("Wayland desktop '{Desktop}' requires binding '{Shortcut}' in compositor settings to '--show'.", desktop, rawShortcut);
        }
    }

    private async Task RegisterBazziteKdeGlobalShortcutAsync(bool ctrl, bool alt, bool shift, bool meta, string key, string rawShortcut)
    {
        try
        {
            // Bazzite is immutable: write ONLY inside user home (~/.local/share/applications and ~/.config/kglobalshortcutsrc).
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var appsDir = Path.Combine(home, ".local", "share", "applications");
            Directory.CreateDirectory(appsDir);

            var exe = Environment.ProcessPath ?? "RadialLauncher";
            var desktopPath = Path.Combine(appsDir, "radiallauncher-show.desktop");
            var desktopContent = $"""
                [Desktop Entry]
                Type=Application
                Name=Open RadialLauncher Menu
                Comment=Toggle RadialLauncher overlay menu
                Exec="{exe}" --show
                Terminal=false
                NoDisplay=true
                Categories=Utility;
                """;
            await File.WriteAllTextAsync(desktopPath, desktopContent).ConfigureAwait(false);

            var kwrite = CommandExists("kwriteconfig6") ? "kwriteconfig6"
                       : (CommandExists("kwriteconfig5") ? "kwriteconfig5" : null);
            if (kwrite is null)
            {
                _logger?.LogWarning("kwriteconfig6/5 not found; bind '{Shortcut}' to '\"{Exe}\" --show' in KDE Shortcuts.", rawShortcut, exe);
                return;
            }

            var kdeShortcut = FormatKdeShortcut(ctrl, alt, shift, meta, key);
            var xdgConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            var configRoot = string.IsNullOrWhiteSpace(xdgConfig) ? Path.Combine(home, ".config") : xdgConfig;
            var kglobalPath = Path.Combine(configRoot, "kglobalshortcutsrc");

            // needs verification on Bazzite KDE Plasma 6: kglobalshortcutsrc [services][radiallauncher-show.desktop] _launch
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = kwrite,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("--file");
            psi.ArgumentList.Add(kglobalPath);
            psi.ArgumentList.Add("--group");
            psi.ArgumentList.Add("services");
            psi.ArgumentList.Add("--group");
            psi.ArgumentList.Add("radiallauncher-show.desktop");
            psi.ArgumentList.Add("--key");
            psi.ArgumentList.Add("_launch");
            psi.ArgumentList.Add($"{kdeShortcut},none,Open RadialLauncher Menu");

            using (var proc = System.Diagnostics.Process.Start(psi))
            {
                if (proc is not null)
                    await proc.WaitForExitAsync().ConfigureAwait(false);
            }

            var reloader = CommandExists("qdbus6") ? "qdbus6" : (CommandExists("qdbus") ? "qdbus" : null);
            if (reloader is not null)
            {
                var rpsi = new System.Diagnostics.ProcessStartInfo { FileName = reloader, UseShellExecute = false, CreateNoWindow = true };
                rpsi.ArgumentList.Add("org.kde.KWin");
                rpsi.ArgumentList.Add("/KWin");
                rpsi.ArgumentList.Add("reconfigure");
                using var rproc = System.Diagnostics.Process.Start(rpsi);
                if (rproc is not null)
                    await rproc.WaitForExitAsync().ConfigureAwait(false);
            }

            _logger?.LogInformation("Registered Bazzite/KDE global shortcut '{Shortcut}' via {Tool} (needs verification on Bazzite KDE Plasma 6).", kdeShortcut, kwrite);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to register Bazzite/KDE global shortcut.");
        }
    }

    internal static string FormatKdeShortcut(bool ctrl, bool alt, bool shift, bool meta, string key)
    {
        var parts = new List<string>();
        if (ctrl) parts.Add("Ctrl");
        if (alt) parts.Add("Alt");
        if (shift) parts.Add("Shift");
        if (meta) parts.Add("Meta");
        parts.Add(key.Length == 1 ? key.ToUpperInvariant() : key);
        return string.Join("+", parts);
    }

    private static bool CommandExists(string name)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathEnv.Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            if (File.Exists(Path.Combine(dir, name)))
                return true;
        }
        return false;
    }

    private void StartX11GrabLoop(bool ctrl, bool alt, bool shift, bool meta, string key)
    {
        _x11LoopCts = new CancellationTokenSource();
        var ct = _x11LoopCts.Token;
        _ = Task.Run(() =>
        {
            try
            {
                var dpy = XOpenDisplay(IntPtr.Zero);
                if (dpy == IntPtr.Zero) return;
                try
                {
                    var root = XDefaultRootWindow(dpy);
                    var keysym = XStringToKeysym(key.Length == 1 ? key.ToLowerInvariant() : key);
                    if (keysym == IntPtr.Zero) return;
                    var keycode = XKeysymToKeycode(dpy, keysym);
                    if (keycode == 0) return;

                    uint mods = 0;
                    if (shift) mods |= 1;  // ShiftMask
                    if (ctrl) mods |= 4;   // ControlMask
                    if (alt) mods |= 8;    // Mod1Mask
                    if (meta) mods |= 64;  // Mod4Mask

                    // Grab with NumLock (Mod2Mask=16) and CapsLock (LockMask=2) combinations
                    uint[] lockVariants = { 0, 2, 16, 18 };
                    foreach (var lv in lockVariants)
                        XGrabKey(dpy, keycode, mods | lv, root, true, 1 /* GrabModeAsync */, 1);
                    XFlush(dpy);

                    var evBuffer = Marshal.AllocHGlobal(256);
                    try
                    {
                        while (!ct.IsCancellationRequested)
                        {
                            if (XPending(dpy) > 0)
                            {
                                XNextEvent(dpy, evBuffer);
                                var type = Marshal.ReadInt32(evBuffer);
                                if (type == 2) // KeyPress
                                    Dispatcher.UIThread.Post(() => _onHotkeyPressed?.Invoke());
                            }
                            else
                            {
                                Thread.Sleep(25);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(evBuffer);
                        foreach (var lv in lockVariants)
                            XUngrabKey(dpy, keycode, mods | lv, root);
                    }
                }
                finally
                {
                    XCloseDisplay(dpy);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "X11 global hotkey loop stopped.");
            }
        }, ct);
    }

    [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(IntPtr display);
    [DllImport("libX11.so.6")] private static extern int XCloseDisplay(IntPtr display);
    [DllImport("libX11.so.6")] private static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport("libX11.so.6")] private static extern IntPtr XStringToKeysym(string str);
    [DllImport("libX11.so.6")] private static extern int XKeysymToKeycode(IntPtr display, IntPtr keysym);
    [DllImport("libX11.so.6")] private static extern int XGrabKey(IntPtr display, int keycode, uint modifiers, IntPtr grabWindow, bool ownerEvents, int pointerMode, int keyboardMode);
    [DllImport("libX11.so.6")] private static extern int XUngrabKey(IntPtr display, int keycode, uint modifiers, IntPtr grabWindow);
    [DllImport("libX11.so.6")] private static extern int XPending(IntPtr display);
    [DllImport("libX11.so.6")] private static extern int XNextEvent(IntPtr display, IntPtr eventReturn);
    [DllImport("libX11.so.6")] private static extern int XFlush(IntPtr display);
}
