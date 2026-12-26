using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.Services;

public sealed record SplashAssetItem(
    string Name,
    bool IsBuiltIn,
    bool IsImage,
    Uri? ResourceUri,
    string? FilePath)
{
    public string SourceLabel => IsBuiltIn ? "Built-in (Assets)" : "Custom";
}

public static class SplashAssetsService
{
    public static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".gif", ".ico", ".tif", ".tiff", ".avif", ".heic", ".heif", ".svg"
    };

    public static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".m4a", ".mp3", ".wav", ".ogg", ".oga", ".opus", ".aac", ".flac", ".wma", ".aiff", ".aif", ".caf", ".webm", ".mid", ".midi"
    };

    public static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".webm", ".mov", ".avi", ".m4v", ".wmv", ".mpg", ".mpeg"
    };

    public static readonly string[] VideoFilePatterns = { "*.mp4", "*.mkv", "*.webm", "*.mov", "*.avi", "*.m4v", "*.wmv", "*.mpg", "*.mpeg" };

    public static List<string> GetUserSounds(IPlatformService? platform = null)
    {
        var dir = GetUserAssetsDirectory(platform);
        return Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir).Where(f => AudioExtensions.Contains(Path.GetExtension(f))).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList()
            : new List<string>();
    }

    /// <summary>Videos live next to the images and sounds in Assets/myMedia.</summary>
    public static List<string> GetVideos(IPlatformService? platform = null)
    {
        var dir = GetUserAssetsDirectory(platform);
        return Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir).Where(f => VideoExtensions.Contains(Path.GetExtension(f))).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList()
            : new List<string>();
    }

    public static readonly string[] ImageFilePatterns =
        ImageExtensions.Select(ext => $"*{ext}").ToArray();

    public static readonly string[] AudioFilePatterns =
        AudioExtensions.Select(ext => $"*{ext}").ToArray();

    public static string? TryGetWorkspaceMyMediaDirectory()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            if (string.IsNullOrWhiteSpace(start))
                continue;

            var dir = new DirectoryInfo(start);
            for (var depth = 0; depth < 7 && dir is not null; depth++, dir = dir.Parent)
            {
                var repoApp = Path.Combine(dir.FullName, "src", "RadialLauncher.App", "Assets", "myMedia");
                if (Directory.Exists(repoApp))
                    return repoApp;
            }
        }

        return null;
    }

    /// <summary>
    /// A saved sound / picture / video path that no longer exists (the app was updated or moved and an older version kept uploads
    /// next to the program) is looked up again by file name in the folders uploads can live in.
    /// </summary>
    public static string ResolveUserFile(string? path, IPlatformService? platform = null)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;
        if (File.Exists(path))
            return path;
        var name = Path.GetFileName(path);
        var candidates = new List<string> { GetUserAssetsDirectory(platform), MediaFolders.MenuSound(platform), MediaFolders.ScreenSaver(platform), MediaFolders.Gallery(platform) };
        try { candidates.Add(Path.Combine(AppContext.BaseDirectory, "Assets", "myMedia")); } catch { }
        if (platform is not null)
            candidates.Add(Path.Combine(Path.GetDirectoryName(platform.GetConfigFilePath()) ?? string.Empty, "Assets", "myMedia"));
        foreach (var dir in candidates.Where(d => !string.IsNullOrEmpty(d)).Distinct())
        {
            var hit = Path.Combine(dir, name);
            if (File.Exists(hit))
                return hit;
        }

        return path;
    }

    /// <summary>Each feature keeps its own media folder under Assets/myMedia so uploads never mix: startup splash media stay in the root.</summary>
    public static class MediaFolders
    {
        public const string GalleryName = "gallery";
        public const string ScreenSaverName = "screensaver";
        public const string MenuSoundName = "menu-sound";
        public const string ThemesName = "themes";
        public static string Themes(IPlatformService? p) => Path.Combine(GetUserAssetsDirectory(p), ThemesName);
        public static string Gallery(IPlatformService? p) => Path.Combine(GetUserAssetsDirectory(p), GalleryName);
        public static string ScreenSaver(IPlatformService? p) => Path.Combine(GetUserAssetsDirectory(p), ScreenSaverName);
        public static string MenuSound(IPlatformService? p) => Path.Combine(GetUserAssetsDirectory(p), MenuSoundName);
    }

    public static string GetUserAssetsDirectory(IPlatformService? platform = null, bool isImage = true)
    {
        var myMedia = TryGetWorkspaceMyMediaDirectory();
        if (myMedia is not null)
            return myMedia;

        string baseDir;
        if (platform is not null)
        {
            baseDir = Path.GetDirectoryName(platform.GetConfigFilePath())
                      ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }
        else
        {
            baseDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "RadialLauncher");
        }

        return Path.Combine(baseDir, "Assets", "myMedia");
    }

    /// <summary>Folders under Assets that belong to the app itself (profile pictures, controller pictures, fonts ...), never splash media.</summary>
    public static bool IsAppAssetFolder(string path)
    {
        var p = Uri.UnescapeDataString(path).Replace('\\', '/');
        return new[] { "/Avatars/", "/Controllers/", "/ControllerMaps/", "/Fonts/", "/Guide/" }.Any(f => p.Contains(f, StringComparison.OrdinalIgnoreCase));
    }

    public static List<SplashAssetItem> GetAssets(
        bool isImage,
        IEnumerable<string>? removedBuiltInNames = null,
        IPlatformService? platform = null)
    {
        var extensions = isImage ? ImageExtensions : AudioExtensions;
        var excluded = removedBuiltInNames is not null
            ? new HashSet<string>(removedBuiltInNames, StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var items = new List<SplashAssetItem>();
        var seenBuiltIn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var baseUri in new[]
                     {
                         new Uri("avares://RadialLauncher.App/Assets/myMedia"),
                         new Uri("avares://RadialLauncher.App/Assets")
                     })
            {
                foreach (var uri in AssetLoader.GetAssets(baseUri, null))
                {
                    var fileName = Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath));
                    var ext = Path.GetExtension(fileName);
                    if (!extensions.Contains(ext))
                        continue;
                    if (isImage && (string.Equals(Path.GetFileNameWithoutExtension(fileName), "tray-icon", StringComparison.OrdinalIgnoreCase) || string.Equals(Path.GetFileNameWithoutExtension(fileName), "app-icon", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    if (excluded.Contains(fileName) || IsAppAssetFolder(uri.AbsolutePath))
                        continue;

                    if (seenBuiltIn.Add(fileName))
                        items.Add(new SplashAssetItem(fileName, IsBuiltIn: true, IsImage: isImage, ResourceUri: uri, FilePath: null));
                }
            }
        }
        catch
        {
            // Fall back to scanning Assets directory on disk.
        }

        if (items.Count == 0)
        {
            foreach (var bundledDir in new[]
                     {
                         Path.Combine(AppContext.BaseDirectory, "Assets", "myMedia"),
                         Path.Combine(AppContext.BaseDirectory, "Assets")
                     })
            {
                if (!Directory.Exists(bundledDir))
                    continue;
                foreach (var file in Directory.EnumerateFiles(bundledDir))
                {
                    var fileName = Path.GetFileName(file);
                    var ext = Path.GetExtension(fileName);
                    if (!extensions.Contains(ext))
                        continue;
                    if (isImage && (string.Equals(Path.GetFileNameWithoutExtension(fileName), "tray-icon", StringComparison.OrdinalIgnoreCase) || string.Equals(Path.GetFileNameWithoutExtension(fileName), "app-icon", StringComparison.OrdinalIgnoreCase)))
                        continue;
                    if (excluded.Contains(fileName))
                        continue;

                    if (seenBuiltIn.Add(fileName))
                        items.Add(new SplashAssetItem(fileName, IsBuiltIn: true, IsImage: isImage, ResourceUri: null, FilePath: file));
                }
            }
        }

        var userDir = GetUserAssetsDirectory(platform, isImage);
        if (Directory.Exists(userDir))
        {
            foreach (var file in Directory.EnumerateFiles(userDir))
            {
                var fileName = Path.GetFileName(file);
                var ext = Path.GetExtension(fileName);
                if (!extensions.Contains(ext))
                    continue;
                if (seenBuiltIn.Contains(fileName))
                    continue;

                items.Add(new SplashAssetItem(fileName, IsBuiltIn: false, IsImage: isImage, ResourceUri: null, FilePath: file));
            }
        }

        return items;
    }

    public static string AddUserAsset(string sourcePath, bool isImage, IPlatformService? platform = null, string? subfolder = null)
    {
        var dir = GetUserAssetsDirectory(platform, isImage);
        if (!string.IsNullOrEmpty(subfolder))
            dir = Path.Combine(dir, subfolder);
        Directory.CreateDirectory(dir);

        var fileName = Path.GetFileName(sourcePath);
        var destPath = Path.Combine(dir, fileName);
        if (File.Exists(destPath))
        {
            var stem = Path.GetFileNameWithoutExtension(fileName);
            var ext = Path.GetExtension(fileName);
            destPath = Path.Combine(dir, $"{stem}-{DateTime.UtcNow:yyyyMMddHHmmss}{ext}");
        }

        File.Copy(sourcePath, destPath, overwrite: false);
        return destPath;
    }

    public static void RemoveAsset(SplashAssetItem item, IList<string> removedBuiltInNames)
    {
        if (!item.IsBuiltIn)
        {
            if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
                File.Delete(item.FilePath);
            return;
        }

        if (!removedBuiltInNames.Contains(item.Name, StringComparer.OrdinalIgnoreCase))
            removedBuiltInNames.Add(item.Name);

        // Also delete physical file if running from an unpacked/dev directory.
        try
        {
            var diskPath = item.FilePath ?? Path.Combine(AppContext.BaseDirectory, "Assets", item.Name);
            if (File.Exists(diskPath))
                File.Delete(diskPath);
        }
        catch
        {
            // Embedded avares:// assets in single-file production builds are hidden via removedBuiltInNames.
        }
    }

    public static Bitmap? TryLoadBitmap(SplashAssetItem item)
    {
        try
        {
            if (item.ResourceUri is not null)
            {
                using var stream = AssetLoader.Open(item.ResourceUri);
                return new Bitmap(stream);
            }

            if (!string.IsNullOrWhiteSpace(item.FilePath) && File.Exists(item.FilePath))
                return new Bitmap(item.FilePath);
        }
        catch
        {
            // Ignore unreadable image.
        }

        return null;
    }

    public static void PlayAssetSoundAsync(SplashAssetItem item)
    {
        _ = Task.Run(() =>
        {
            try
            {
                string? fileToPlay = null;
                if (item.ResourceUri is not null)
                {
                    var ext = Path.GetExtension(Uri.UnescapeDataString(item.ResourceUri.AbsolutePath));
                    if (string.IsNullOrEmpty(ext))
                        ext = ".m4a";

                    var tempDir = Path.Combine(Path.GetTempPath(), "RadialLauncher");
                    Directory.CreateDirectory(tempDir);
                    fileToPlay = Path.Combine(tempDir, $"splash-sound{ext}");

                    using var src = AssetLoader.Open(item.ResourceUri);
                    using var dst = File.Create(fileToPlay);
                    src.CopyTo(dst);
                }
                else if (!string.IsNullOrWhiteSpace(item.FilePath))
                {
                    fileToPlay = item.FilePath;
                }

                if (string.IsNullOrEmpty(fileToPlay) || !File.Exists(fileToPlay))
                    return;

                PlayAudioFile(fileToPlay);
            }
            catch
            {
                // Best-effort splash audio playback.
            }
        });
    }

    private static void PlayAudioFile(string filePath)
    {
        if (OperatingSystem.IsMacOS())
        {
            StartAudioProcess("/usr/bin/afplay", new[] { filePath });
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            mciSendString("close splash", null, 0, IntPtr.Zero);
            mciSendString($"open \"{filePath}\" alias splash", null, 0, IntPtr.Zero);
            mciSendString("play splash", null, 0, IntPtr.Zero);
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            (string Binary, string[] Args)[] candidates =
            [
                ("ffplay", new[] { "-nodisp", "-autoexit", "-loglevel", "quiet", filePath }),
                ("mpv", new[] { "--no-video", "--really-quiet", filePath }),
                ("cvlc", new[] { "--play-and-exit", "--intf", "dummy", filePath }),
                ("pw-play", new[] { filePath }),
                ("paplay", new[] { filePath }),
                ("aplay", new[] { filePath })
            ];

            foreach (var (binary, args) in candidates)
            {
                if (StartAudioProcess(binary, args))
                    break;
            }
        }
    }

    private static bool StartAudioProcess(string binary, string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = binary,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);

            return Process.Start(psi) is not null;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, System.Text.StringBuilder? buffer, int bufferSize, IntPtr hwndCallback);
}
