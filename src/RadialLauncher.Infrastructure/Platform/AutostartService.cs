using System.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

/// <summary>
/// "Start with system": Windows = HKCU\...\Run registry value, macOS = LaunchAgent plist,
/// Linux = XDG autostart .desktop file. The entry starts the app resident (tray / menu bar) without opening a menu.
/// </summary>
public sealed class AutostartService : IAutostartService
{
    private const string WindowsRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string WindowsValueName = "RadialLauncher";

    private readonly IPlatformService _platform;
    private readonly ILogger<AutostartService> _logger;

    public AutostartService(IPlatformService platform, ILogger<AutostartService> logger)
    {
        _platform = platform;
        _logger = logger;
    }

    /// <summary>File used on macOS/Linux (and the legacy .cmd on Windows, which is cleaned up).</summary>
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

    public bool IsEnabled()
    {
        if (_platform.IsWindows && OperatingSystem.IsWindows())
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(WindowsRunKey);
                if (key?.GetValue(WindowsValueName) is string)
                    return true;
            }
            catch
            {
                // fall through to legacy file check
            }
        }

        return File.Exists(GetAutostartEntryPath());
    }

    public Task SetEnabledAsync(bool enabled, string executablePath, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (_platform.IsWindows && OperatingSystem.IsWindows())
            {
                SetWindowsEnabled(enabled, executablePath);
                return;
            }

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

            File.WriteAllText(path, BuildAutostartContent(ResolveLaunchCommand(executablePath)));
            _logger.LogInformation("Created autostart entry at {Path}.", path);
        }, cancellationToken);
    }

    private void SetWindowsEnabled(bool enabled, string executablePath)
    {
        // A .cmd in the Startup folder flashes a console window; the Run key does not. Remove the legacy file either way.
        var legacy = GetAutostartEntryPath();
        if (File.Exists(legacy))
            File.Delete(legacy);

        using var key = Registry.CurrentUser.CreateSubKey(WindowsRunKey, writable: true);
        if (key is null)
            throw new InvalidOperationException("Could not open the Windows Run registry key.");

        if (!enabled)
        {
            key.DeleteValue(WindowsValueName, throwOnMissingValue: false);
            _logger.LogInformation("Removed Windows autostart registry value.");
            return;
        }

        var command = string.Join(" ", ResolveLaunchCommand(executablePath).Select(a => $"\"{a}\""));
        key.SetValue(WindowsValueName, command, RegistryValueKind.String);
        _logger.LogInformation("Created Windows autostart registry value: {Command}", command);
    }

    /// <summary>
    /// When started through the dotnet host (e.g. "dotnet run"), the process path is "dotnet" and the app dll must be
    /// passed as an argument; otherwise the autostart entry would just start an empty dotnet host.
    /// </summary>
    private static IReadOnlyList<string> ResolveLaunchCommand(string executablePath)
    {
        var fileName = Path.GetFileNameWithoutExtension(executablePath);
        if (string.Equals(fileName, "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var entry = System.Reflection.Assembly.GetEntryAssembly()?.Location;
            if (!string.IsNullOrWhiteSpace(entry) && File.Exists(entry))
                return [executablePath, entry];
        }

        return [executablePath];
    }

    private string BuildAutostartContent(IReadOnlyList<string> command)
    {
        if (_platform.IsMacOS)
        {
            var args = string.Join(Environment.NewLine, command.Select(a => $"        <string>{SecurityElement.Escape(a)}</string>"));
            return $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
                <plist version="1.0">
                <dict>
                    <key>Label</key>
                    <string>com.radiallauncher.app</string>
                    <key>ProgramArguments</key>
                    <array>
                {args}
                    </array>
                    <key>RunAtLoad</key>
                    <true/>
                    <key>LimitLoadToSessionType</key>
                    <string>Aqua</string>
                </dict>
                </plist>
                """;
        }

        // XDG Exec: quote each argument, escaping the characters the spec treats specially.
        static string Quote(string a) => "\"" + a.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("`", "\\`").Replace("$", "\\$") + "\"";
        var exec = string.Join(" ", command.Select(Quote));
        return $"""
            [Desktop Entry]
            Type=Application
            Name=RadialLauncher
            Comment=Background radial application launcher
            Exec={exec}
            Terminal=false
            X-GNOME-Autostart-enabled=true

            """;
    }
}
