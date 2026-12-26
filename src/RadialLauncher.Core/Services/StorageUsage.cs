namespace RadialLauncher.Core.Services;

/// <summary>One kind of saved data the app keeps in its data folder.</summary>
public sealed record StorageCategory(string Key, string Title, string Description, string[] Paths, bool Clearable, string Warning = "");

/// <summary>What one category takes on disk.</summary>
public sealed record StorageEntry(StorageCategory Category, long Bytes, int Files);

/// <summary>
/// Scans the app's data folder and clears one kind of saved data at a time. Your menus and settings (menu.json), profiles, sounds are
/// listed but never cleared here. Pure file work, no UI.
/// </summary>
public static class StorageUsage
{
    public static readonly IReadOnlyList<StorageCategory> Categories = new[]
    {
        new StorageCategory("logs", "Logs and crash reports", "Diagnostic log files and crash reports.", new[] { "logs" }, true),
        new StorageCategory("icons", "App icon cache", "Icons read from your installed apps; they are rebuilt when needed.", new[] { "icon-cache" }, true),
        new StorageCategory("covers", "Game covers", "Cover pictures of your games and of the Store.", new[] { "game-art", "store-art" }, true),
        new StorageCategory("siteicons", "Store site icons", "The little logos of shops and sites in the Store.", new[] { "site-icons" }, true),
        new StorageCategory("picked", "Cover art and logos you picked", "Pictures you chose in the item menu (SteamGridDB or your own).", new[] { "artwork" }, true,
            "The pictures you picked by hand are deleted; the items go back to their default pictures."),
        new StorageCategory("gameinfo", "Game information", "Descriptions, genres and ratings (RAWG, Steam) and the Read more pages (API League).", new[] { "gameinfo.json", "gamedetails.json" }, true,
            "It is downloaded again later, which uses your RAWG quota."),
        new StorageCategory("protondb", "ProtonDB ratings", "The Linux compatibility ratings shown on game tiles.", new[] { "protondb.json" }, true),
        new StorageCategory("store", "Store prices and lists", "Prices, wishlist and lists from gg.deals and Steam, and the similar games.", new[] { "store.json", "similar.json" }, true),
        new StorageCategory("browser", "Built-in browser data", "Cookies, site data, cache and the history of the built-in browser.", new[] { "browser-profile", "browser-engine", "browser-history.json" }, true,
            "You will be signed out of the websites you used in the built-in browser."),
        new StorageCategory("recent", "Recently used list", "The list shown in the Recent category.", new[] { "recent.json", "just-updated.txt" }, true),
        new StorageCategory("kept", "Settings, profiles and sounds", "Your menus and settings (menu.json), user profiles and sounds. Kept: it is not cleared here.", new[] { "menu.json", "users", "sounds" }, false),
    };

    public static StorageCategory? Find(string key) => Categories.FirstOrDefault(c => c.Key == key);

    private static (long Bytes, int Files) SizeOf(string path)
    {
        long bytes = 0;
        var files = 0;
        try
        {
            if (File.Exists(path))
                return (new FileInfo(path).Length, 1);
            if (!Directory.Exists(path))
                return (0, 0);
            foreach (var f in Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                try { bytes += new FileInfo(f).Length; files++; } catch { }
            }
        }
        catch { }
        return (bytes, files);
    }

    public static IReadOnlyList<StorageEntry> Scan(string appDataDir)
    {
        var list = new List<StorageEntry>();
        foreach (var c in Categories)
        {
            long bytes = 0;
            var files = 0;
            foreach (var p in c.Paths)
            {
                var s = SizeOf(Path.Combine(appDataDir, p));
                bytes += s.Bytes;
                files += s.Files;
            }
            list.Add(new StorageEntry(c, bytes, files));
        }
        return list;
    }

    /// <summary>Deletes the files of one category (folders are emptied and kept). Returns what was freed; files in use are skipped.</summary>
    public static (int Files, long Bytes) Clear(string appDataDir, string key)
    {
        var c = Find(key);
        if (c is null || !c.Clearable)
            return (0, 0);
        var files = 0;
        long bytes = 0;
        foreach (var p in c.Paths)
        {
            var path = Path.Combine(appDataDir, p);
            try
            {
                if (File.Exists(path))
                {
                    var len = new FileInfo(path).Length;
                    File.Delete(path);
                    files++;
                    bytes += len;
                }
                else if (Directory.Exists(path))
                {
                    foreach (var f in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).ToList())
                    {
                        try
                        {
                            var len = new FileInfo(f).Length;
                            File.Delete(f);
                            files++;
                            bytes += len;
                        }
                        catch { }
                    }
                    foreach (var d in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length).ToList())
                    {
                        try { Directory.Delete(d); } catch { }
                    }
                }
            }
            catch { }
        }
        return (files, bytes);
    }

    public static string FormatSize(long bytes) =>
        bytes < 1024 ? $"{bytes} B"
        : bytes < 1024 * 1024 ? $"{bytes / 1024.0:0.#} KB"
        : bytes < 1024L * 1024 * 1024 ? $"{bytes / 1048576.0:0.#} MB"
        : $"{bytes / 1073741824.0:0.##} GB";
}
