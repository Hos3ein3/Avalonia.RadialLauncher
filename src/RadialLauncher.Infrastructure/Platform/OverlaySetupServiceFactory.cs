using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

public static class OverlaySetupServiceFactory
{
    public static IOverlaySetupService Create(
        IPlatformService platform,
        IPermissionService permissions,
        IProcessRunner? processRunner = null,
        IFileSystem? fileSystem = null,
        IRegistryAccessor? registryAccessor = null)
    {
        var runner = processRunner ?? new SystemProcessRunner();
        var fs = fileSystem ?? new SystemFileSystem();
        var reg = registryAccessor ?? new SystemRegistryAccessor();
        var appDataDir = platform.GetAppDataDirectory();

        if (OperatingSystem.IsWindows())
            return new WindowsOverlaySetupService(fs, reg, appDataDir);

        if (OperatingSystem.IsMacOS())
            return new MacOverlaySetupService(fs, permissions, appDataDir);

        return new LinuxOverlaySetupService(runner, fs, appDataDir);
    }
}
