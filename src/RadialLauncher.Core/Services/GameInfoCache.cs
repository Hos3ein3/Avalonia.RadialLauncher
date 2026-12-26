using System.Text.Json;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

/// <summary>Game information kept between runs so menus can show it at once. Games are found by Steam id or, failing that, by name.</summary>
public static class GameInfoCache
{
    private static readonly object Gate = new();
    private static Dictionary<string, GameInfo> _items = new(StringComparer.OrdinalIgnoreCase);

    public static string KeyFor(string name, string? steamAppId) =>
        !string.IsNullOrWhiteSpace(steamAppId) ? "steam:" + steamAppId.Trim() : "name:" + (name ?? string.Empty).Trim().ToLowerInvariant();

    public static GameInfo? Get(MenuNode? node)
    {
        if (node is null || node.Type != MenuNodeType.App)
            return null;
        var steam = ProtonDbCache.SteamAppIdOf(node);
        lock (Gate)
        {
            if (_items.TryGetValue(KeyFor(node.Name, steam), out var byKey))
                return byKey;
            return steam is not null && _items.TryGetValue(KeyFor(node.Name, null), out var byName) ? byName : null;
        }
    }

    public static GameInfo? Get(string key)
    {
        lock (Gate)
            return _items.TryGetValue(key, out var i) ? i : null;
    }

    public static void Set(GameInfo info)
    {
        lock (Gate)
            _items[info.Key] = info;
    }

    public static void Clear()
    {
        lock (Gate)
            _items = new Dictionary<string, GameInfo>(StringComparer.OrdinalIgnoreCase);
    }

    public static int Count { get { lock (Gate) return _items.Count; } }

    public static void Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return;
            var data = JsonSerializer.Deserialize<List<GameInfo>>(File.ReadAllText(path));
            if (data is null)
                return;
            lock (Gate)
                _items = data.Where(i => !string.IsNullOrWhiteSpace(i.Key)).ToDictionary(i => i.Key, StringComparer.OrdinalIgnoreCase);
        }
        catch { }
    }

    public static void Save(string path)
    {
        try
        {
            List<GameInfo> copy;
            lock (Gate)
                copy = _items.Values.ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(copy));
        }
        catch { }
    }
}

/// <summary>The wording of a game's information on a menu.</summary>
public static class GameInfoText
{
    /// <summary>"2019 · Action, RPG" - what the game is.</summary>
    public static string Headline(GameInfo i)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(i.Released) && i.Released.Length >= 4) parts.Add(i.Released[..4]);
        if (!string.IsNullOrWhiteSpace(i.Genres)) parts.Add(i.Genres!);
        if (!string.IsNullOrWhiteSpace(i.Developers)) parts.Add(i.Developers!);
        return string.Join(" · ", parts);
    }

    public static string Played(int minutes) => minutes >= 120 ? $"{minutes / 60} h played" : minutes > 0 ? $"{minutes} min played" : "never played";

    public static string Ago(DateTime utc, DateTime? now = null)
    {
        var days = (int)((now ?? DateTime.UtcNow) - utc).TotalDays;
        return days <= 0 ? "last played today" : days == 1 ? "last played yesterday" : days < 60 ? $"last played {days} days ago" : $"last played {utc:MMM yyyy}";
    }

    /// <summary>"Metacritic 86 · rating 4.4/5 · about 25 h to beat · 12 h played · last played 3 days ago".</summary>
    public static string Detail(GameInfo i, DateTime? now = null)
    {
        var parts = new List<string>();
        if (i.Metacritic is { } m && m > 0) parts.Add($"Metacritic {m}");
        if (i.Rating is { } r && r > 0) parts.Add($"rating {r:0.0}/5");
        if (i.AveragePlaytimeHours is { } h && h > 0) parts.Add($"about {h} h to beat");
        if (i.PlayedMinutes is { } p) parts.Add(Played(p));
        if (i.LastPlayedUtc is { } l && l.Year > 2000) parts.Add(Ago(l, now));
        if (i.HasRawg) parts.Add("via RAWG.io");
        return string.Join(" · ", parts);
    }

    /// <summary>The first sentences of a description, at most <paramref name="max"/> characters, cut at the end of a sentence.</summary>
    public static string Shorten(string? text, int max = 240)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        var clean = System.Text.RegularExpressions.Regex.Replace(text.Replace('\r', ' ').Replace('\n', ' '), @"\s+", " ").Trim();
        if (clean.Length <= max)
            return clean;
        var cut = clean[..max];
        var end = Math.Max(cut.LastIndexOf(". ", StringComparison.Ordinal), Math.Max(cut.LastIndexOf("! ", StringComparison.Ordinal), cut.LastIndexOf("? ", StringComparison.Ordinal)));
        return end > max / 3 ? cut[..(end + 1)] : cut[..cut.LastIndexOf(' ')].TrimEnd(',', ';', ':') + "…";
    }
}
