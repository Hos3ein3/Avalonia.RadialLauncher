using System.Diagnostics;

namespace RadialLauncher.App.Services;

/// <summary>
/// After an app is launched, scans the process list (and each process' memory use) until the app shows up: a new process whose name
/// matches the launched file with real memory behind it or a window, or - when the name is unknown (launchers, URLs) - any new
/// program that opens a window or grows large. Returns false when the time runs out.
/// </summary>
public static class AppAppearanceWatcher
{
    public static HashSet<int> Baseline()
    {
        var set = new HashSet<int>();
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                set.Add(p.Id);
                p.Dispose();
            }
        }
        catch { }
        return set;
    }

    public static string? ExeNameFrom(string? command)
    {
        if (string.IsNullOrWhiteSpace(command) || command.Contains("://"))
            return null;
        var c = command.Trim();
        var first = c.StartsWith('"') ? c.Split('"', StringSplitOptions.RemoveEmptyEntries)[0] : c.Split(' ')[0];
        var file = first.Split('/', '\\').Last();
        var dot = file.LastIndexOf('.');
        if (dot > 0)
            file = file[..dot];
        return string.IsNullOrWhiteSpace(file) ? null : file;
    }

    public static Task<bool> WaitAsync(HashSet<int> baseline, string? exeName, TimeSpan timeout, CancellationToken ct) =>
        WaitForAppAsync(baseline, exeName, timeout, ct);

    public static async Task<bool> WaitForAppAsync(HashSet<int> baseline, string? exeName, TimeSpan timeout, CancellationToken ct)
    {
        var until = DateTime.UtcNow + timeout;
        var self = Environment.ProcessId;
        while (DateTime.UtcNow < until && !ct.IsCancellationRequested)
        {
            try { await Task.Delay(500, ct); } catch (OperationCanceledException) { return false; }
            if (Scan(baseline, exeName, self))
                return true;
        }

        return false;
    }

    private static bool Scan(HashSet<int> baseline, string? exeName, int self)
    {
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == self || baseline.Contains(p.Id))
                        continue;
                    var ram = p.WorkingSet64;
                    var hasWindow = OperatingSystem.IsWindows() && p.MainWindowHandle != IntPtr.Zero;
                    var nameMatch = exeName is not null && p.ProcessName.Contains(exeName, StringComparison.OrdinalIgnoreCase);
                    if (nameMatch && (hasWindow || ram > 60L * 1024 * 1024))
                        return true;
                    if (exeName is null && (hasWindow && ram > 40L * 1024 * 1024 || ram > 300L * 1024 * 1024))
                        return true;
                    if (exeName is not null && hasWindow && ram > 120L * 1024 * 1024)
                        return true;      // e.g. a launcher that starts the real game under another name
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }
        return false;
    }
}
