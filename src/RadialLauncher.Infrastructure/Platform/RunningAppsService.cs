using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class RunningAppsService : IRunningAppsService
{
    private static readonly Guid RunningCategoryId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0004");

    private readonly IPlatformService _platform;
    private readonly ICommandAvailabilityChecker _commandChecker;
    private readonly IIconDetector _iconDetector;
    private readonly ILogger<RunningAppsService> _logger;

    public RunningAppsService(
        IPlatformService platform,
        ICommandAvailabilityChecker commandChecker,
        IIconDetector iconDetector,
        ILogger<RunningAppsService> logger)
    {
        _platform = platform;
        _commandChecker = commandChecker;
        _iconDetector = iconDetector;
        _logger = logger;
    }

    public async Task<MenuNode> CreateRunningAppsCategoryAsync(CancellationToken cancellationToken = default)
    {
        var category = new MenuNode
        {
            Id = RunningCategoryId,
            Name = "Running",
            IconPath = "builtin:terminal",
            Type = MenuNodeType.Category,
            IsEnabled = true
        };

        try
        {
            if (_platform.IsMacOS)
            {
                var apps = await GetMacRunningAppsAsync(cancellationToken).ConfigureAwait(false);
                category.Children.AddRange(apps);
            }
            else if (_platform.IsWindows)
            {
                category.Children.AddRange(GetWindowsRunningApps());
            }
            else
            {
                var linuxApps = await GetLinuxRunningWindowsAsync(cancellationToken).ConfigureAwait(false);
                category.Children.AddRange(linuxApps);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to enumerate running apps.");
        }

        return category;
    }

    public Task<LaunchResult> ActivateAsync(string identifier, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            try
            {
                if (_platform.IsMacOS)
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "/usr/bin/open",
                        UseShellExecute = false
                    };
                    psi.ArgumentList.Add("-a");
                    psi.ArgumentList.Add(identifier);
                    using var _ = Process.Start(psi);
                    return LaunchResult.Ok();
                }

                if (_platform.IsWindows && long.TryParse(identifier, out var hwndVal))
                {
                    var hwnd = new IntPtr(hwndVal);
                    ShowWindow(hwnd, 9); // SW_RESTORE
                    SetForegroundWindow(hwnd);
                    return LaunchResult.Ok();
                }

                if (_platform.IsLinux && _commandChecker.IsCommandAvailable("wmctrl"))
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "wmctrl",
                        UseShellExecute = false
                    };
                    psi.ArgumentList.Add("-ia");
                    psi.ArgumentList.Add(identifier);
                    using var _ = Process.Start(psi);
                    return LaunchResult.Ok();
                }

                return LaunchResult.Fail("Window switching is not supported for this entry on the current session.");
            }
            catch (Exception ex)
            {
                return LaunchResult.Fail($"Could not switch to '{identifier}': {ex.Message}");
            }
        }, cancellationToken);
    }

    private async Task<List<MenuNode>> GetMacRunningAppsAsync(CancellationToken ct)
    {
        var list = new List<MenuNode>();
        var psi = new ProcessStartInfo
        {
            FileName = "/usr/bin/osascript",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-e");
        psi.ArgumentList.Add("tell application \"System Events\" to get name of every process whose background only is false");

        using var proc = Process.Start(psi);
        if (proc is null)
            return list;

        var output = await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false);
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);

        foreach (var rawName in output.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (string.Equals(rawName, "RadialLauncher.App", StringComparison.OrdinalIgnoreCase))
                continue;

            var icon = await _iconDetector.DetectIconAsync(rawName, ct).ConfigureAwait(false);
            list.Add(new MenuNode
            {
                Id = Guid.NewGuid(),
                Name = rawName,
                IconPath = icon,
                Type = MenuNodeType.App,
                IsEnabled = true,
                AppDetails = new AppItemDetails
                {
                    LaunchType = LaunchType.RunningApp,
                    Command = rawName
                }
            });
        }

        return list.Take(12).ToList();
    }

    private static List<MenuNode> GetWindowsRunningApps()
    {
        var list = new List<MenuNode>();
        var currentPid = Environment.ProcessId;
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.Id == currentPid || proc.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(proc.MainWindowTitle))
                    continue;

                list.Add(new MenuNode
                {
                    Id = Guid.NewGuid(),
                    Name = proc.MainWindowTitle,
                    Type = MenuNodeType.App,
                    IsEnabled = true,
                    AppDetails = new AppItemDetails
                    {
                        LaunchType = LaunchType.RunningApp,
                        Command = proc.MainWindowHandle.ToInt64().ToString()
                    }
                });
            }
            catch
            {
                // Ignore inaccessible system processes.
            }
            finally
            {
                proc.Dispose();
            }
        }

        return list.Take(12).ToList();
    }

    private async Task<List<MenuNode>> GetLinuxRunningWindowsAsync(CancellationToken ct)
    {
        var list = new List<MenuNode>();
        if (!_commandChecker.IsCommandAvailable("wmctrl"))
            return list;

        var psi = new ProcessStartInfo
        {
            FileName = "wmctrl",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-l");

        using var proc = Process.Start(psi);
        if (proc is null)
            return list;

        var output = await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false);
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);

        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(' ', 4, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4)
                continue;

            var winId = parts[0];
            var title = parts[3].Trim();
            if (string.IsNullOrWhiteSpace(title) || title.Contains("RadialLauncher", StringComparison.OrdinalIgnoreCase))
                continue;

            list.Add(new MenuNode
            {
                Id = Guid.NewGuid(),
                Name = title,
                Type = MenuNodeType.App,
                IsEnabled = true,
                AppDetails = new AppItemDetails
                {
                    LaunchType = LaunchType.RunningApp,
                    Command = winId
                }
            });
        }

        return list.Take(12).ToList();
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
