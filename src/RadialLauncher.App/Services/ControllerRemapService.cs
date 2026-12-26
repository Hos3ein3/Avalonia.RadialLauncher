using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Services;

/// <summary>
/// Runs the controller mapper: reads the controller at a high rate, feeds the active profile to <see cref="ControllerRemapEngine"/>,
/// switches profiles by the program in front, drives the light bar and stays quiet while one of the launcher's menus is open.
/// </summary>
public sealed class ControllerRemapService : IDisposable
{
    private readonly IGamepadInputService _gamepad;
    private readonly ControllerRemapEngine _engine;
    private readonly object _gate = new();
    private ControllerRemapSettings _settings = new();
    private bool _active;
    private long _lastTicks;
    private Timer? _autoTimer;
    private Timer? _lightTimer;
    private DispatcherTimer? _menuTimer;
    private volatile bool _menuOpen;
    private Func<bool>? _isMenuVisible;
    private ControllerRemapProfile? _manual;       // chosen by a profile-switch button until the program in front changes
    private string? _lastForeground;
    private double _hue;

    /// <summary>Raised on the UI thread when the active profile changes (auto-switch or a button).</summary>
    public event Action<string>? ProfileChanged;
    public ControllerRemapProfile ActiveProfile { get; private set; } = new();

    /// <summary>Latest reading, for the "live view" in Settings.</summary>
    public GamepadSnapshot? LastSnapshot { get; private set; }

    public ControllerRemapService(IGamepadInputService gamepad, ISyntheticInputService output)
    {
        _gamepad = gamepad;
        _engine = new ControllerRemapEngine(output);
        _engine.ProfileStep += StepProfile;
    }

    public void SetMenuVisibleProbe(Func<bool> isMenuVisible) => _isMenuVisible = isMenuVisible;

    public void Configure(ControllerRemapSettings settings)
    {
        lock (_gate)
        {
            _settings = settings.Clone();
            _settings.EnsureDefaults();
            _manual = null;
            ActiveProfile = ResolveProfile();
            _engine.Profile = ActiveProfile;
        }

        if (settings.Enabled && !_active)
            Start();
        else if (!settings.Enabled && _active)
            Stop();
    }

    private void Start()
    {
        _active = true;
        _lastTicks = Stopwatch.GetTimestamp();
        _gamepad.PollIntervalMs = 8;
        _gamepad.SnapshotUpdated += OnSnapshot;
        _autoTimer = new Timer(_ => AutoSwitch(), null, 500, 1000);
        _lightTimer = new Timer(_ => Lightbar(), null, 500, 120);
        Dispatcher.UIThread.Post(() =>
        {
            _menuTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _menuTimer.Tick += (_, _) => _menuOpen = _isMenuVisible?.Invoke() == true;
            _menuTimer.Start();
        });
    }

    private void Stop()
    {
        _active = false;
        _gamepad.SnapshotUpdated -= OnSnapshot;
        _gamepad.PollIntervalMs = 33;
        _autoTimer?.Dispose();
        _lightTimer?.Dispose();
        _autoTimer = _lightTimer = null;
        Dispatcher.UIThread.Post(() => { _menuTimer?.Stop(); _menuTimer = null; });
        lock (_gate)
            _engine.ReleaseAll();
    }

    private void OnSnapshot(GamepadSnapshot s)
    {
        LastSnapshot = s;
        var now = Stopwatch.GetTimestamp();
        var dt = (now - _lastTicks) / (double)Stopwatch.Frequency;
        _lastTicks = now;

        lock (_gate)
        {
            if (_settings.PauseWhileMenuOpen && _menuOpen)
            {
                _engine.ReleaseAll();
                return;
            }

            _engine.Process(s, dt);
        }
    }

    // ── profiles ─────────────────────────────────────────────────────────────

    private ControllerRemapProfile ResolveProfile() =>
        _settings.ResolveProfile(_manual?.Id, _settings.AutoSwitch ? ForegroundProcess.CurrentName() : null,
            name => { try { return Process.GetProcessesByName(name).Length > 0; } catch { return false; } });

    /// <summary>The program whose window is in front (null when the system does not say), for the Games tab.</summary>
    public string? ForegroundName => _lastForeground;

    private void AutoSwitch()
    {
        if (!_active)
            return;

        ControllerRemapProfile next;
        lock (_gate)
        {
            var fg = _settings.AutoSwitch ? ForegroundProcess.CurrentName() : null;
            if (!string.Equals(fg, _lastForeground, StringComparison.OrdinalIgnoreCase))
            {
                _lastForeground = fg;
                _manual = null;               // a different program in front: the rules decide again
            }

            next = ResolveProfile();
            if (next.Id == ActiveProfile.Id)
                return;
            ActiveProfile = next;
            _engine.Profile = next;
        }

        var nameForToast = next.Name;
        Dispatcher.UIThread.Post(() => ProfileChanged?.Invoke(nameForToast));
    }

