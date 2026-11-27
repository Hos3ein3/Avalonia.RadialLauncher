using System.Runtime.InteropServices;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class PlatformService : IPlatformService
{
    private const string AppFolderName = "RadialLauncher";

    public bool IsWindows => OperatingSystem.IsWindows();
    public bool IsLinux => OperatingSystem.IsLinux();
    public bool IsMacOS => OperatingSystem.IsMacOS();
    public bool IsRunningInFlatpak =>
        IsLinux && (File.Exists("/.flatpak-info") || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("FLATPAK_ID")));

    public string GetAppDataDirectory()
    {
        if (IsWindows)
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, AppFolderName);
        }

        if (IsMacOS)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "Application Support", AppFolderName);
        }

        var xdgConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (!string.IsNullOrWhiteSpace(xdgConfig))
            return Path.Combine(xdgConfig, AppFolderName);

        var linuxHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(linuxHome, ".config", AppFolderName);
    }

    public string GetConfigFilePath() => Path.Combine(GetAppDataDirectory(), "menu.json");

    public string GetLogsDirectory() => Path.Combine(GetAppDataDirectory(), "logs");

    public string GetRuntimeDirectory()
    {
        if (IsLinux)
        {
            var xdgRuntime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            if (!string.IsNullOrWhiteSpace(xdgRuntime))
                return Path.Combine(xdgRuntime, AppFolderName);

            return Path.Combine(Path.GetTempPath(), $"{AppFolderName}-{Environment.UserName}");
        }

        return Path.Combine(Path.GetTempPath(), AppFolderName);
    }

    public (int X, int Y)? TryGetCursorPosition()
    {
        if (IsLinux)
        {
            // Wayland compositors do not reliably support global cursor/window positioning.
            return null;
        }

        try
        {
            if (IsWindows && GetCursorPos(out var pt))
            {
                return (pt.X, pt.Y);
            }

            if (IsMacOS)
            {
                var ev = CGEventCreate(IntPtr.Zero);
                if (ev != IntPtr.Zero)
                {
                    try
                    {
                        var loc = CGEventGetLocation(ev);
                        return ((int)Math.Round(loc.X), (int)Math.Round(loc.Y));
                    }
                    finally
                    {
                        CFRelease(ev);
                    }
                }
            }
        }
        catch
        {
            // Fall back to screen centering if native cursor query fails.
        }

        return null;
    }

    public bool TrySnapCursorTo(int x, int y)
    {
        if (IsLinux)
            return false;

        try
        {
            if (IsWindows)
                return SetCursorPos(x, y);

            if (IsMacOS)
            {
                CGWarpMouseCursorPosition(new CGPoint { X = x, Y = y });
                return true;
            }
        }
        catch
        {
            // Ignore cursor warp failures.
        }

        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinPoint
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out WinPoint lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [StructLayout(LayoutKind.Sequential)]
    private struct CGPoint
    {
        public double X;
        public double Y;
    }

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern IntPtr CGEventCreate(IntPtr source);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern CGPoint CGEventGetLocation(IntPtr @event);

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern int CGWarpMouseCursorPosition(CGPoint newCursorPosition);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(IntPtr cf);
}
