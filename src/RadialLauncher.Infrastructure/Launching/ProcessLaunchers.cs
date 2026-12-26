using System.Diagnostics;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Launching;

public sealed class WindowsProcessLauncher : IProcessLauncher
{
    private readonly ILogger<WindowsProcessLauncher> _logger;

    public WindowsProcessLauncher(ILogger<WindowsProcessLauncher> logger)
    {
        _logger = logger;
    }

    public Task<LaunchResult> LaunchAsync(AppItemDetails app, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (string.IsNullOrWhiteSpace(app.Command))
                return LaunchResult.Fail("No command or executable path configured.");

            try
            {
                var command = app.Command.Trim();
                var args = ArgumentQuoter.SplitArguments(app.Arguments);

                var startInfo = new ProcessStartInfo();
                if (!string.IsNullOrWhiteSpace(app.WorkingDirectory))
                    startInfo.WorkingDirectory = app.WorkingDirectory.Trim();

                if (ExtendedLaunchHelper.TryConfigure(app, command, ExtendedLaunchHelper.Os.Windows, startInfo))
                {
                    // ShellCommand / OpenUrl configured by the helper.
                }
                else if (app.LaunchType == LaunchType.Flatpak)
                {
                    startInfo.FileName = "flatpak";
                    startInfo.UseShellExecute = false;
                    startInfo.ArgumentList.Add("run");
                    startInfo.ArgumentList.Add(command);
                    foreach (var arg in args)
                        startInfo.ArgumentList.Add(arg);
                }
                else if (app.LaunchType == LaunchType.DesktopOrUrl)
                {
                    startInfo.FileName = command;
                    startInfo.UseShellExecute = true;
                }
                else if (ScriptLaunchHelper.TryResolveWindowsScript(command, app.RunInTerminal, out var winRunner, out var winPrefixArgs))
                {
                    startInfo.FileName = winRunner;
                    startInfo.UseShellExecute = false;
                    foreach (var p in winPrefixArgs)
                        startInfo.ArgumentList.Add(p);
                    foreach (var arg in args)
                        startInfo.ArgumentList.Add(arg);
                }
                else if (app.RunInTerminal)
                {
                    startInfo.FileName = "cmd.exe";
                    startInfo.UseShellExecute = false;
                    startInfo.ArgumentList.Add("/k");
                    startInfo.ArgumentList.Add(command);
                    foreach (var arg in args)
                        startInfo.ArgumentList.Add(arg);
                }
                else
                {
                    // UseShellExecute = true allows launching .lnk shortcuts, URIs (steam://), and documents cleanly.
                    startInfo.FileName = command;
                    startInfo.UseShellExecute = true;
                    if (args.Count > 0)
                        startInfo.Arguments = string.Join(" ", args.Select(ArgumentQuoter.QuoteWindowsArgument));
                }

                using var process = Process.Start(startInfo);
                _logger.LogInformation("Launched Windows app: {Command}", command);
                return LaunchResult.Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to launch Windows app: {Command}", app.Command);
                return LaunchResult.Fail($"Could not launch '{app.Command}': {ex.Message}");
            }
        }, cancellationToken);
    }
}

public sealed class LinuxProcessLauncher : IProcessLauncher
{
    private static readonly (string Binary, string ExecFlag)[] TerminalCandidates =
    {
        ("konsole", "-e"),
        ("kitty", "-e"),
        ("alacritty", "-e"),
        ("gnome-terminal", "--"),
        ("xfce4-terminal", "-x"),
        ("xterm", "-e"),
        ("x-terminal-emulator", "-e")
    };

    private readonly ICommandAvailabilityChecker _commandChecker;
    private readonly ILogger<LinuxProcessLauncher> _logger;

    public LinuxProcessLauncher(ICommandAvailabilityChecker commandChecker, ILogger<LinuxProcessLauncher> logger)
    {
        _commandChecker = commandChecker;
        _logger = logger;
    }

