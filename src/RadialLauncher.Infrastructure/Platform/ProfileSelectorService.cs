using System.Diagnostics;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class ProfileSelectorService : IProfileSelectorService
{
    private readonly IGamepadInputService _gamepad;

    public ProfileSelectorService(IGamepadInputService gamepad)
    {
        _gamepad = gamepad;
    }

    public MenuNode ResolveActiveRoot(MenuConfig config, int screenCount) =>
        ResolveActiveProfile(config, screenCount)?.Root ?? config.Root;

    public MenuProfile? ResolveActiveProfile(MenuConfig config, int screenCount)
    {
        var hasLinuxJoystick = OperatingSystem.IsLinux() && File.Exists("/dev/input/js0");
        var context = new ProfileContext(
            IsGamepadConnected: _gamepad.IsEnabled || hasLinuxJoystick,
            ScreenCount: screenCount,
            CurrentTimeOfDay: DateTime.Now.TimeOfDay,
            IsProcessRunning: name =>
            {
                try
                {
                    return Process.GetProcessesByName(name).Length > 0;
                }
                catch
                {
                    return false;
                }
            });

        return ProfileSelector.SelectEffectiveProfile(config, context);
    }
}
