using System.Diagnostics;

namespace RadialLauncher.App.Services;

/// <summary>Starts a new copy of the launcher a couple of seconds from now, so this copy can quit first (the new one would otherwise find it still running).</summary>
public static class AppRestart
{
    /// <summary>True when a new copy was scheduled; the caller then quits the app.</summary>
    public static bool RelaunchSoon()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
                return false;
            ProcessStartInfo info;
            if (OperatingSystem.IsWindows())
                info = new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 >nul & start \"\" \"{exe}\"") { CreateNoWindow = true, UseShellExecute = false };
            else
                info = new ProcessStartInfo("/bin/sh", $"-c \"sleep 2; '{exe}' >/dev/null 2>&1 &\"") { CreateNoWindow = true, UseShellExecute = false };
            Process.Start(info);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
