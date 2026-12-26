using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Icons;

public sealed class InstalledAppsProvider : IInstalledAppsProvider
{
    private readonly IPlatformService _platform;
    private readonly IIconDetector _iconDetector;
    private readonly ILogger<InstalledAppsProvider> _logger;

    public InstalledAppsProvider(
        IPlatformService platform,
        IIconDetector iconDetector,
        ILogger<InstalledAppsProvider> logger)
    {
        _platform = platform;
        _iconDetector = iconDetector;
        _logger = logger;
    }

    public async Task<IReadOnlyList<InstalledAppEntry>> GetInstalledAppsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (_platform.IsWindows)
                return await ScanWindowsWithIconsAsync(cancellationToken).ConfigureAwait(false);

            if (_platform.IsMacOS)
                return await ScanMacApplicationsAsync(cancellationToken).ConfigureAwait(false);

            return await Task.Run(ScanLinuxDesktopAndFlatpak, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to scan installed applications.");
            return Array.Empty<InstalledAppEntry>();
        }
    }

    /// <summary>Start Menu shortcuts plus each one's icon (extracted to PNG in the icon cache, a few at a time).</summary>
    private async Task<IReadOnlyList<InstalledAppEntry>> ScanWindowsWithIconsAsync(CancellationToken cancellationToken)
    {
        var apps = await Task.Run(ScanWindowsStartMenu, cancellationToken).ConfigureAwait(false);
        using var gate = new SemaphoreSlim(8);

        async Task<InstalledAppEntry> WithIcon(InstalledAppEntry app)
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var icon = await _iconDetector.DetectIconAsync(app.Command, cancellationToken).ConfigureAwait(false);
                return icon is null ? app : app with { IconPath = icon };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return app;
            }
            finally
            {
                gate.Release();
            }
        }

        var enriched = await Task.WhenAll(apps.Select(WithIcon)).ConfigureAwait(false);
        return enriched;
    }

    private static IReadOnlyList<InstalledAppEntry> ScanWindowsStartMenu()
    {
        var results = new List<InstalledAppEntry>();
        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs)
        };

        foreach (var root in folders)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                continue;

            foreach (var lnk in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories).Take(1500))
            {
                var name = Path.GetFileNameWithoutExtension(lnk);
                if (string.IsNullOrWhiteSpace(name) ||
                    name.Contains("uninstall", StringComparison.OrdinalIgnoreCase))
                    continue;

                results.Add(new InstalledAppEntry(
                    Name: name,
                    LaunchType: LaunchType.Executable,
                    Command: lnk,
                    SourceDescription: "Start Menu"));
            }
        }

        return results
            .DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task<IReadOnlyList<InstalledAppEntry>> ScanMacApplicationsAsync(CancellationToken cancellationToken)
    {
        var results = new List<InstalledAppEntry>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var folders = new[]
        {
            "/Applications",
            "/System/Applications",
            Path.Combine(home, "Applications")
        };

        foreach (var root in folders)
        {
            if (!Directory.Exists(root))
                continue;

            foreach (var appDir in Directory.EnumerateDirectories(root, "*.app"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = Path.GetFileNameWithoutExtension(appDir);
                if (string.IsNullOrWhiteSpace(name) || name.StartsWith('.'))
                    continue;

                var icon = await _iconDetector.DetectIconAsync(appDir, cancellationToken).ConfigureAwait(false);
                results.Add(new InstalledAppEntry(
                    Name: name,
                    LaunchType: LaunchType.Executable,
                    Command: appDir,
                    IconPath: icon,
                    SourceDescription: root));
            }
        }

        return results
            .DistinctBy(x => x.Command, StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private IReadOnlyList<InstalledAppEntry> ScanLinuxDesktopAndFlatpak()
    {
        var icons = new LinuxIconResolver(_platform.GetAppDataDirectory());
        var results = new List<InstalledAppEntry>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var desktopDirs = new[]
        {
            (Path.Combine(home, ".local/share/applications"), false),
            ("/usr/share/applications", false),
            (Path.Combine(home, ".local/share/flatpak/exports/share/applications"), true),
            ("/var/lib/flatpak/exports/share/applications", true)
        };

        foreach (var (dir, isFlatpak) in desktopDirs)
        {
            if (!Directory.Exists(dir))
                continue;

            foreach (var file in Directory.EnumerateFiles(dir, "*.desktop"))
            {
                var parsed = ParseDesktopFile(file, isFlatpak, icons);
                if (parsed is not null)
                    results.Add(parsed);
            }
        }

        return results
            .DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static InstalledAppEntry? ParseDesktopFile(string filePath, bool isFlatpak, LinuxIconResolver icons)
    {
        string? name = null;
        string? exec = null;
        string? icon = null;
        string? categories = null;
        var noDisplay = false;
        var inDesktopEntry = false;

        foreach (var raw in File.ReadLines(filePath))
        {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                inDesktopEntry = string.Equals(line, "[Desktop Entry]", StringComparison.Ordinal);
                continue;
            }

            if (!inDesktopEntry || line.StartsWith('#') || !line.Contains('='))
                continue;

            var eq = line.IndexOf('=');
            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim();

            switch (key)
            {
                case "Name" when name is null:
                    name = val;
                    break;
                case "Exec" when exec is null:
                    exec = val;
                    break;
                case "Icon" when icon is null:
                    icon = val;
                    break;
                case "Categories" when categories is null:
                    categories = val;
                    break;
                case "NoDisplay" when val.Equals("true", StringComparison.OrdinalIgnoreCase):
                    noDisplay = true;
                    break;
            }
        }

        if (noDisplay || string.IsNullOrWhiteSpace(name))
            return null;

        // Icon= is normally a theme icon name ("firefox"), so look it up in the icon themes instead of expecting a path.
        icon = icons.Resolve(icon);

        if (isFlatpak)
        {
            var appId = Path.GetFileNameWithoutExtension(filePath);
            return new InstalledAppEntry(
                Name: name,
                LaunchType: LaunchType.Flatpak,
                Command: appId,
                IconPath: icon,
                SourceDescription: "Flatpak",
                Hint: categories);
        }

        return new InstalledAppEntry(
            Name: name,
            LaunchType: LaunchType.DesktopOrUrl,
            Command: filePath,
            IconPath: icon,
            SourceDescription: "Desktop Entry",
            Hint: categories);
    }
}
