using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

public enum GalleryKind { Image, Sound, Video }

public sealed record GalleryItem(string Path, GalleryKind Kind)
{
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);
}

/// <summary>
/// The Gallery: pictures, sounds and videos you put in Assets/myMedia/gallery, shown in the menu (built-in "Gallery" category) and in
/// Settings → Gallery, and opened with the launcher's own viewer / player (not the operating system's).
/// </summary>
public static class GalleryService
{
    public static string Folder(IPlatformService? platform) => SplashAssetsService.MediaFolders.Gallery(platform);

    public static GalleryKind? KindOf(string path)
    {
        var ext = System.IO.Path.GetExtension(path);
        if (SplashAssetsService.ImageExtensions.Contains(ext)) return GalleryKind.Image;
        if (SplashAssetsService.AudioExtensions.Contains(ext)) return GalleryKind.Sound;
        if (SplashAssetsService.VideoExtensions.Contains(ext)) return GalleryKind.Video;
        return null;
    }

    public static List<GalleryItem> Scan(string folder, bool recursive = true)
    {
        var list = new List<GalleryItem>();
        try
        {
            if (!Directory.Exists(folder))
                return list;
            foreach (var f in Directory.EnumerateFiles(folder, "*", recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                if (KindOf(f) is { } k)
                    list.Add(new GalleryItem(f, k));
        }
        catch { }
        return list;
    }

    private static string IconFor(GalleryKind kind) => kind switch { GalleryKind.Image => "builtin:photo", GalleryKind.Sound => "builtin:music", _ => "builtin:video" };

    /// <summary>The "Gallery" folder of the menu: sub-folders become folders, files become entries that open in the built-in viewer.</summary>
    public static MenuNode BuildCategory(string folder)
    {
        var root = new MenuNode { Name = "Gallery", IconPath = "builtin:photo", Type = MenuNodeType.Category, IsEnabled = true };
        void Fill(MenuNode into, string dir, int depth)
        {
            if (!Directory.Exists(dir))
                return;
            foreach (var sub in Directory.EnumerateDirectories(dir).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                if (depth >= 3)
                    break;
                var node = new MenuNode { Id = StableId(sub), Name = System.IO.Path.GetFileName(sub), IconPath = "builtin:folder", Type = MenuNodeType.Category, IsEnabled = true };
                Fill(node, sub, depth + 1);
                if (node.Children.Count > 0)
                    into.Children.Add(node);
            }

            foreach (var item in Scan(dir, recursive: false))
                into.Children.Add(new MenuNode
                {
                    Id = StableId(item.Path),
                    Name = item.Name,
                    IconPath = IconFor(item.Kind),
                    // a picture is its own cover art in the themes that show covers; icon and cover stay different things
                    CoverArtPath = item.Kind == GalleryKind.Image ? item.Path : null,
                    Type = MenuNodeType.App,
                    IsEnabled = true,
                    AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenGallery, Command = item.Path }
                });
        }

        Fill(root, folder, 0);
        if (root.Children.Count == 0)
            root.Children.Add(new MenuNode { Name = "Empty - add files in Settings → Gallery", IconPath = "builtin:photo", Type = MenuNodeType.App, IsEnabled = false, AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenGallery, Command = "" } });
        return root;
    }

    private static Guid StableId(string path)
    {
        var hash = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(path));
        return new Guid(hash);
    }

    /// <summary>Opens a file in the right built-in window, with the other files of the same kind as the playlist / slideshow.</summary>
    public static bool Open(string path, IPlatformService? platform, AppSettings? settings = null)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || KindOf(path) is not { } kind)
            return false;
        var folder = System.IO.Path.GetDirectoryName(path) ?? Folder(platform);
        var siblings = Scan(folder, recursive: false).Where(i => i.Kind == kind).Select(i => i.Path).ToList();
        var index = Math.Max(0, siblings.FindIndex(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase)));
        if (siblings.Count == 0)
            siblings.Add(path);

        if (kind == GalleryKind.Image)
            new ImageViewerWindow(siblings, index, settings).Show();
        else
            MediaPlayerWindow.Open(siblings, index, kind == GalleryKind.Video, settings);
        return true;
    }
}
