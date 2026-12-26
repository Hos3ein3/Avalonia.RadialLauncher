using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace RadialLauncher.Infrastructure.Platform;

/// <summary>Builds the text a user can send to the developer. Paths are redacted; passwords are never in the logs.</summary>
public static class CrashReportBuilder
{
    public const string IssuesUrl = "https://github.com/Hos3ein3/Avalonia.RadialLauncher/issues/new";

    public static string Version()
    {
        var v = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown";
        var plus = v.IndexOf('+');
        return plus > 0 ? v[..plus] : v;
    }

    public static string Build(string source, Exception? exception, string logTail, string userNote)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"RadialLauncher {Version()}");
        sb.AppendLine($"OS: {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($"Framework: {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine($"Time (UTC): {DateTimeOffset.UtcNow:O}");
        sb.AppendLine($"Source: {source}");
        if (!string.IsNullOrWhiteSpace(userNote))
        {
            sb.AppendLine().AppendLine("What I was doing:").AppendLine(userNote.Trim());
        }
        if (exception is not null)
        {
            sb.AppendLine().AppendLine("Exception:").AppendLine(CrashLogService.RedactUserPaths(exception.ToString()));
        }
        if (!string.IsNullOrWhiteSpace(logTail))
        {
            sb.AppendLine().AppendLine("Recent log:").AppendLine(CrashLogService.RedactUserPaths(logTail));
        }
        return sb.ToString();
    }

    public static string Title(string source, Exception? exception)
    {
        var text = exception is null ? source : $"{exception.GetType().Name}: {exception.Message.Split('\n')[0]}";
        text = CrashLogService.RedactUserPaths(text);
        var tag = source.StartsWith("Developer test", StringComparison.Ordinal) ? "[test] " : "[crash] ";
        return tag + (text.Length > 90 ? text[..90] : text);
    }

    /// <summary>A pre-filled "new issue" page. The URL is kept short enough for GitHub; the full report is also copied to the clipboard.</summary>
    public static string IssueUrl(string title, string report, int maxBodyChars = 3500)
    {
        var body = report.Length > maxBodyChars ? report[..maxBodyChars] + "\n…(shortened; the full report is attached / in the clipboard)" : report;
        return $"{IssuesUrl}?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString("```\n" + body + "\n```")}";
    }
}
