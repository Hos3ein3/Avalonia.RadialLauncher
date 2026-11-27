using System.Diagnostics;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class PresentationModeService : IPresentationModeService
{
    private readonly IPlatformService _platform;
    private readonly ICommandAvailabilityChecker _commandChecker;

    public bool IsActive { get; private set; }
    public event Action<bool>? StateChanged;

    public PresentationModeService(IPlatformService platform, ICommandAvailabilityChecker commandChecker)
    {
        _platform = platform;
        _commandChecker = commandChecker;
    }

    public MenuNode CreateFocusCategory()
    {
        return new MenuNode
        {
            Id = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0006"),
            Name = IsActive ? "Presenting (ON)" : "Present / Focus",
            IconPath = IsActive ? "builtin:eye_off" : "builtin:tv",
            Type = MenuNodeType.Category,
            IsEnabled = true,
            Children =
            {
                MakeItem(
                    "eeeeeeee-ffff-0000-1111-000000000031",
                    IsActive ? "Exit Presentation Mode" : "Start Presentation Mode",
                    "builtin:eye_off",
                    "toggle"),
                MakeItem(
                    "eeeeeeee-ffff-0000-1111-000000000032",
                    "Silence Notifications (On)",
                    "builtin:bell_off",
                    "on"),
                MakeItem(
                    "eeeeeeee-ffff-0000-1111-000000000033",
                    "Restore Notifications (Off)",
                    "builtin:bell",
                    "off")
            }
        };
    }

    public Task<LaunchResult> ToggleAsync(CancellationToken cancellationToken = default) =>
        SetActiveAsync(!IsActive, cancellationToken);

    public async Task<LaunchResult> SetActiveAsync(bool active, CancellationToken cancellationToken = default)
    {
        IsActive = active;
        StateChanged?.Invoke(active);

        try
        {
            if (_platform.IsMacOS)
                await ApplyMacOsDoNotDisturbAsync(active, cancellationToken).ConfigureAwait(false);
            else if (_platform.IsLinux)
                await ApplyLinuxDoNotDisturbAsync(active, cancellationToken).ConfigureAwait(false);
            else if (_platform.IsWindows)
                await ApplyWindowsFocusAssistAsync(active, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // OS-level DND is best-effort; RadialLauncher presentation state still toggles cleanly.
        }

        return LaunchResult.Ok();
    }

    private static async Task ApplyMacOsDoNotDisturbAsync(bool active, CancellationToken ct)
    {
        // Try shortcuts if user has a Focus shortcut, otherwise best-effort defaults write
        var shortcutName = active ? "Turn On Do Not Disturb" : "Turn Off Do Not Disturb";
        await RunQuietAsync("/usr/bin/shortcuts", new[] { "run", shortcutName }, ct).ConfigureAwait(false);
    }

    private async Task ApplyLinuxDoNotDisturbAsync(bool active, CancellationToken ct)
    {
        if (_commandChecker.IsCommandAvailable("gsettings"))
        {
            var val = active ? "false" : "true";
            await RunQuietAsync("gsettings", new[] { "set", "org.gnome.desktop.notifications", "show-banners", val }, ct).ConfigureAwait(false);
        }

        if (_commandChecker.IsCommandAvailable("dunstctl"))
        {
            await RunQuietAsync("dunstctl", new[] { "set-paused", active ? "true" : "false" }, ct).ConfigureAwait(false);
        }
    }

    private static async Task ApplyWindowsFocusAssistAsync(bool active, CancellationToken ct)
    {
        var val = active ? "0" : "1";
        await RunQuietAsync("reg", new[]
        {
            "add",
            @"HKCU\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings",
            "/v", "NOC_GLOBAL_SETTING_TOASTS_ENABLED",
            "/t", "REG_DWORD",
            "/d", val,
            "/f"
        }, ct).ConfigureAwait(false);
    }

    private static async Task RunQuietAsync(string fileName, string[] args, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);

            using var proc = Process.Start(psi);
            if (proc is not null)
                await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            // Ignore missing OS utility.
        }
    }

    private static MenuNode MakeItem(string guid, string name, string icon, string action) => new()
    {
        Id = Guid.Parse(guid),
        Name = name,
        IconPath = icon,
        Type = MenuNodeType.App,
        IsEnabled = true,
        AppDetails = new AppItemDetails
        {
            LaunchType = LaunchType.FocusAction,
            Command = action
        }
    };
}
