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
        // The blur is drawn by the app from a screenshot of what is under the menu, so it needs no compositor support.
        // Linux needs a command-line screenshot tool (spectacle on KDE, gnome-screenshot, grim, or ImageMagick).
        if (_platform.IsLinux)
            return LinuxScreenshotToolAvailable();

        return _platform.IsWindows || _platform.IsMacOS;
    }

    private static bool LinuxScreenshotToolAvailable()
    {
        string[] tools = ["spectacle", "gnome-screenshot", "grim", "import"];
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in path.Split(':', StringSplitOptions.RemoveEmptyEntries))
        foreach (var tool in tools)
        {
            if (File.Exists(Path.Combine(dir, tool)))
                return true;
        }

        return false;
    }

    public MenuStyleMode ResolveEffectiveStyle(MenuStyleMode requested, bool? runtimeTransparencyOk = null)
    {
        if (requested is MenuStyleMode.Classic or MenuStyleMode.Windows8Tiles or MenuStyleMode.Spotlight or MenuStyleMode.DockBar or MenuStyleMode.Carousel || ConsoleStyles.IsConsole(requested))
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
