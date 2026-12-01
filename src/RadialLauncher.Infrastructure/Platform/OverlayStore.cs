using System.Reflection;
using System.Text;
using System.Text.Json;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

internal sealed class OverlayPersistedState
{
    public bool IsApplied { get; set; }
    public string? LastStrategy { get; set; }
    public string? LastRuleId { get; set; }
    public string? LastBackupPath { get; set; }
    public bool HadOriginalFile { get; set; }
    public string? OriginalRegistryValue { get; set; }
    public bool HadOriginalRegistryValue { get; set; }
    public string? LastTestedAppVersion { get; set; }
    public string? LastTestedOsVersion { get; set; }
    public bool? LastSelfTestPassed { get; set; }
    public DateTimeOffset? LastCheckedUtc { get; set; }
    public Dictionary<string, string?> GameCompatBackups { get; set; } = new();
}

internal sealed class OverlayStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly IFileSystem _fs;
    private readonly string _overlayDir;

    public OverlayStore(IFileSystem fs, string appDataDir)
    {
        _fs = fs;
        _overlayDir = Path.Combine(appDataDir, "overlay");
    }

    public string OverlayDir => _overlayDir;
    public string BackupsDir => Path.Combine(_overlayDir, "backups");
    public string LogPath => Path.Combine(_overlayDir, "overlay.log");
    public string StatePath => Path.Combine(_overlayDir, "overlay-state.json");
    public string ReportJsonPath => Path.Combine(_overlayDir, "selftest-report.json");
    public string ReportTextPath => Path.Combine(_overlayDir, "selftest-report.txt");

    public string GetScriptPath(string fileName) => Path.Combine(_overlayDir, fileName);

    public void EnsureDirs()
    {
        _fs.CreateDirectory(_overlayDir);
        _fs.CreateDirectory(BackupsDir);
    }

    public OverlayPersistedState LoadState()
    {
        try
        {
            if (_fs.FileExists(StatePath))
            {
                var json = _fs.ReadAllText(StatePath);
                return JsonSerializer.Deserialize<OverlayPersistedState>(json, JsonOptions) ?? new OverlayPersistedState();
            }
        }
        catch
        {
            // Ignore corrupt state file and return default.
        }
        return new OverlayPersistedState();
    }

    public void SaveState(OverlayPersistedState state)
    {
        EnsureDirs();
        _fs.WriteAllText(StatePath, JsonSerializer.Serialize(state, JsonOptions));
    }

    public void AppendLog(string message)
    {
        try
        {
            EnsureDirs();
            var line = $"[{DateTimeOffset.UtcNow:O}] {message}{Environment.NewLine}";
            var existing = _fs.FileExists(LogPath) ? _fs.ReadAllText(LogPath) : string.Empty;
            _fs.WriteAllText(LogPath, existing + line);
        }
        catch
        {
            // Logging should never throw.
        }
    }

    public string ReadLog()
    {
        return _fs.FileExists(LogPath) ? _fs.ReadAllText(LogPath) : "No overlay log entries yet.";
    }

    public string ReadScript(string fileName)
    {
        var path = GetScriptPath(fileName);
        return _fs.FileExists(path) ? _fs.ReadAllText(path) : "No script generated yet.";
    }

    public void WriteScript(string fileName, string content)
    {
        EnsureDirs();
        _fs.WriteAllText(GetScriptPath(fileName), content);
    }

    public void SaveReport(OverlaySelfTestReport report)
    {
        EnsureDirs();
        _fs.WriteAllText(ReportJsonPath, JsonSerializer.Serialize(report, JsonOptions));

        var sb = new StringBuilder();
        sb.AppendLine("RadialLauncher Overlay Self-Test Report");
        sb.AppendLine($"Timestamp (UTC): {report.TimestampUtc:O}");
        sb.AppendLine($"Platform: {report.Platform}");
        sb.AppendLine($"Session: {report.SessionInfo}");
        sb.AppendLine($"App Version: {report.AppVersion}");
        sb.AppendLine($"OS Version: {report.OsVersion}");
        sb.AppendLine($"Overall Passed: {report.OverallPassed}");
        sb.AppendLine($"Total Duration: {report.TotalDurationMs} ms");
        sb.AppendLine();
        sb.AppendLine("Checks:");
        foreach (var c in report.Checks)
        {
            var tag = c.NeedsVerification ? " [needs verification]" : string.Empty;
            sb.AppendLine($"  [{(c.Passed ? "PASS" : "FAIL")}] {c.Name} ({c.DurationMs} ms){tag}: {c.Detail}");
        }

        if (report.NeedsVerificationItems.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Needs Verification:");
            foreach (var item in report.NeedsVerificationItems)
                sb.AppendLine($"  - {item}");
        }

        if (!string.IsNullOrWhiteSpace(report.KnownLimitations))
        {
            sb.AppendLine();
            sb.AppendLine("Known Limitations:");
            sb.AppendLine($"  {report.KnownLimitations}");
        }

        _fs.WriteAllText(ReportTextPath, sb.ToString());
    }

    public static string GetAppVersion()
    {
        var asm = Assembly.GetEntryAssembly() ?? typeof(OverlayStore).Assembly;
        return asm.GetName().Version?.ToString() ?? "1.0.0";
    }
}