    public Task<LaunchResult> LaunchAsync(AppItemDetails app, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (string.IsNullOrWhiteSpace(app.Command))
                return LaunchResult.Fail("No command or executable path configured.");

            try
            {
                var command = app.Command.Trim();
                var args = ArgumentQuoter.SplitArguments(app.Arguments);

                var startInfo = new ProcessStartInfo
                {
                    UseShellExecute = false
                };

                if (!string.IsNullOrWhiteSpace(app.WorkingDirectory))
                    startInfo.WorkingDirectory = app.WorkingDirectory.Trim();

                if (ExtendedLaunchHelper.TryConfigure(app, command, ExtendedLaunchHelper.Os.Linux, startInfo))
                {
                    // ShellCommand / OpenUrl configured by the helper.
                }
                else if (app.LaunchType == LaunchType.Flatpak)
                {
                    startInfo.FileName = "flatpak";
                    startInfo.ArgumentList.Add("run");
                    startInfo.ArgumentList.Add(command);
                    foreach (var arg in args)
                        startInfo.ArgumentList.Add(arg);
                }
                else if (app.LaunchType == LaunchType.DesktopOrUrl)
                {
                    if (command.EndsWith(".desktop", StringComparison.OrdinalIgnoreCase) && _commandChecker.IsCommandAvailable("gio"))
                    {
                        startInfo.FileName = "gio";
                        startInfo.ArgumentList.Add("launch");
                        startInfo.ArgumentList.Add(command);
                    }
                    else
                    {
                        startInfo.FileName = "xdg-open";
                        startInfo.ArgumentList.Add(command);
                    }
                }
                else if (app.RunInTerminal)
                {
                    var terminal = TerminalCandidates.FirstOrDefault(t => _commandChecker.IsCommandAvailable(t.Binary));
                    if (string.IsNullOrEmpty(terminal.Binary))
                    {
                        return LaunchResult.Fail("No supported terminal emulator (konsole, kitty, alacritty, gnome-terminal, xterm) was found.");
                    }

                    startInfo.FileName = terminal.Binary;
                    startInfo.ArgumentList.Add(terminal.ExecFlag);
                    if (ScriptLaunchHelper.TryResolveUnixScript(command, out var unixRunner, out var unixPrefixArgs))
                    {
                        startInfo.ArgumentList.Add(unixRunner);
                        foreach (var p in unixPrefixArgs)
                            startInfo.ArgumentList.Add(p);
                    }
                    else
                    {
                        startInfo.ArgumentList.Add(command);
                    }
                    foreach (var arg in args)
                        startInfo.ArgumentList.Add(arg);
                }
                else if (ScriptLaunchHelper.TryResolveUnixScript(command, out var runner, out var prefixArgs))
                {
                    startInfo.FileName = runner;
                    foreach (var p in prefixArgs)
                        startInfo.ArgumentList.Add(p);
                    foreach (var arg in args)
                        startInfo.ArgumentList.Add(arg);
                }
                else
                {
                    startInfo.FileName = command;
                    foreach (var arg in args)
                        startInfo.ArgumentList.Add(arg);
                }

                using var process = Process.Start(startInfo);
                _logger.LogInformation("Launched Linux app: {Command}", command);
                return LaunchResult.Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to launch Linux app: {Command}", app.Command);
                return LaunchResult.Fail($"Could not launch '{app.Command}': {ex.Message}");
            }
        }, cancellationToken);
    }
}

public sealed class MacProcessLauncher : IProcessLauncher
{
    private readonly ILogger<MacProcessLauncher> _logger;

    public MacProcessLauncher(ILogger<MacProcessLauncher> logger)
    {
        _logger = logger;
    }

