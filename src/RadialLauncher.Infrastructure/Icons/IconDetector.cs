using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Icons;

public sealed class IconDetector : IIconDetector
{
    private readonly IPlatformService _platform;
    private readonly ILogger<IconDetector> _logger;

    public IconDetector(IPlatformService platform, ILogger<IconDetector> logger)
    {
        _platform = platform;
        _logger = logger;
    }

    public async Task<string?> DetectIconAsync(string command, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(command))
            return null;

        var trimmed = command.Trim();
        try
        {
            if (_platform.IsWindows && OperatingSystem.IsWindows())
                return await Task.Run(() => DetectWindowsIcon(trimmed), cancellationToken).ConfigureAwait(false);

            if (_platform.IsMacOS)
                return await DetectMacIconAsync(trimmed, cancellationToken).ConfigureAwait(false);

            return await Task.Run(() => DetectLinuxIcon(trimmed), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Icon detection failed for command {Command}.", trimmed);
            return null;
        }
    }

    private string GetCacheDirectory()
    {
        var dir = Path.Combine(_platform.GetAppDataDirectory(), "icon-cache");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string HashKey(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes[..8]).ToLowerInvariant();
    }

    [SupportedOSPlatform("windows")]
    private string? DetectWindowsIcon(string command)
    {
        if (!OperatingSystem.IsWindows())
            return null;

        var exePath = ResolveExecutableOnPath(command, new[] { ".exe", ".lnk" });
        if (exePath is null || !File.Exists(exePath))
            return null;

        var outPath = Path.Combine(GetCacheDirectory(), $"{HashKey(exePath)}.png");
        if (File.Exists(outPath))
            return outPath;

        using var icon = Icon.ExtractAssociatedIcon(exePath);
        if (icon is null)
            return null;

        using var bitmap = icon.ToBitmap();
        bitmap.Save(outPath, ImageFormat.Png);
        return outPath;
    }

    private async Task<string?> DetectMacIconAsync(string command, CancellationToken cancellationToken)
    {
        var appBundle = ResolveMacAppBundle(command);
        if (appBundle is null)
            return null;

        var resourcesDir = Path.Combine(appBundle, "Contents", "Resources");
        if (!Directory.Exists(resourcesDir))
            return null;

        var icnsName = ReadMacBundleIconName(Path.Combine(appBundle, "Contents", "Info.plist"));
        string? icnsPath = null;

        if (!string.IsNullOrWhiteSpace(icnsName))
        {
            var candidate = icnsName.EndsWith(".icns", StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(resourcesDir, icnsName)
                : Path.Combine(resourcesDir, icnsName + ".icns");

            if (File.Exists(candidate))
                icnsPath = candidate;
        }

        icnsPath ??= Directory.EnumerateFiles(resourcesDir, "*.icns").FirstOrDefault();
        if (icnsPath is null)
            return null;

        var outPath = Path.Combine(GetCacheDirectory(), $"{HashKey(icnsPath)}.png");
        if (File.Exists(outPath))
            return outPath;

        var psi = new ProcessStartInfo
        {
            FileName = "/usr/bin/sips",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.ArgumentList.Add("-s");
        psi.ArgumentList.Add("format");
        psi.ArgumentList.Add("png");
        psi.ArgumentList.Add("-Z");
        psi.ArgumentList.Add("128");
        psi.ArgumentList.Add(icnsPath);
        psi.ArgumentList.Add("--out");
        psi.ArgumentList.Add(outPath);

        using var proc = Process.Start(psi);
        if (proc is null)
            return null;

        await proc.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return proc.ExitCode == 0 && File.Exists(outPath) ? outPath : null;
    }

    private static string? ResolveMacAppBundle(string command)
    {
        if (command.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(command))
            return command;

        var idx = command.IndexOf(".app/", StringComparison.OrdinalIgnoreCase);
        if (idx > 0)
        {
            var bundle = command[..(idx + 4)];
            if (Directory.Exists(bundle))
                return bundle;
        }

        // Resolve bare app names like "Steam", "Spotify", "Google Chrome"
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var cleanName = Path.GetFileNameWithoutExtension(command);
        var candidates = new[]
        {
            $"/Applications/{cleanName}.app",
            $"/System/Applications/{cleanName}.app",
            Path.Combine(home, "Applications", $"{cleanName}.app")
        };

        return candidates.FirstOrDefault(Directory.Exists);
    }

    private static string? ReadMacBundleIconName(string infoPlistPath)
    {
        if (!File.Exists(infoPlistPath))
            return null;

        try
        {
            var doc = XDocument.Load(infoPlistPath);
            var keys = doc.Descendants("key");
            foreach (var key in keys)
            {
                if (string.Equals(key.Value.Trim(), "CFBundleIconFile", StringComparison.Ordinal))
                {
                    var next = key.ElementsAfterSelf("string").FirstOrDefault();
                    if (next is not null)
                        return next.Value.Trim();
                }
            }
        }
        catch
        {
            // Binary plist or malformed XML: fall back to first .icns in Resources.
        }

        return null;
    }

    private static string? DetectLinuxIcon(string command)
    {
        var baseName = Path.GetFileNameWithoutExtension(command);
        if (string.IsNullOrWhiteSpace(baseName))
            return null;

        var desktopIconName = FindIconNameFromDesktopFiles(baseName) ?? baseName;
        if (Path.IsPathRooted(desktopIconName) && File.Exists(desktopIconName))
            return desktopIconName;

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var searchRoots = new[]
        {
            Path.Combine(home, ".local/share/icons"),
            "/usr/share/icons/hicolor",
            "/usr/share/icons",
            "/usr/share/pixmaps"
        };

        foreach (var root in searchRoots)
        {
            if (!Directory.Exists(root))
                continue;

            var match = Directory.EnumerateFiles(root, $"{desktopIconName}.png", SearchOption.AllDirectories)
                .FirstOrDefault();
            if (match is not null)
                return match;
        }

        return null;
    }

    private static string? FindIconNameFromDesktopFiles(string baseName)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appDirs = new[]
        {
            Path.Combine(home, ".local/share/applications"),
            "/usr/share/applications",
            "/var/lib/flatpak/exports/share/applications"
        };

        foreach (var dir in appDirs)
        {
            if (!Directory.Exists(dir))
                continue;

            foreach (var desktopFile in Directory.EnumerateFiles(dir, "*.desktop"))
            {
                var fileName = Path.GetFileNameWithoutExtension(desktopFile);
                if (!fileName.Contains(baseName, StringComparison.OrdinalIgnoreCase))
                    continue;

                foreach (var line in File.ReadLines(desktopFile))
                {
                    if (line.StartsWith("Icon=", StringComparison.Ordinal))
                        return line["Icon=".Length..].Trim();
                }
            }
        }

        return null;
    }

    private static string? ResolveExecutableOnPath(string command, string[] extraExtensions)
    {
        if (File.Exists(command))
            return command;

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
            return null;

        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var direct = Path.Combine(dir, command);
            if (File.Exists(direct))
                return direct;

            foreach (var ext in extraExtensions)
            {
                var withExt = direct + ext;
                if (File.Exists(withExt))
                    return withExt;
            }
        }

        return null;
    }
}
