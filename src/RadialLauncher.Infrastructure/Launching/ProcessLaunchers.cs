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

                if (app.LaunchType == LaunchType.Flatpak)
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

                if (app.LaunchType == LaunchType.Flatpak)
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
                    startInfo.ArgumentList.Add(command);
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

                if (app.LaunchType == LaunchType.Flatpak)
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
                else if (app.RunInTerminal)
                {
                    // Launch Terminal.app directly with the executable when no arguments are needed;
                    // otherwise run directly without shell string interpolation.
                    if (args.Count == 0)
                    {
                        startInfo.FileName = "/usr/bin/open";
                        startInfo.ArgumentList.Add("-a");
                        startInfo.ArgumentList.Add("Terminal");
                        startInfo.ArgumentList.Add(command);
                    }
                    else
                    {
                        startInfo.FileName = command;
                        foreach (var arg in args)
                            startInfo.ArgumentList.Add(arg);
                    }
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