    public Task<LaunchResult> LaunchAsync(AppItemDetails app, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (string.IsNullOrWhiteSpace(app.Command))
                return LaunchResult.Fail("No command or executable path configured.");

            try
            {
                var command = app.Command.Trim();
                var args = ArgumentQuoter.SplitArguments(app.Arguments);

                var startInfo = new ProcessStartInfo
                {
                    UseShellExecute = false
                };

                if (!string.IsNullOrWhiteSpace(app.WorkingDirectory))
                    startInfo.WorkingDirectory = app.WorkingDirectory.Trim();

                if (ExtendedLaunchHelper.TryConfigure(app, command, ExtendedLaunchHelper.Os.Mac, startInfo))
                {
                    // ShellCommand / OpenUrl configured by the helper.
                }
                else if (app.LaunchType == LaunchType.Flatpak)
                {
                    startInfo.FileName = "flatpak";
                    startInfo.ArgumentList.Add("run");
                    startInfo.ArgumentList.Add(command);
                    foreach (var arg in args)
                        startInfo.ArgumentList.Add(arg);
                }
                else if (app.LaunchType == LaunchType.DesktopOrUrl)
                {
                    startInfo.FileName = "/usr/bin/open";
                    startInfo.ArgumentList.Add(command);
                }
                else if (command.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(command))
                {
                    startInfo.FileName = "/usr/bin/open";
                    startInfo.ArgumentList.Add("-a");
                    startInfo.ArgumentList.Add(command);
                    if (args.Count > 0)
                    {
                        startInfo.ArgumentList.Add("--args");
                        foreach (var arg in args)
                            startInfo.ArgumentList.Add(arg);
                    }
                }
                else if (ScriptLaunchHelper.TryResolveUnixScript(command, out var macRunner, out var macPrefixArgs) && !app.RunInTerminal)
                {
                    startInfo.FileName = macRunner;
                    foreach (var p in macPrefixArgs)
                        startInfo.ArgumentList.Add(p);
                    foreach (var arg in args)
                        startInfo.ArgumentList.Add(arg);
                }
                else if (app.RunInTerminal)
                {
                    string execCmd;
                    if (ScriptLaunchHelper.TryResolveUnixScript(command, out var termRunner, out var termPrefixArgs))
                    {
                        var parts = new List<string> { termRunner };
                        parts.AddRange(termPrefixArgs);
                        parts.AddRange(args);
                        execCmd = string.Join(" ", parts.Select(a => $"\"{a.Replace("\\", "\\\\").Replace("\"", "\\\"")}\""));
                    }
                    else
                    {
                        var parts = new List<string> { command };
                        parts.AddRange(args);
                        execCmd = string.Join(" ", parts.Select(a => $"\"{a.Replace("\\", "\\\\").Replace("\"", "\\\"")}\""));
                    }

                    var osaScript = $"tell application \"Terminal\"\nactivate\ndo script \"{execCmd.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"\nend tell";
                    startInfo.FileName = "/usr/bin/osascript";
                    startInfo.ArgumentList.Add("-e");
                    startInfo.ArgumentList.Add(osaScript);
                }
                else
                {
                    startInfo.FileName = command;
                    foreach (var arg in args)
                        startInfo.ArgumentList.Add(arg);
                }

                using var process = Process.Start(startInfo);
                _logger.LogInformation("Launched macOS app: {Command}", command);
                return LaunchResult.Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to launch macOS app: {Command}", app.Command);
                return LaunchResult.Fail($"Could not launch '{app.Command}': {ex.Message}");
            }
        }, cancellationToken);
    }
}

/// <summary>Launch types that are not tied to one OS launcher: shell commands and web addresses.</summary>
public static class ExtendedLaunchHelper
{
    public enum Os { Windows, Linux, Mac }

