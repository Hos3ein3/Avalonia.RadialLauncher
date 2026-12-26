using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Infrastructure.Logging;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class CrashLogService : ICrashLogService
{
    private const int MaxLogFiles = 5;
    private const long MaxFileSizeBytes = 1024 * 1024; // 1 MB
    private readonly object _sync = new();
    private readonly Queue<string> _recentLines = new();
    private readonly string _markerFile;

    public string LogDirectory { get; }
    public bool HasPendingCrashReport => File.Exists(_markerFile);
    public DiagnosticLogLevel MinimumLevel { get; set; } = DiagnosticLogLevel.Info;

    public CrashLogService()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (OperatingSystem.IsWindows())
            appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        else if (OperatingSystem.IsMacOS())
            appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support");
        else if (OperatingSystem.IsLinux())
        {
            var xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            appData = !string.IsNullOrWhiteSpace(xdg)
                ? xdg
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        }

        LogDirectory = Path.Combine(appData, "RadialLauncher", "logs");
        _markerFile = Path.Combine(LogDirectory, ".last_crash");
        try { Directory.CreateDirectory(LogDirectory); } catch { }
        PruneOldLogs();
    }

    private DateOnly _lastPrune = DateOnly.FromDateTime(DateTime.Now);

    public int PruneOldLogs() => LogRetention.Prune(LogDirectory);

    public string? ReadLatestCrashReport()
    {
        try
        {
            var f = Directory.EnumerateFiles(LogDirectory, "crash-*.log").OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
            return f is null ? null : File.ReadAllText(f);
        }
        catch { return null; }
    }

    public void ClearPendingCrashFlag()
    {
        try
        {
            if (File.Exists(_markerFile))
                File.Delete(_markerFile);
        }
        catch { }
    }

    public void Log(DiagnosticLogLevel level, string message, Exception? exception = null)
    {
        if (level > MinimumLevel && level != DiagnosticLogLevel.Error)
            return;

        var line = $"[{DateTimeOffset.UtcNow:O}] [{level}] {RedactUserPaths(message)}";
        if (exception is not null)
            line += $"{Environment.NewLine}{RedactUserPaths(exception.ToString())}";

        lock (_sync)
        {
            _recentLines.Enqueue(line);
            while (_recentLines.Count > 120)
                _recentLines.Dequeue();

            WriteToRollingLog(line);
        }
    }

    public void WriteCrashReport(string source, Exception exception, string inputBackend, IReadOnlyList<PermissionItem> permissions)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== RADIALLAUNCHER CRASH REPORT ===");
        sb.AppendLine($"Time (UTC)   : {DateTimeOffset.UtcNow:O}");
        sb.AppendLine($"Source       : {source}");
        sb.AppendLine($"App Version  : {Assembly.GetEntryAssembly()?.GetName().Version}");
        sb.AppendLine($"OS           : {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($"Framework    : {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine($"InputBackend : {inputBackend}");
        sb.AppendLine("Permissions  :");
        foreach (var p in permissions)
            sb.AppendLine($"  - {p.Id}: {p.Status} ({RedactUserPaths(p.Reason)})");
        sb.AppendLine("Exception    :");
        sb.AppendLine(RedactUserPaths(exception.ToString()));
        sb.AppendLine("Recent Logs  :");
        lock (_sync)
        {
            foreach (var l in _recentLines)
                sb.AppendLine(l);

            var report = sb.ToString();
            WriteToRollingLog(report);
            try
            {
                Directory.CreateDirectory(LogDirectory);
                File.WriteAllText(Path.Combine(LogDirectory, $"crash-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.log"), report);
                File.WriteAllText(_markerFile, DateTimeOffset.UtcNow.ToString("O"));
            }
            catch { }
        }
    }

    public string ExportDiagnosticsZip(string outputZipPath)
    {
        lock (_sync)
        {
            Directory.CreateDirectory(LogDirectory);
            if (File.Exists(outputZipPath))
                File.Delete(outputZipPath);
            ZipFile.CreateFromDirectory(LogDirectory, outputZipPath, CompressionLevel.Optimal, includeBaseDirectory: false);
            return outputZipPath;
        }
    }

    public string ReadLogTail(int maxLines = 250)
    {
        lock (_sync)
        {
            try
            {
                var currentPath = Path.Combine(LogDirectory, "app.log");
                if (!File.Exists(currentPath))
                    return "No log entries recorded yet.";
                var lines = File.ReadAllLines(currentPath);
                return string.Join(Environment.NewLine, lines.TakeLast(Math.Max(1, maxLines)));
            }
            catch (Exception ex)
            {
                return $"Could not read log file: {ex.Message}";
            }
        }
    }

    public void ClearLogs()
    {
        lock (_sync)
        {
            _recentLines.Clear();
            try
            {
                if (!Directory.Exists(LogDirectory))
                    return;
                foreach (var f in Directory.EnumerateFiles(LogDirectory))
                    File.Delete(f);
            }
            catch { }
        }
    }

    private void WriteToRollingLog(string text)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            if (_lastPrune != DateOnly.FromDateTime(DateTime.Now))
            {
                _lastPrune = DateOnly.FromDateTime(DateTime.Now);
                PruneOldLogs();
            }
            var currentPath = Path.Combine(LogDirectory, "app.log");
            if (File.Exists(currentPath) && new FileInfo(currentPath).Length > MaxFileSizeBytes)
            {
                for (int i = MaxLogFiles - 1; i >= 1; i--)
                {
                    var src = Path.Combine(LogDirectory, $"app.{i}.log");
                    var dst = Path.Combine(LogDirectory, $"app.{i + 1}.log");
                    if (File.Exists(dst)) File.Delete(dst);
                    if (File.Exists(src)) File.Move(src, dst);
                }
                var firstBackup = Path.Combine(LogDirectory, "app.1.log");
                if (File.Exists(firstBackup)) File.Delete(firstBackup);
                File.Move(currentPath, firstBackup);
            }
            File.AppendAllText(currentPath, text + Environment.NewLine);
        }
        catch { }
    }

    public static string RedactUserPaths(string input)
    {
        if (string.IsNullOrEmpty(input))
            return input;

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(home))
            input = input.Replace(home, "~", StringComparison.OrdinalIgnoreCase);

        var userName = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(userName))
        {
            input = input.Replace($"\\Users\\{userName}", "\\Users\\<user>", StringComparison.OrdinalIgnoreCase)
                         .Replace($"/Users/{userName}", "/Users/<user>", StringComparison.OrdinalIgnoreCase)
                         .Replace($"/home/{userName}", "/home/<user>", StringComparison.OrdinalIgnoreCase);
        }
        return input;
    }
}
