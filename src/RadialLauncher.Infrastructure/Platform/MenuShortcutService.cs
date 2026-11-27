using System.Diagnostics;
using System.Reflection;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class MenuShortcutService : IMenuShortcutService
{
    private readonly IPlatformService _platform;
    private readonly ILogger<MenuShortcutService> _logger;

    public MenuShortcutService(IPlatformService platform, ILogger<MenuShortcutService> logger)
    {
        _platform = platform;
        _logger = logger;
    }

    public async Task<string> CreateShowMenuShortcutAsync(
        string executablePath,
        string? hotkey,
        CancellationToken cancellationToken = default)
    {
        var (cmdExe, baseArgs) = ResolveLaunchTarget(executablePath);

        if (_platform.IsWindows)
            return await CreateWindowsShortcutAsync("Open RadialLauncher", cmdExe, $"{baseArgs}--show", hotkey, cancellationToken).ConfigureAwait(false);

        if (_platform.IsMacOS)
            return await CreateMacAppShortcutAsync("Open RadialLauncher", "com.radiallauncher.show", cmdExe, $"{baseArgs}--show", cancellationToken).ConfigureAwait(false);

        return await CreateLinuxDesktopShortcutAsync("radiallauncher-show", "Open RadialLauncher Menu", cmdExe, $"{baseArgs}--show", cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> CreateItemShortcutAsync(
        string executablePath,
        MenuNode node,
        string? hotkey,
        CancellationToken cancellationToken = default)
    {
        var (cmdExe, baseArgs) = ResolveLaunchTarget(executablePath);
        var safeName = SanitizeFileName(string.IsNullOrWhiteSpace(node.Name) ? "RadialItem" : node.Name);
        var args = $"{baseArgs}--launch {node.Id}";

        if (_platform.IsWindows)
            return await CreateWindowsShortcutAsync(safeName, cmdExe, args, hotkey, cancellationToken).ConfigureAwait(false);

        if (_platform.IsMacOS)
            return await CreateMacAppShortcutAsync(safeName, $"com.radiallauncher.item.{node.Id:N}", cmdExe, args, cancellationToken).ConfigureAwait(false);

        var slug = safeName.ToLowerInvariant().Replace(' ', '-');
        return await CreateLinuxDesktopShortcutAsync($"radiallauncher-{slug}", node.Name, cmdExe, args, cancellationToken).ConfigureAwait(false);
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Where(c => !invalid.Contains(c)).ToArray()).Trim();
    }

    private static (string Exe, string ArgsPrefix) ResolveLaunchTarget(string executablePath)
    {
        var fileName = Path.GetFileNameWithoutExtension(executablePath);
        if (string.Equals(fileName, "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            var entryDll = Assembly.GetEntryAssembly()?.Location;
            if (!string.IsNullOrWhiteSpace(entryDll) && File.Exists(entryDll))
                return (executablePath, $"\"{entryDll}\" ");
        }

        return (executablePath, string.Empty);
    }

    private async Task<string> CreateWindowsShortcutAsync(string shortcutTitle, string exe, string args, string? hotkey, CancellationToken ct)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var lnkPath = Path.Combine(desktop, $"{shortcutTitle}.lnk");
        var escapedLnk = lnkPath.Replace("'", "''");
        var escapedExe = exe.Replace("'", "''");
        var escapedArgs = args.Replace("'", "''");
        var cleanHotkey = string.IsNullOrWhiteSpace(hotkey) ? string.Empty : hotkey.Trim().Replace("'", "''");

        var psScript = $"$s=(New-Object -COM WScript.Shell).CreateShortcut('{escapedLnk}');" +
                       $"$s.TargetPath='{escapedExe}';" +
                       $"$s.Arguments='{escapedArgs}';" +
                       (string.IsNullOrEmpty(cleanHotkey) ? string.Empty : $"$s.Hotkey='{cleanHotkey}';") +
                       "$s.Save()";

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-Command");
        psi.ArgumentList.Add(psScript);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start powershell.exe.");
        var stderr = await proc.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        if (proc.ExitCode != 0)
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr) ? "PowerShell shortcut creation failed." : stderr.Trim());

        _logger.LogInformation("Created Windows shortcut at {Path}.", lnkPath);
        return lnkPath;
    }

    private async Task<string> CreateLinuxDesktopShortcutAsync(string desktopBaseName, string displayName, string exe, string args, CancellationToken ct)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appsDir = Path.Combine(home, ".local", "share", "applications");
        Directory.CreateDirectory(appsDir);

        var desktopPath = Path.Combine(appsDir, $"{desktopBaseName}.desktop");
        var content = $"""
            [Desktop Entry]
            Type=Application
            Name={displayName}
            Comment=RadialLauncher shortcut
            Exec="{exe}" {args}
            Terminal=false
            Categories=Utility;
            """;

        await File.WriteAllTextAsync(desktopPath, content, ct).ConfigureAwait(false);
        _logger.LogInformation("Created Linux desktop shortcut at {Path}.", desktopPath);
        return desktopPath;
    }

    private async Task<string> CreateMacAppShortcutAsync(string bundleName, string bundleId, string exe, string args, CancellationToken ct)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appsDir = Path.Combine(home, "Applications");
        Directory.CreateDirectory(appsDir);

        var appBundle = Path.Combine(appsDir, $"{bundleName}.app");
        var macOsDir = Path.Combine(appBundle, "Contents", "MacOS");
        Directory.CreateDirectory(macOsDir);

        var scriptPath = Path.Combine(macOsDir, "open-radial");
        var scriptContent = $"#!/bin/sh\n\"{exe}\" {args} &\n";
        await File.WriteAllTextAsync(scriptPath, scriptContent, ct).ConfigureAwait(false);

        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.SetUnixFileMode(scriptPath,
                    UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                    UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                    UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }
            catch
            {
                // Ignore if filesystem doesn't support POSIX modes.
            }
        }

        var plistPath = Path.Combine(appBundle, "Contents", "Info.plist");
        var plist = $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>CFBundleName</key>
              <string>{bundleName}</string>
              <key>CFBundleIdentifier</key>
              <string>{bundleId}</string>
              <key>CFBundleVersion</key>
              <string>1.0.0</string>
              <key>CFBundleExecutable</key>
              <string>open-radial</string>
              <key>CFBundlePackageType</key>
              <string>APPL</string>
              <key>LSUIElement</key>
              <true/>
            </dict>
            </plist>
            """;
        await File.WriteAllTextAsync(plistPath, plist, ct).ConfigureAwait(false);

        _logger.LogInformation("Created macOS launcher app at {Path}.", appBundle);
        return appBundle;
    }
}
