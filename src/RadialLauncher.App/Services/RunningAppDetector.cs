using System.Diagnostics;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// Which of the menu's apps are running right now. An item that starts a program (its command is a file) is running when a process with
/// that program's name exists. The list of processes is read in the background every few seconds by whoever shows the menu
/// (<see cref="RefreshAsync"/>); asking <see cref="IsRunning"/> is then instant. Items that only open an address, a Steam game or another
/// launcher cannot be told apart, and are never reported as running.
/// </summary>
public static class RunningAppDetector
{
    private static readonly object Gate = new();
    private static Dictionary<string, List<int>> _processes = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "finder", "dock", "systemd", "init", "launchd", "winlogon", "csrss", "services", "svchost", "dwm", "kernel_task", "windowserver", "gnome-shell", "plasmashell"
    };

    /// <summary>Raised (on the thread that refreshed) when the set of running program names changed.</summary>
    public static event Action? Changed;

    /// <summary>The program name to look for: the file name of the command without its extension (Foo.exe, Foo.app, /usr/bin/foo → Foo, Foo, foo).</summary>
    public static string? ProcessNameOf(MenuNode node)
    {
        if (node.Type != MenuNodeType.App || node.AppDetails is not { LaunchType: LaunchType.Executable } details || string.IsNullOrWhiteSpace(details.Command))
            return null;
        var command = details.Command.Trim().Trim('"');
        if (command.StartsWith("steam://", StringComparison.OrdinalIgnoreCase) || command.Contains("://"))
            return null;
        var name = Path.GetFileNameWithoutExtension(command.Replace('\\', '/').TrimEnd('/'));
        return string.IsNullOrWhiteSpace(name) ? null : name;
    }

    private static bool Matches(string process, string wanted) =>
        process.Equals(wanted, StringComparison.OrdinalIgnoreCase)
        || (process.Length >= 15 && wanted.StartsWith(process, StringComparison.OrdinalIgnoreCase));        // Linux cuts a process name at 15 characters

    private static List<int> PidsOf(string wanted)
    {
        lock (Gate)
            return _processes.Where(kv => Matches(kv.Key, wanted)).SelectMany(kv => kv.Value).Distinct().ToList();
    }

    public static bool IsRunning(MenuNode node) => ProcessNameOf(node) is { } name && PidsOf(name).Count > 0;

    /// <summary>Replaces what is known (used by <see cref="RefreshAsync"/> and by tests).</summary>
    public static void SetProcesses(IEnumerable<(string Name, int Pid)> processes)
    {
        var next = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, pid) in processes)
        {
            if (!next.TryGetValue(name, out var list))
                next[name] = list = new List<int>();
            list.Add(pid);
        }

        bool changed;
        lock (Gate)
        {
            changed = !next.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).SequenceEqual(_processes.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            _processes = next;
        }

        if (changed)
            Changed?.Invoke();
    }

    /// <summary>Reads the running processes (off the UI thread).</summary>
    public static Task RefreshAsync() => Task.Run(() =>
    {
        var list = new List<(string, int)>();
        foreach (var p in Process.GetProcesses())
        {
            try { list.Add((p.ProcessName, p.Id)); }
            catch { /* a process that ended meanwhile */ }
            finally { p.Dispose(); }
        }

        SetProcesses(list);
    });

    /// <summary>
    /// Closes the program politely (its main window is asked to close), waits a few seconds, then ends what is left.
    /// Returns how many processes were closed; 0 when it was not running or is a system program.
    /// </summary>
    public static async Task<int> CloseAsync(MenuNode node, int graceMs = 3000)
    {
        if (ProcessNameOf(node) is not { } name || Protected.Contains(name))
            return 0;
        var closed = 0;
        var self = Environment.ProcessId;
        var procs = new List<Process>();
        foreach (var pid in PidsOf(name).Where(p => p != self))
            try { procs.Add(Process.GetProcessById(pid)); } catch { /* already gone */ }

        foreach (var p in procs)
            try { p.CloseMainWindow(); } catch { }

        var until = DateTime.UtcNow.AddMilliseconds(graceMs);
        while (DateTime.UtcNow < until && procs.Any(p => !Exited(p)))
            await Task.Delay(150);

        foreach (var p in procs)
        {
            try
            {
                if (!Exited(p))
                    p.Kill(entireProcessTree: true);
                closed++;
            }
            catch { /* could not end it (no rights) */ }
            finally { p.Dispose(); }
        }

        await RefreshAsync();
        return closed;
    }

    private static bool Exited(Process p)
    {
        try { return p.HasExited; } catch { return true; }
    }
}
