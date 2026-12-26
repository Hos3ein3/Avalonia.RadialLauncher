using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.Services;

/// <summary>Copies the pictures chosen for profiles into the data folder and loads them for display.</summary>
public static class ProfilePictureStore
{
    public static string Directory(IPlatformService platform) => Path.Combine(platform.GetAppDataDirectory(), "users", "avatars");

    /// <summary>Copies a picture for a context-aware profile; returns the new path.</summary>
    public static string? Import(IPlatformService platform, Guid profileId, string source)
    {
        try
        {
            if (!File.Exists(source))
                return null;
            System.IO.Directory.CreateDirectory(Directory(platform));
            var dest = Path.Combine(Directory(platform), $"look-{profileId:N}-{DateTime.UtcNow:yyyyMMddHHmmss}{Path.GetExtension(source)}");
            File.Copy(source, dest, overwrite: true);
            return dest;
        }
        catch { return null; }
    }

    /// <summary>Deletes a picture, but only one that lives in our own avatars folder.</summary>
    public static void Delete(IPlatformService platform, string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path) &&
                Path.GetFullPath(path).StartsWith(Path.GetFullPath(Directory(platform)), StringComparison.Ordinal))
                File.Delete(path);
        }
        catch { }
    }

    /// <summary>The built-in profile pictures that come with RadialLauncher (Assets/Avatars).</summary>
    public static IReadOnlyList<(string Name, Uri Uri)> DefaultAvatars()
    {
        try
        {
            return AssetLoader.GetAssets(new Uri("avares://RadialLauncher.App/Assets/Avatars/"), null)
                .Where(u => u.AbsolutePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                .OrderBy(u => u.AbsolutePath, StringComparer.OrdinalIgnoreCase)
                .Select(u =>
                {
                    var file = Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(u.AbsolutePath));
                    return (char.ToUpperInvariant(file[0]) + file[1..].Replace('-', ' '), u);
                })
                .ToList();
        }
        catch { return Array.Empty<(string, Uri)>(); }
    }

    public static Bitmap? LoadAsset(Uri uri, int width = 160)
    {
        try
        {
            using var stream = AssetLoader.Open(uri);
            return Bitmap.DecodeToWidth(stream, width);
        }
        catch { return null; }
    }

    /// <summary>Copies a built-in picture to a file (so it can be used like an uploaded one).</summary>
    public static string? ExtractDefault(IPlatformService platform, Uri uri)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory(platform));
            var dest = Path.Combine(Directory(platform), "default-" + Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath)));
            using var src = AssetLoader.Open(uri);
            using var dst = File.Create(dest);
            src.CopyTo(dst);
            return dest;
        }
        catch { return null; }
    }

    public static Bitmap? Load(string? path, int width = 160)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return null;
            using var fs = File.OpenRead(path);
            return Bitmap.DecodeToWidth(fs, width);
        }
        catch { return null; }
    }
}
