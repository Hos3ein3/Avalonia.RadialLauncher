using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class CapabilityService : ICapabilityService
{
    private readonly IPlatformService _platform;

    public CapabilityService(IPlatformService platform)
    {
        _platform = platform;
    }

    public bool IsTransparencySupported()
    {
        if (_platform.IsWindows || _platform.IsMacOS)
            return true;

        if (_platform.IsLinux)
        {
            var hasDisplay = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")) ||
                             !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"));
            var softwareGl = string.Equals(Environment.GetEnvironmentVariable("LIBGL_ALWAYS_SOFTWARE"), "1", StringComparison.Ordinal);
            return hasDisplay && !softwareGl;
        }

        return false;
    }

    public bool IsBlurSupported()
    {
        // Windows 10/11 and macOS support Acrylic/Vibrancy blur in Avalonia.
        // Linux Wayland/X11 compositors do not expose a universal blur protocol in Avalonia 11.
        return _platform.IsWindows || _platform.IsMacOS;
    }

    public MenuStyleMode ResolveEffectiveStyle(MenuStyleMode requested, bool? runtimeTransparencyOk = null)
    {
        if (requested is MenuStyleMode.Classic or MenuStyleMode.Windows8Tiles or MenuStyleMode.Spotlight or MenuStyleMode.DockBar or MenuStyleMode.Carousel)
            return requested;

        if (requested == MenuStyleMode.Radial)
        {
            if (runtimeTransparencyOk == false)
                return MenuStyleMode.Classic;
            return MenuStyleMode.Radial;
        }

        // Auto mode
        if (runtimeTransparencyOk == false)
            return MenuStyleMode.Classic;

        return IsTransparencySupported() ? MenuStyleMode.Radial : MenuStyleMode.Classic;
    }
}