    private void StepProfile(int direction)
    {
        string name;
        lock (_gate)
        {
            var list = _settings.Profiles;
            if (list.Count < 2)
                return;
            var i = list.FindIndex(p => p.Id == ActiveProfile.Id);
            var next = list[((i < 0 ? 0 : i) + direction + list.Count) % list.Count];
            _manual = next;
            ActiveProfile = next;
            name = next.Name;
            // Process() is still running inside the engine; the profile swap takes effect on the next reading.
            _pendingProfile = next;
        }

        Dispatcher.UIThread.Post(() => ProfileChanged?.Invoke(name));
    }

    private ControllerRemapProfile? _pendingProfile;

    // ── light bar ────────────────────────────────────────────────────────────

    private void Lightbar()
    {
        if (!_active)
            return;

        if (_pendingProfile is { } pending)
        {
            lock (_gate)
            {
                _engine.Profile = pending;
                _pendingProfile = null;
            }
        }

        var lb = ActiveProfile.Lightbar;
        switch (lb.Mode)
        {
            case LightbarMode.Static:
                if (Avalonia.Media.Color.TryParse(lb.Color, out var c))
                    _gamepad.SetLightbarColor(c.R, c.G, c.B);
                break;
            case LightbarMode.Off:
                _gamepad.SetLightbarColor(0, 0, 0);
                break;
            case LightbarMode.Rainbow:
            {
                _hue = (_hue + 6) % 360;
                var (r, g, b) = Hsv(_hue);
                _gamepad.SetLightbarColor(r, g, b);
                break;
            }
            case LightbarMode.Battery:
            {
                var pct = _gamepad.GetConnectedControllers().FirstOrDefault()?.BatteryPercent ?? 100;
                var t = Math.Clamp(pct / 100.0, 0, 1);
                _gamepad.SetLightbarColor((byte)(255 * (1 - t)), (byte)(255 * t), 0);
                break;
            }
        }
    }

    private static (byte R, byte G, byte B) Hsv(double h)
    {
        var x = 1 - Math.Abs(((h / 60) % 2) - 1);
        var (r, g, b) = (int)(h / 60) switch { 0 => (1.0, x, 0.0), 1 => (x, 1.0, 0.0), 2 => (0.0, 1.0, x), 3 => (0.0, x, 1.0), 4 => (x, 0.0, 1.0), _ => (1.0, 0.0, x) };
        return ((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
    }

    public void Dispose() => Stop();
}

/// <summary>
/// Name of the program whose window is in front. Windows: GetForegroundWindow. Linux (X11): xdotool. macOS: System Events.
/// Where the system cannot tell (Wayland, no permission) it returns null and the mapper falls back to "which listed program is running".
/// </summary>
internal static class ForegroundProcess
{
    private static string? _cached;
    private static DateTime _cachedAt = DateTime.MinValue;

    public static string? CurrentName()
    {
        if ((DateTime.UtcNow - _cachedAt).TotalMilliseconds < 700)
            return _cached;
        _cached = Query();
        _cachedAt = DateTime.UtcNow;
        return _cached;
    }

    /// <summary>Title of the window in front (Windows, Linux X11 with xdotool); null when unknown.</summary>
    public static string? CurrentTitle()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero)
                    return null;
                var sb = new System.Text.StringBuilder(256);
                return GetWindowText(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : null;
            }

            if (OperatingSystem.IsLinux())
                return Run("xdotool", "getactivewindow", "getwindowname");
        }
        catch { }
        return null;
    }

    private static string? Query()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero)
                    return null;
                GetWindowThreadProcessId(hwnd, out var pid);
                using var p = Process.GetProcessById((int)pid);
                return p.ProcessName;
            }

            if (OperatingSystem.IsMacOS())
                return Run("osascript", "-e", "tell application \"System Events\" to get name of first application process whose frontmost is true");

            if (OperatingSystem.IsLinux() && Run("xdotool", "getactivewindow", "getwindowpid") is { Length: > 0 } pidText && int.TryParse(pidText, out var lpid))
            {
                var comm = File.ReadAllText($"/proc/{lpid}/comm").Trim();
                return comm;
            }
        }
        catch { }
        return null;
    }

    private static string? Run(string file, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return null;
            if (!p.WaitForExit(800)) { try { p.Kill(); } catch { } return null; }
            var text = p.StandardOutput.ReadToEnd().Trim();
            return text.Length == 0 ? null : text;
        }
        catch { return null; }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int count);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
}
