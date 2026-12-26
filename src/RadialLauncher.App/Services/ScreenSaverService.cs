using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using RadialLauncher.Core.Models;
using RadialLauncher.App.Views;

namespace RadialLauncher.App.Services;

/// <summary>Starts the screen saver once the PC has been idle (mouse, keyboard and controller) for the configured time.</summary>
public sealed class ScreenSaverService : IDisposable
{
    private readonly Func<AppSettings> _settings;
    private readonly Func<IEnumerable<string>> _pictureFolders;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private ScreenSaverWindow? _window;
    private DateTime _lastPad = DateTime.UtcNow;
    private DateTime _lastApp = DateTime.UtcNow;
    private volatile bool _probing;
    private DateTime _endedAt = DateTime.MinValue;

    public ScreenSaverService(Func<AppSettings> settings, Func<IEnumerable<string>> pictureFolders)
    {
        _settings = settings;
        _pictureFolders = pictureFolders;
        _timer.Tick += (_, _) => Check();
    }

    public bool IsShowing => _window is { IsVisible: true };

    public void Start() => _timer.Start();

    /// <summary>Call for every controller button / stick movement (the OS only knows about mouse and keyboard).</summary>
    public void NotifyControllerActivity() => _lastPad = DateTime.UtcNow;

    /// <summary>Call when the launcher itself is used (menu opened, Settings used).</summary>
    public void NotifyAppActivity() => _lastApp = DateTime.UtcNow;

    public void Preview() => Show(force: true);

    public void Stop() => _window?.End();

    private void Check()
    {
        var s = _settings().ScreenSaver;
        if (!s.Enabled || IsShowing || _probing)
            return;
        if ((DateTime.UtcNow - _endedAt).TotalSeconds < 5)
            return;
        var internalIdle = Math.Min((DateTime.UtcNow - _lastPad).TotalSeconds, (DateTime.UtcNow - _lastApp).TotalSeconds);
        var need = s.IdleMinutes * 60.0;
        if (internalIdle < need)
            return;
        _probing = true;
        Task.Run(() =>
        {
            var os = ReadOsIdleSeconds();
            Dispatcher.UIThread.Post(() =>
            {
                _probing = false;
                if (IsIdleEnough(os, internalIdle, s.IdleMinutes))
                    Show(force: false);
            });
        });
    }

    /// <summary>Idle long enough: the OS idle time (null = unknown, so only the controller / launcher idle time counts) and our own idle time must both pass.</summary>
    public static bool IsIdleEnough(double? osIdleSeconds, double internalIdleSeconds, int minutes)
    {
        var need = minutes * 60.0;
        return internalIdleSeconds >= need && (osIdleSeconds is null || osIdleSeconds.Value >= need);
    }

    private void Show(bool force)
    {
        if (IsShowing)
            return;
        var app = _settings();
        if (!force && app.ScreenSaver.NotWhileGameRunning && GameRunning(app))
            return;
        _window = ScreenSaverWindow.Start(app, _pictureFolders());
        _window.Closed += (_, _) =>
        {
            _window = null;
            _endedAt = DateTime.UtcNow;
            _lastPad = DateTime.UtcNow;
            _lastApp = DateTime.UtcNow;
        };
    }

    private static bool GameRunning(AppSettings app)
    {
        try
        {
            var names = (app.GameSafeExecutables ?? new()).Select(n => Path.GetFileNameWithoutExtension(n)).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            if (names.Count == 0)
                return false;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (names.Any(n => string.Equals(n, p.ProcessName, StringComparison.OrdinalIgnoreCase)))
                        return true;
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }
        return false;
    }

    // ── OS idle time ──
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo { public uint Size; public uint Time; }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    public static double? ReadOsIdleSeconds()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var info = new LastInputInfo { Size = (uint)Marshal.SizeOf<LastInputInfo>() };
                return GetLastInputInfo(ref info) ? ((uint)Environment.TickCount - info.Time) / 1000.0 : null;
            }

            if (OperatingSystem.IsMacOS())
                return ParseMacIdle(Run("ioreg", "-c IOHIDSystem"));

            // Linux: X11 (xprintidle, ms) or GNOME (Mutter idle monitor)
            if (double.TryParse(Run("xprintidle", string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var ms))
                return ms / 1000.0;
            var g = Run("gdbus", "call --session --dest org.gnome.Mutter.IdleMonitor --object-path /org/gnome/Mutter/IdleMonitor/Core --method org.gnome.Mutter.IdleMonitor.GetIdletime");
            var digits = new string(g.Where(char.IsDigit).ToArray());
            if (digits.Length > 0 && double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var gms))
                return gms / 1000.0;
        }
        catch { }
        return null;
    }

    /// <summary>"HIDIdleTime" = 123456789 (nanoseconds) → seconds.</summary>
    public static double? ParseMacIdle(string ioreg)
    {
        var i = ioreg.IndexOf("HIDIdleTime", StringComparison.Ordinal);
        if (i < 0)
            return null;
        var eq = ioreg.IndexOf('=', i);
        if (eq < 0)
            return null;
        var digits = new string(ioreg.Skip(eq + 1).SkipWhile(c => !char.IsDigit(c)).TakeWhile(char.IsDigit).ToArray());
        return double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out var ns) ? ns / 1e9 : null;
    }

    private static string Run(string file, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true });
            if (p is null)
                return string.Empty;
            var o = p.StandardOutput.ReadToEnd();
            p.WaitForExit(2000);
            return o;
        }
        catch { return string.Empty; }
    }

    public void Dispose() { _timer.Stop(); _window?.End(); }
}

/// <summary>Lets Settings reach the running service (for the Preview button).</summary>
public static class ScreenSaverHost
{
    public static ScreenSaverService? Current { get; set; }
}
