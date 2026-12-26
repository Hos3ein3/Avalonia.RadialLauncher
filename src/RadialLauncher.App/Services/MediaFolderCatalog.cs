using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.Services;

public sealed record MediaFolderInfo(string Id, string Title, string Description, string Path, bool Recursive, bool AllowSubfolders, string[] Patterns);

public sealed record MediaEntry(string FullPath, string Relative, bool IsFolder, long Size);

/// <summary>Every folder under Assets/myMedia that a feature owns, so Settings can manage them all in one place.</summary>
public static class MediaFolderCatalog
{
    public static IReadOnlyList<MediaFolderInfo> All(IPlatformService? platform)
    {
        var any = SplashAssetsService.ImageFilePatterns.Concat(SplashAssetsService.AudioFilePatterns).Concat(SplashAssetsService.VideoFilePatterns).ToArray();
        return new List<MediaFolderInfo>
        {
            new("startup", "Startup & splash media", "Splash images, sounds and videos played when the launcher starts, plus images used on confirmation pages.",
                SplashAssetsService.GetUserAssetsDirectory(platform), false, false, any),
            new("gallery", "Gallery", "Pictures, sounds and videos opened from the Gallery category with the built-in viewer and player. Sub-folders become folders in the menu.",
                SplashAssetsService.MediaFolders.Gallery(platform), true, true, any),
            new("screensaver", "Screen saver", "Pictures for the screen saver slideshow.",
                SplashAssetsService.MediaFolders.ScreenSaver(platform), true, true, SplashAssetsService.ImageFilePatterns),
            new("themes", "Theme media", "Videos, pictures and sounds you chose for a single theme in Settings → Themes (startup, loading and background sound).",
                SplashAssetsService.MediaFolders.Themes(platform), false, false, any),
            new("menu-sound", "Menu background sound", "Sounds you can loop while the menu is open.",
                SplashAssetsService.MediaFolders.MenuSound(platform), false, false, SplashAssetsService.AudioFilePatterns),
        };
    }

    public static bool IsMedia(string path) =>
        SplashAssetsService.ImageExtensions.Contains(Path.GetExtension(path)) ||
        SplashAssetsService.AudioExtensions.Contains(Path.GetExtension(path)) ||
        SplashAssetsService.VideoExtensions.Contains(Path.GetExtension(path));

    public static List<MediaEntry> Scan(MediaFolderInfo folder)
    {
        var result = new List<MediaEntry>();
        if (!Directory.Exists(folder.Path))
            return result;
        try
        {
            if (folder.AllowSubfolders)
                foreach (var d in Directory.EnumerateDirectories(folder.Path, "*", SearchOption.AllDirectories).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                    result.Add(new MediaEntry(d, Path.GetRelativePath(folder.Path, d), true, 0));
            var option = folder.Recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
            foreach (var f in Directory.EnumerateFiles(folder.Path, "*", option).Where(IsMedia).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                if (!folder.Recursive && f.Contains($"{Path.DirectorySeparatorChar}Controllers{Path.DirectorySeparatorChar}"))
                    continue;
                long size = 0;
                try { size = new FileInfo(f).Length; } catch { }
                result.Add(new MediaEntry(f, Path.GetRelativePath(folder.Path, f), false, size));
            }
        }
        catch { }
        return result;
    }

    /// <summary>A folder name that is a single, safe path segment.</summary>
    public static bool IsValidFolderName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Trim() == name && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name is not "." and not "..";

    public static string? CreateSubfolder(MediaFolderInfo folder, string name)
    {
        if (!folder.AllowSubfolders || !IsValidFolderName(name))
            return null;
        var path = Path.Combine(folder.Path, name);
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Deletes a file or folder, only when it really is inside the media folder.</summary>
    public static bool Delete(MediaFolderInfo folder, MediaEntry entry)
    {
        var root = Path.GetFullPath(folder.Path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var target = Path.GetFullPath(entry.FullPath);
        if (!target.StartsWith(root, StringComparison.Ordinal))
            return false;
        try
        {
            if (entry.IsFolder) Directory.Delete(target, recursive: true);
            else File.Delete(target);
            return true;
        }
        catch { return false; }
    }

    public static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / 1048576.0:0.#} MB"
    };
}
