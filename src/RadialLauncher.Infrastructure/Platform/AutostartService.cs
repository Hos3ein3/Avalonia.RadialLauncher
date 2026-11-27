using System.Security;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class AutostartService : IAutostartService
{
    private readonly IPlatformService _platform;
    private readonly ILogger<AutostartService> _logger;

    public AutostartService(IPlatformService platform, ILogger<AutostartService> logger)
    {
        _platform = platform;
        _logger = logger;
    }

    public string GetAutostartEntryPath()
    {
        if (_platform.IsWindows)
        {
            var startup = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            return Path.Combine(startup, "RadialLauncher.cmd");
        }

        if (_platform.IsMacOS)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "LaunchAgents", "com.radiallauncher.app.plist");
        }

        var xdgConfig = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        var baseDir = !string.IsNullOrWhiteSpace(xdgConfig)
            ? xdgConfig
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return Path.Combine(baseDir, "autostart", "radiallauncher.desktop");
    }

    public bool IsEnabled() => File.Exists(GetAutostartEntryPath());

    public Task SetEnabledAsync(bool enabled, string executablePath, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var path = GetAutostartEntryPath();
            if (!enabled)
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                    _logger.LogInformation("Removed autostart entry at {Path}.", path);
                }
                return;
            }

            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            var content = BuildAutostartContent(executablePath);
            File.WriteAllText(path, content);
            _logger.LogInformation("Created autostart entry at {Path}.", path);
        }, cancellationToken);
    }

    private string BuildAutostartContent(string executablePath)
    {
        if (_platform.IsWindows)
        {
            return $"@echo off\r\nstart \"\" \"{executablePath}\"\r\n";
        }

        if (_platform.IsMacOS)
        {
            var escaped = SecurityElement.Escape(executablePath);
            return $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0">
                <dict>
                    <key>Label</key>
                    <string>com.radiallauncher.app</string>
                    <key>ProgramArguments</key>
                    <array>
                        <string>{escaped}</string>
                    </array>
                    <key>RunAtLoad</key>
                    <true/>
                </dict>
                </plist>
                """;
        }

        return $"""
            [Desktop Entry]
            Type=Application
            Name=RadialLauncher
            Comment=Background radial application launcher
            Exec="{executablePath}"
            Terminal=false
            X-GNOME-Autostart-enabled=true
            """;
    }
}
