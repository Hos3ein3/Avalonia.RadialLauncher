using System.IO.Compression;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.GameLibrary;

/// <summary>
/// Readers for the game launchers' own install records (no launcher API, no network). Every reader is best-effort: a missing
/// launcher simply returns nothing. Entries get stable ids so a re-scan updates them instead of duplicating them.
/// </summary>
internal static class GameScanners
{
    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static IReadOnlyList<GameLibraryEntry> Scan(string key) => key switch
    {
        "steam" => Safe(ScanSteam),
        "heroic" => Safe(ScanHeroic),
        "lutris" => Safe(ScanLutris),
        "bottles" => Safe(ScanBottles),
        "itch" => Safe(ScanItch),
        "epic" => Safe(ScanEpic),
        "gog" => Safe(ScanGog),
        "ubisoft" => Safe(ScanUbisoft),
        "ea" => Safe(() => ScanProgramFolders("ea", new[] { @"EA Games", @"Electronic Arts" })),
        "rockstar" => Safe(() => ScanProgramFolders("rockstar", new[] { @"Rockstar Games" })),
        _ => []
    };

    private static IReadOnlyList<GameLibraryEntry> Safe(Func<IEnumerable<GameLibraryEntry>> scan)
    {
        try
        {
            return scan()
                .Where(e => !string.IsNullOrWhiteSpace(e.Name) && !string.IsNullOrWhiteSpace(e.Command))
                .GroupBy(e => e.Id)
                .Select(g => g.First())
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static GameLibraryEntry Game(string source, string externalId, string name, LaunchType type, string command,
        string? arguments = null, string? workingDirectory = null, string? artwork = null) => new()
    {
        Id = $"{source}:{externalId}",
        Source = source,
        ExternalId = externalId,
        Name = name.Trim(),
        LaunchType = type,
        Command = command,
        Arguments = arguments,
        WorkingDirectory = workingDirectory,
        ArtworkPath = artwork
    };

    // ── Steam ────────────────────────────────────────────────────────────────

    public static IEnumerable<string> SteamRoots()
    {
        var roots = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            roots.AddRange(WindowsRegistryString(@"Software\Valve\Steam", "SteamPath", currentUser: true));
            roots.Add(@"C:\Program Files (x86)\Steam");
        }
        else if (OperatingSystem.IsMacOS())
        {
            roots.Add(Path.Combine(Home, "Library/Application Support/Steam"));
        }
        else
        {
            roots.Add(Path.Combine(Home, ".local/share/Steam"));
            roots.Add(Path.Combine(Home, ".steam/steam"));
            roots.Add(Path.Combine(Home, ".steam/root"));
            roots.Add(Path.Combine(Home, ".var/app/com.valvesoftware.Steam/.local/share/Steam"));
        }

        return roots.Where(Directory.Exists).Select(Path.GetFullPath).Distinct();
    }

    private static IEnumerable<GameLibraryEntry> ScanSteam()
    {
        foreach (var root in SteamRoots())
        {
            var libraries = new List<string> { root };
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libraries.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            }

            foreach (var lib in libraries.Where(Directory.Exists).Distinct())
            {
                var apps = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(apps))
                    continue;

                foreach (var manifest in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
                {
                    var text = File.ReadAllText(manifest);
                    var id = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value;
                    var name = Regex.Match(text, "\"name\"\\s+\"([^\"]+)\"").Groups[1].Value;
                    if (id.Length == 0 || name.Length == 0)
                        continue;
                    if (name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase))
                        continue;

                    yield return Game("steam", id, name, LaunchType.OpenUrl, $"steam://rungameid/{id}", artwork: SteamArtwork(root, id));
                }
            }
        }
    }

    /// <summary>
    /// Cover art Steam already has: custom images in userdata/*/config/grid (this is where the Decky "SteamGridDB" plugin
    /// writes what you pick) win over the stock images in appcache/librarycache.
    /// </summary>
    public static string? SteamArtwork(string steamRoot, string appId)
    {
        string[] exts = [".png", ".jpg", ".jpeg"];

        var userdata = Path.Combine(steamRoot, "userdata");
        if (Directory.Exists(userdata))
        {
            foreach (var user in Directory.EnumerateDirectories(userdata))
            {
                var grid = Path.Combine(user, "config", "grid");
                if (!Directory.Exists(grid))
                    continue;

                foreach (var stem in new[] { $"{appId}p", appId, $"{appId}_hero" })
                    foreach (var ext in exts)
                    {
                        var candidate = Path.Combine(grid, stem + ext);
                        if (File.Exists(candidate))
                            return candidate;
                    }
            }
        }

        var cache = Path.Combine(steamRoot, "appcache", "librarycache");
        if (Directory.Exists(cache))
        {
            foreach (var name in new[] { $"{appId}_library_600x900", $"{appId}_header", $"{appId}_icon" })
                foreach (var ext in exts)
                {
                    var candidate = Path.Combine(cache, name + ext);
                    if (File.Exists(candidate))
                        return candidate;
                }

            // Newer Steam clients keep one folder per app (with hashed sub-folders).
            var appDir = Path.Combine(cache, appId);
            if (Directory.Exists(appDir))
            {
                var files = Directory.EnumerateFiles(appDir, "*.*", SearchOption.AllDirectories)
                    .Where(f => exts.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .ToList();
                return files.FirstOrDefault(f => Path.GetFileName(f).Contains("library_600x900", StringComparison.OrdinalIgnoreCase))
                       ?? files.FirstOrDefault(f => Path.GetFileName(f).Contains("header", StringComparison.OrdinalIgnoreCase))
                       ?? files.FirstOrDefault();
            }
        }

        return null;
    }

    // ── Heroic (Epic via legendary, GOG, Amazon) ─────────────────────────────

    private static IEnumerable<GameLibraryEntry> ScanHeroic()
    {
        var configs = new List<string>
        {
            Path.Combine(Home, ".config/heroic"),
            Path.Combine(Home, ".var/app/com.heroicgameslauncher.hgl/config/heroic"),
            Path.Combine(Home, "Library/Application Support/heroic")
        };
        var appData = Environment.GetEnvironmentVariable("APPDATA");
        if (!string.IsNullOrWhiteSpace(appData))
            configs.Add(Path.Combine(appData, "heroic"));

        foreach (var cfg in configs.Where(Directory.Exists))
        {
            // Epic games installed through legendary.
            foreach (var e in HeroicInstalled(cfg, Path.Combine("legendaryConfig", "legendary", "installed.json"), "legendary", "Epic"))
                yield return e;
            // GOG.
            foreach (var e in HeroicInstalled(cfg, Path.Combine("gog_store", "installed.json"), "gog", "GOG"))
                yield return e;
            // Amazon (nile).
            foreach (var e in HeroicInstalled(cfg, Path.Combine("nile_config", "nile", "installed.json"), "nile", "Amazon"))
                yield return e;
        }
    }

    private static IEnumerable<GameLibraryEntry> HeroicInstalled(string cfg, string relative, string runner, string store)
    {
        var file = Path.Combine(cfg, relative);
        if (!File.Exists(file))
            yield break;

        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var root = doc.RootElement;

        // legendary: { "<app_name>": { title, install_path, ... } }   gog / nile: { "installed": [ { appName, install_path } ] }
        IEnumerable<(string Id, JsonElement Value)> items = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("installed", out var arr) && arr.ValueKind == JsonValueKind.Array
            ? arr.EnumerateArray().Select(v => (v.TryGetProperty("appName", out var n) ? n.GetString() ?? string.Empty : string.Empty, v))
            : root.ValueKind == JsonValueKind.Object
                ? root.EnumerateObject().Select(p => (p.Name, p.Value))
                : [];

        var titles = HeroicTitles(cfg, runner);
        foreach (var (id, value) in items)
        {
            if (id.Length == 0 || value.ValueKind != JsonValueKind.Object)
                continue;

            var title = value.TryGetProperty("title", out var t) ? t.GetString() : null;
            title ??= titles.GetValueOrDefault(id);
            title ??= value.TryGetProperty("install_path", out var ip) ? Path.GetFileName((ip.GetString() ?? string.Empty).TrimEnd('/', '\\')) : null;
            if (string.IsNullOrWhiteSpace(title))
                continue;

            var entry = Game("heroic", $"{runner}-{id}", title, LaunchType.OpenUrl, $"heroic://launch/{runner}/{id}");
            entry.ArtworkPath = null;
            yield return entry;
        }
    }

    private static Dictionary<string, string> HeroicTitles(string cfg, string runner)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var cache = runner switch
        {
            "legendary" => "legendary_library.json",
            "gog" => "gog_library.json",
            _ => "nile_library.json"
        };
        var file = Path.Combine(cfg, "store_cache", cache);
        if (!File.Exists(file))
            return map;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (!doc.RootElement.TryGetProperty("library", out var lib) || lib.ValueKind != JsonValueKind.Array)
                return map;
            foreach (var g in lib.EnumerateArray())
            {
                var id = g.TryGetProperty("app_name", out var a) ? a.GetString() : null;
                var title = g.TryGetProperty("title", out var t) ? t.GetString() : null;
                if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(title))
                    map[id] = title;
            }
        }
        catch
        {
            // titles are optional
        }

        return map;
    }

    // ── Lutris ───────────────────────────────────────────────────────────────

    private static IEnumerable<GameLibraryEntry> ScanLutris()
    {
        var dirs = new[]
        {
            Path.Combine(Home, ".config/lutris/games"),
            Path.Combine(Home, ".var/app/net.lutris.Lutris/config/lutris/games")
        };

        foreach (var dir in dirs.Where(Directory.Exists))
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.yml"))
            {
                // File name is "<slug>-<timestamp>.yml"; the slug is what lutris:rungame/<slug> expects.
                var stem = Path.GetFileNameWithoutExtension(file);
                var m = Regex.Match(stem, @"^(.*)-\d+$");
                var slug = m.Success ? m.Groups[1].Value : stem;
                var name = Regex.Match(File.ReadAllText(file), @"^name:\s*(.+)$", RegexOptions.Multiline).Groups[1].Value.Trim().Trim('"', '\'');
                if (name.Length == 0)
                    name = string.Join(' ', slug.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));

                yield return Game("lutris", stem, name, LaunchType.OpenUrl, $"lutris:rungame/{slug}");
            }
        }
    }

    // ── Bottles ──────────────────────────────────────────────────────────────

    private static IEnumerable<GameLibraryEntry> ScanBottles()
    {
        var roots = new[]
        {
            Path.Combine(Home, ".local/share/bottles/bottles"),
            Path.Combine(Home, ".var/app/com.usebottles.bottles/data/bottles/bottles")
        };

        foreach (var root in roots.Where(Directory.Exists))
        {
            foreach (var bottleDir in Directory.EnumerateDirectories(root))
            {
                var yml = Path.Combine(bottleDir, "bottle.yml");
                if (!File.Exists(yml))
                    continue;

                var lines = File.ReadAllLines(yml);
                var bottleName = lines.Select(l => Regex.Match(l, @"^Name:\s*(.+)$")).FirstOrDefault(m => m.Success)?.Groups[1].Value.Trim().Trim('"', '\'')
                                 ?? Path.GetFileName(bottleDir);

                // "External_Programs:" block: each program has "name:" and "path:" lines.
                var inBlock = false;
                string? name = null;
                foreach (var line in lines)
                {
                    if (Regex.IsMatch(line, @"^External_Programs:"))
                    {
                        inBlock = true;
                        continue;
                    }
                    if (inBlock && Regex.IsMatch(line, @"^\S"))
                        inBlock = false;
                    if (!inBlock)
                        continue;

                    var n = Regex.Match(line, @"^\s+name:\s*(.+)$");
                    if (n.Success)
                    {
                        name = n.Groups[1].Value.Trim().Trim('"', '\'');
                        yield return Game("bottles", $"{bottleName}-{name}", name, LaunchType.ShellCommand,
                            "bottles-cli", $"run -p \"{name}\" -b \"{bottleName}\"");
                    }
                }
            }
        }
    }

    // ── itch.io ──────────────────────────────────────────────────────────────

    private static IEnumerable<GameLibraryEntry> ScanItch()
    {
        var roots = new List<string>
        {
            Path.Combine(Home, ".config/itch/apps"),
            Path.Combine(Home, "Library/Application Support/itch/apps"),
            Path.Combine(Home, ".var/app/io.itch.itch/config/itch/apps")
        };
        var appData = Environment.GetEnvironmentVariable("APPDATA");
        if (!string.IsNullOrWhiteSpace(appData))
            roots.Add(Path.Combine(appData, "itch", "apps"));

        foreach (var root in roots.Where(Directory.Exists))
        {
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                var title = Path.GetFileName(dir);
                var receipt = Path.Combine(dir, ".itch", "receipt.json.gz");
                if (File.Exists(receipt))
                {
                    try
                    {
                        using var gz = new GZipStream(File.OpenRead(receipt), CompressionMode.Decompress);
                        using var doc = JsonDocument.Parse(gz);
                        if (doc.RootElement.TryGetProperty("game", out var g) && g.TryGetProperty("title", out var t) && !string.IsNullOrWhiteSpace(t.GetString()))
                            title = t.GetString()!;
                    }
                    catch
                    {
                        // keep the folder name
                    }
                }

                var exe = GuessExecutable(dir);
                if (exe is not null)
                    yield return Game("itch", Path.GetFileName(dir), title, LaunchType.Executable, exe, workingDirectory: dir);
            }
        }
    }

    // ── Windows-only launchers ───────────────────────────────────────────────

    private static IEnumerable<GameLibraryEntry> ScanEpic()
    {
        if (!OperatingSystem.IsWindows())
            yield break;

        var manifests = Path.Combine(Environment.GetEnvironmentVariable("ProgramData") ?? @"C:\ProgramData", "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(manifests))
            yield break;

        foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var r = doc.RootElement;
            string? Str(string n) => r.TryGetProperty(n, out var v) ? v.GetString() : null;

            var name = Str("DisplayName");
            var app = Str("AppName");
            var ns = Str("CatalogNamespace");
            var item = Str("CatalogItemId");
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(app))
                continue;

            var url = !string.IsNullOrWhiteSpace(ns) && !string.IsNullOrWhiteSpace(item)
                ? $"com.epicgames.launcher://apps/{ns}%3A{item}%3A{app}?action=launch&silent=true"
                : $"com.epicgames.launcher://apps/{app}?action=launch&silent=true";
            yield return Game("epic", app, name, LaunchType.OpenUrl, url);
        }
    }

    private static IEnumerable<GameLibraryEntry> ScanGog()
    {
        if (!OperatingSystem.IsWindows())
            yield break;

        foreach (var e in GogRegistry())
            yield return e;
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<GameLibraryEntry> GogRegistry()
    {
        using var games = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games") ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\GOG.com\Games");
        if (games is null)
            yield break;

        foreach (var id in games.GetSubKeyNames())
        {
            using var k = games.OpenSubKey(id);
            var name = k?.GetValue("gameName") as string;
            var exe = k?.GetValue("exe") as string;
            var path = k?.GetValue("path") as string;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(exe))
                continue;

            yield return Game("gog", id, name, LaunchType.Executable, exe, workingDirectory: path);
        }
    }

    private static IEnumerable<GameLibraryEntry> ScanUbisoft()
    {
        if (!OperatingSystem.IsWindows())
            yield break;

        foreach (var e in UbisoftRegistry())
            yield return e;
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<GameLibraryEntry> UbisoftRegistry()
    {
        using var installs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs") ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Ubisoft\Launcher\Installs");
        if (installs is null)
            yield break;

        foreach (var id in installs.GetSubKeyNames())
        {
            using var k = installs.OpenSubKey(id);
            var dir = (k?.GetValue("InstallDir") as string)?.TrimEnd('/', '\\');
            if (string.IsNullOrWhiteSpace(dir))
                continue;

            var name = Path.GetFileName(dir);
            yield return Game("ubisoft", id, name, LaunchType.OpenUrl, $"uplay://launch/{id}/0");
        }
    }

    /// <summary>EA app and Rockstar install games into plain folders; take each sub-folder's main executable.</summary>
    private static IEnumerable<GameLibraryEntry> ScanProgramFolders(string source, string[] folderNames)
    {
        if (!OperatingSystem.IsWindows())
            yield break;

        var bases = new[]
        {
            Environment.GetEnvironmentVariable("ProgramFiles"),
            Environment.GetEnvironmentVariable("ProgramFiles(x86)")
        };

        foreach (var b in bases.Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            foreach (var folder in folderNames)
            {
                var root = Path.Combine(b!, folder);
                if (!Directory.Exists(root))
                    continue;

                foreach (var dir in Directory.EnumerateDirectories(root))
                {
                    var name = Path.GetFileName(dir);
                    if (name.Contains("Launcher", StringComparison.OrdinalIgnoreCase) || name.Equals("EA Desktop", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var exe = GuessExecutable(dir);
                    if (exe is not null)
                        yield return Game(source, name, name, LaunchType.Executable, exe, workingDirectory: dir);
                }
            }
        }
    }

    // ── helpers ──────────────────────────────────────────────────────────────

    /// <summary>The most likely game executable in a folder: the biggest .exe (Windows) or executable file (Linux/macOS), skipping installers.</summary>
    private static string? GuessExecutable(string dir)
    {
        string[] skip = ["unins", "setup", "redist", "crash", "vcredist", "dxsetup", "dotnet", "updater", "uninstall"];
        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(dir, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true });
        }
        catch
        {
            return null;
        }

        var candidates = files.Where(f =>
        {
            var name = Path.GetFileName(f);
            if (skip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase)))
                return false;
            var ext = Path.GetExtension(f).ToLowerInvariant();
            if (OperatingSystem.IsWindows())
                return ext == ".exe";
            if (ext is ".sh" or ".appimage" or ".x86_64" or ".x86")
                return true;
            try
            {
                return ext.Length == 0 && (File.GetUnixFileMode(f) & UnixFileMode.UserExecute) != 0;
            }
            catch
            {
                return false;
            }
        });

        return candidates.OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
    }

    [SupportedOSPlatform("windows")]
    private static IEnumerable<string> WindowsRegistryStringCore(string subKey, string value, bool currentUser)
    {
        using var key = (currentUser ? Registry.CurrentUser : Registry.LocalMachine).OpenSubKey(subKey);
        if (key?.GetValue(value) is string s && !string.IsNullOrWhiteSpace(s))
            yield return s.Replace('/', '\\');
    }

    private static IEnumerable<string> WindowsRegistryString(string subKey, string value, bool currentUser) =>
        OperatingSystem.IsWindows() ? WindowsRegistryStringCore(subKey, value, currentUser) : [];
}
