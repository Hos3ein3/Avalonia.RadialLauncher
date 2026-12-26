using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Launching;

public sealed class CommandAvailabilityChecker : ICommandAvailabilityChecker
{
    private readonly IPlatformService _platform;

    public CommandAvailabilityChecker(IPlatformService platform)
    {
        _platform = platform;
    }

    public bool IsAppAvailable(Core.Models.AppItemDetails? app)
    {
        if (app is null || string.IsNullOrWhiteSpace(app.Command))
            return false;

        return app.LaunchType switch
        {
            Core.Models.LaunchType.Flatpak => _platform.IsLinux ? IsCommandAvailable("flatpak") : true,
            Core.Models.LaunchType.DesktopOrUrl => true,
            Core.Models.LaunchType.ShellCommand => true,
            Core.Models.LaunchType.OpenUrl or Core.Models.LaunchType.OpenBrowser => true,
            Core.Models.LaunchType.OpenResourceMonitor => true,
            Core.Models.LaunchType.EndTask => true,
            Core.Models.LaunchType.OpenGallery => true,
            Core.Models.LaunchType.SwitchUser or Core.Models.LaunchType.SwitchContextProfile or Core.Models.LaunchType.OpenProfilePicker => true,
            Core.Models.LaunchType.MediaAction => true,
            Core.Models.LaunchType.RunningApp => true,
            Core.Models.LaunchType.KeyboardShortcut => true,
            Core.Models.LaunchType.TimerAction => true,
            Core.Models.LaunchType.FocusAction => true,
            Core.Models.LaunchType.AudioDeviceAction => true,
            Core.Models.LaunchType.DisplayAction => true,
            _ => IsCommandAvailable(app.Command, app.WorkingDirectory)
        };
    }

    public bool IsCommandAvailable(string command, string? workingDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(command))
            return false;

        var trimmed = command.Trim();

        // Direct path or relative path with directory separator
        if (Path.IsPathRooted(trimmed) ||
            trimmed.Contains(Path.DirectorySeparatorChar) ||
            trimmed.Contains(Path.AltDirectorySeparatorChar))
        {
            var candidate = trimmed;
            if (!Path.IsPathRooted(candidate) && !string.IsNullOrWhiteSpace(workingDirectory))
            {
                candidate = Path.Combine(workingDirectory, candidate);
            }

            if (File.Exists(candidate))
                return true;

            if (_platform.IsMacOS && candidate.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(candidate))
                return true;

            return false;
        }

        // Check working directory first if provided
        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            var inWorkDir = Path.Combine(workingDirectory, trimmed);
            if (File.Exists(inWorkDir))
                return true;
        }

        // Search PATH
        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
            return false;

        var pathDirs = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var extensions = GetCandidateExtensions(trimmed);

        foreach (var dir in pathDirs)
        {
            foreach (var ext in extensions)
            {
                var fullPath = Path.Combine(dir, trimmed + ext);
                if (File.Exists(fullPath))
                    return true;
            }
        }

        return false;
    }

    private string[] GetCandidateExtensions(string command)
    {
        if (!_platform.IsWindows || Path.HasExtension(command))
            return new[] { string.Empty };

        var pathExt = Environment.GetEnvironmentVariable("PATHEXT");
        if (string.IsNullOrWhiteSpace(pathExt))
            return new[] { string.Empty, ".exe", ".cmd", ".bat", ".com" };

        var exts = pathExt.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new[] { string.Empty }.Concat(exts).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
