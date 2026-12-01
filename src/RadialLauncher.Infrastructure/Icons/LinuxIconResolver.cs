using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SkiaSharp;
using Svg.Skia;

namespace RadialLauncher.Infrastructure.Icons;

/// <summary>
/// Turns the Icon= value of a .desktop file (usually a theme icon NAME like "firefox", not a path) into a PNG file the app can
/// display. Searches the icon themes, Flatpak exports and pixmaps; SVG-only icons are rasterised into the app's icon cache.
/// </summary>
public sealed class LinuxIconResolver
{
    private sealed record IconFile(string Path, int Size, bool IsSvg, bool IsHicolor);

    private static readonly Regex SizeDir = new(@"(?:^|/)(\d{2,4})(?:x\d{2,4})?(?:@\d)?(?:/|$)", RegexOptions.Compiled);

    private readonly string _cacheDirectory;
    private Dictionary<string, List<IconFile>>? _index;
    private readonly object _gate = new();

    public LinuxIconResolver(string appDataDirectory)
    {
        _cacheDirectory = Path.Combine(appDataDirectory, "icon-cache");
    }

    public string? Resolve(string? iconValue)
    {
        if (string.IsNullOrWhiteSpace(iconValue))
            return null;

        var value = iconValue.Trim();
        try
        {
            if (Path.IsPathRooted(value))
                return File.Exists(value) ? ToDisplayable(value) : null;

            var name = value;
            var ext = Path.GetExtension(name);
            if (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".svg", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".xpm", StringComparison.OrdinalIgnoreCase))
                name = Path.GetFileNameWithoutExtension(name);

            var index = GetIndex();
            if (!index.TryGetValue(name, out var candidates) || candidates.Count == 0)
                return null;

            // Prefer a PNG close to 128px, then any SVG (rasterised), then whatever PNG is left.
            var best = candidates
                .Where(c => !c.IsSvg)
                .OrderByDescending(c => c.IsHicolor)
                .ThenBy(c => Math.Abs(c.Size - 128))
                .FirstOrDefault()
                ?? candidates.Where(c => c.IsSvg).OrderByDescending(c => c.IsHicolor).FirstOrDefault();

            return best is null ? null : ToDisplayable(best.Path);
        }
        catch
        {
            return null;
        }
    }

    private string? ToDisplayable(string file)
    {
        var ext = Path.GetExtension(file);
        if (ext.Equals(".png", StringComparison.OrdinalIgnoreCase) || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase))
            return file;
        if (!ext.Equals(".svg", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".svgz", StringComparison.OrdinalIgnoreCase))
            return null;

        Directory.CreateDirectory(_cacheDirectory);
        var key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(file)))[..16];
        var target = Path.Combine(_cacheDirectory, $"desktop-{key}.png");
        if (File.Exists(target))
            return target;

        try
        {
            using var svg = new SKSvg();
            var picture = svg.Load(file);
            if (picture is null || picture.CullRect.Width <= 0 || picture.CullRect.Height <= 0)
                return null;

            const int size = 128;
            var scale = Math.Min(size / picture.CullRect.Width, size / picture.CullRect.Height);
            using var bitmap = new SKBitmap(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Transparent);
            canvas.Translate((size - picture.CullRect.Width * scale) / 2f, (size - picture.CullRect.Height * scale) / 2f);
            canvas.Scale(scale);
            canvas.DrawPicture(picture);
            canvas.Flush();

            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Create(target);
            data.SaveTo(stream);
            return target;
        }
        catch
        {
            return null;
        }
    }

    private Dictionary<string, List<IconFile>> GetIndex()
    {
        lock (_gate)
        {
            return _index ??= BuildIndex();
        }
    }

    /// <summary>One pass over the icon directories: icon name → every PNG/SVG found under an "apps" folder (or pixmaps).</summary>
    private static Dictionary<string, List<IconFile>> BuildIndex()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = new List<string>
        {
            Path.Combine(home, ".local/share/icons"),
            Path.Combine(home, ".icons"),
            Path.Combine(home, ".local/share/flatpak/exports/share/icons"),
            "/var/lib/flatpak/exports/share/icons",
            "/usr/local/share/icons",
            "/usr/share/icons",
            "/usr/share/pixmaps"
        };

        var xdg = Environment.GetEnvironmentVariable("XDG_DATA_DIRS");
        if (!string.IsNullOrWhiteSpace(xdg))
        {
            foreach (var d in xdg.Split(':', StringSplitOptions.RemoveEmptyEntries))
            {
                var icons = Path.Combine(d, "icons");
                if (!roots.Contains(icons))
                    roots.Add(icons);
            }
        }

        var index = new Dictionary<string, List<IconFile>>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots.Where(Directory.Exists))
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, "*.*", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    MatchCasing = MatchCasing.CaseInsensitive
                });
            }
            catch
            {
                continue;
            }

            foreach (var file in files)
            {
                var ext = Path.GetExtension(file);
                var isSvg = ext.Equals(".svg", StringComparison.OrdinalIgnoreCase);
                if (!isSvg && !ext.Equals(".png", StringComparison.OrdinalIgnoreCase))
                    continue;

                var normalized = file.Replace('\\', '/');
                var isPixmap = normalized.Contains("/pixmaps/", StringComparison.Ordinal);
                if (!isPixmap && !normalized.Contains("/apps/", StringComparison.Ordinal) && !normalized.Contains("/apps", StringComparison.Ordinal))
                    continue;

                var size = isSvg ? 512 : 0;
                var m = SizeDir.Match(normalized);
                if (!isSvg && m.Success && int.TryParse(m.Groups[1].Value, out var parsed))
                    size = parsed;
                else if (!isSvg && size == 0)
                    size = 48;

                var name = Path.GetFileNameWithoutExtension(file);
                if (!index.TryGetValue(name, out var list))
                    index[name] = list = new List<IconFile>();
                list.Add(new IconFile(file, size, isSvg, normalized.Contains("/hicolor/", StringComparison.Ordinal)));
            }
        }

        return index;
    }
}
