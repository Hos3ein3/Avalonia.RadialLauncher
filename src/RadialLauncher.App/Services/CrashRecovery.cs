using System.Diagnostics;
using System.Text.Json;

namespace RadialLauncher.App.Services;

/// <summary>
/// Keeps the launcher alive after errors: fatal crashes relaunch the app (at most 3 times in 2 minutes, so a crash at startup
/// cannot loop), and a crash inside the web engine switches the built-in browser to an app window until the user changes it back.
/// </summary>
public static class CrashRecovery
{
    public const string RecoveredFlag = "--recovered";
    public const int MaxRestarts = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    /// <summary>True when the stack of the error points at the web engine / built-in browser.</summary>
    public static bool InvolvesBrowser(Exception? ex)
    {
        var text = ex?.ToString() ?? "";
        return text.Contains("WebView", StringComparison.OrdinalIgnoreCase)
               || text.Contains("RadialLauncher.App.Views.Browser", StringComparison.OrdinalIgnoreCase)
               || text.Contains("Services.Browser", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Pure rule: may the app relaunch now, given the times of the recent restarts?</summary>
    public static bool MayRestart(IReadOnlyList<DateTimeOffset> recent, DateTimeOffset now) =>
        recent.Count(t => now - t < Window) < MaxRestarts;

    public static bool MayRestart(string stateFile, DateTimeOffset now, bool record)
    {
        var times = new List<DateTimeOffset>();
        try
        {
            if (File.Exists(stateFile))
                times = JsonSerializer.Deserialize<List<DateTimeOffset>>(File.ReadAllText(stateFile)) ?? times;
        }
        catch { }
        times = times.Where(t => now - t < Window).ToList();
        var ok = MayRestart(times, now);
        if (ok && record)
        {
            times.Add(now);
            try { File.WriteAllText(stateFile, JsonSerializer.Serialize(times)); } catch { }
        }
        return ok;
    }

    public static string StateFile(string appDataDir) => Path.Combine(appDataDir, "restarts.json");
    public static string BrowserFlagFile(string appDataDir) => Path.Combine(appDataDir, "browser-crashed.flag");

    public static void MarkBrowserCrash(string appDataDir)
    {
        try { File.WriteAllText(BrowserFlagFile(appDataDir), DateTimeOffset.UtcNow.ToString("O")); } catch { }
    }

    /// <summary>True once (the flag is consumed): the last run died inside the web engine.</summary>
    public static bool ConsumeBrowserCrash(string appDataDir)
    {
        var f = BrowserFlagFile(appDataDir);
        try
        {
            if (!File.Exists(f)) return false;
            File.Delete(f);
            return true;
        }
        catch { return false; }
    }

    /// <summary>Starts a fresh copy of the app. Returns false when it could not (or the loop guard said no).</summary>
    public static bool TryRelaunch(string appDataDir)
    {
        try
        {
            if (!MayRestart(StateFile(appDataDir), DateTimeOffset.UtcNow, record: true))
                return false;
            var exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe))
                return false;
            Process.Start(new ProcessStartInfo(exe, RecoveredFlag) { UseShellExecute = false });
            return true;
        }
        catch { return false; }
    }
}
