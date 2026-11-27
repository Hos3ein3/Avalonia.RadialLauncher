using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class PowerMenuProvider : IPowerMenuProvider
{
    private static readonly Guid PowerCategoryId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0001");

    private readonly IPlatformService _platform;

    public PowerMenuProvider(IPlatformService platform)
    {
        _platform = platform;
    }

    public MenuNode CreatePowerCategory()
    {
        var category = new MenuNode
        {
            Id = PowerCategoryId,
            Name = "Power",
            IconPath = "builtin:power",
            Type = MenuNodeType.Category,
            IsEnabled = true
        };

        if (_platform.IsWindows)
        {
            category.Children.AddRange(new[]
            {
                MakePowerApp("Shutdown", "builtin:shutdown", "shutdown.exe", "/s /t 0", confirm: true),
                MakePowerApp("Restart", "builtin:restart", "shutdown.exe", "/r /t 0", confirm: true),
                MakePowerApp("Sleep", "builtin:sleep", "rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0"),
                MakePowerApp("Hibernate", "builtin:hibernate", "shutdown.exe", "/h", confirm: true),
                MakePowerApp("Lock", "builtin:lock", "rundll32.exe", "user32.dll,LockWorkStation")
            });
        }
        else if (_platform.IsMacOS)
        {
            category.Children.AddRange(new[]
            {
                MakePowerApp("Sleep", "builtin:sleep", "/usr/bin/pmset", "sleepnow"),
                MakePowerApp("Lock Screen", "builtin:lock", "/usr/bin/pmset", "displaysleepnow"),
                MakePowerApp("Restart", "builtin:restart", "/usr/bin/osascript", "-e \"tell app \\\"System Events\\\" to restart\"", confirm: true),
                MakePowerApp("Shut Down", "builtin:shutdown", "/usr/bin/osascript", "-e \"tell app \\\"System Events\\\" to shut down\"", confirm: true)
            });
        }
        else
        {
            category.Children.AddRange(new[]
            {
                MakePowerApp("Shutdown", "builtin:shutdown", "systemctl", "poweroff", confirm: true),
                MakePowerApp("Restart", "builtin:restart", "systemctl", "reboot", confirm: true),
                MakePowerApp("Sleep", "builtin:sleep", "systemctl", "suspend"),
                MakePowerApp("Hibernate", "builtin:hibernate", "systemctl", "hibernate", confirm: true),
                MakePowerApp("Log Out", "builtin:lock", "loginctl", "terminate-session self", confirm: true)
            });
        }

        return category;
    }

    private static MenuNode MakePowerApp(string name, string iconKey, string command, string arguments, bool confirm = false)
    {
        return new MenuNode
        {
            Id = Guid.NewGuid(),
            Name = name,
            IconPath = iconKey,
            Type = MenuNodeType.App,
            IsEnabled = true,
            AppDetails = new AppItemDetails
            {
                LaunchType = LaunchType.Executable,
                Command = command,
                Arguments = arguments,
                RequireConfirmation = confirm
            }
        };
    }
}