    public static bool TryConfigure(AppItemDetails app, string command, Os os, ProcessStartInfo si)
    {
        if (app.LaunchType == LaunchType.ShellCommand)
        {
            var full = string.IsNullOrWhiteSpace(app.Arguments) ? command : $"{command} {app.Arguments.Trim()}";
            si.UseShellExecute = false;
            if (os == Os.Windows)
            {
                si.FileName = "cmd.exe";
                si.ArgumentList.Add("/c");
                si.ArgumentList.Add(full);
                si.CreateNoWindow = !app.RunInTerminal;
            }
            else
            {
                si.FileName = "/bin/sh";
                si.ArgumentList.Add("-c");
                si.ArgumentList.Add(full);
            }
            return true;
        }

        if (app.LaunchType is LaunchType.OpenUrl or LaunchType.OpenBrowser)
        {
            var url = command.Contains("://") || command.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
                ? command
                : "https://" + command;

            // Arguments = optional browser, e.g. "firefox", "google-chrome --incognito" or "flatpak run org.mozilla.firefox".
            var browser = ArgumentQuoter.SplitArguments(app.Arguments);
            if (browser.Count > 0)
            {
                si.UseShellExecute = false;
                if (os == Os.Mac && !browser[0].StartsWith('/'))
                {
                    si.FileName = "/usr/bin/open";
                    si.ArgumentList.Add("-a");
                    si.ArgumentList.Add(browser[0]);
                    si.ArgumentList.Add(url);
                }
                else
                {
                    si.FileName = browser[0];
                    foreach (var extra in browser.Skip(1))
                        si.ArgumentList.Add(extra);
                    si.ArgumentList.Add(url);
                }
                return true;
            }

            switch (os)
            {
                case Os.Windows:
                    si.FileName = url;
                    si.UseShellExecute = true;
                    break;
                case Os.Mac:
                    si.UseShellExecute = false;
                    si.FileName = "/usr/bin/open";
                    si.ArgumentList.Add(url);
                    break;
                default:
                    si.UseShellExecute = false;
                    si.FileName = "xdg-open";
                    si.ArgumentList.Add(url);
                    break;
            }
            return true;
        }

        return false;
    }
}

public static class ScriptLaunchHelper
{
    public static bool TryResolveWindowsScript(string command, bool runInTerminal, out string runner, out string[] prefixArgs)
    {
        var ext = Path.GetExtension(command);
        switch (ext.ToLowerInvariant())
        {
            case ".ps1":
                runner = "powershell.exe";
                prefixArgs = runInTerminal
                    ? new[] { "-NoExit", "-ExecutionPolicy", "Bypass", "-File", command }
                    : new[] { "-ExecutionPolicy", "Bypass", "-File", command };
                return true;
            case ".bat":
            case ".cmd":
                runner = "cmd.exe";
                prefixArgs = new[] { runInTerminal ? "/k" : "/c", command };
                return true;
            case ".py":
                runner = "python";
                prefixArgs = new[] { command };
                return true;
            default:
                runner = string.Empty;
                prefixArgs = Array.Empty<string>();
                return false;
        }
    }

    public static bool TryResolveUnixScript(string command, out string runner, out string[] prefixArgs)
    {
        var ext = Path.GetExtension(command);
        switch (ext.ToLowerInvariant())
        {
            case ".sh":
            case ".command":
                runner = "/bin/sh";
                prefixArgs = new[] { command };
                return true;
            case ".bash":
                runner = "/bin/bash";
                prefixArgs = new[] { command };
                return true;
            case ".zsh":
                runner = "/bin/zsh";
                prefixArgs = new[] { command };
                return true;
            case ".py":
                runner = "python3";
                prefixArgs = new[] { command };
                return true;
            default:
                runner = string.Empty;
                prefixArgs = Array.Empty<string>();
                return false;
        }
    }
}

public static class ProcessLauncherFactory
{
    public static IProcessLauncher Create(
        IPlatformService platform,
        ICommandAvailabilityChecker commandChecker,
        ILoggerFactory loggerFactory)
    {
        if (platform.IsWindows)
            return new WindowsProcessLauncher(loggerFactory.CreateLogger<WindowsProcessLauncher>());

        if (platform.IsMacOS)
            return new MacProcessLauncher(loggerFactory.CreateLogger<MacProcessLauncher>());

        return new LinuxProcessLauncher(commandChecker, loggerFactory.CreateLogger<LinuxProcessLauncher>());
    }
}
