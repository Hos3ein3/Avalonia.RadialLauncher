using System.Text.Json;

namespace RadialLauncher.Core.Services;

public sealed class SimilarGame
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int? Year { get; set; }
    public string? Genre { get; set; }
    public string? Link { get; set; }
    public string? Image { get; set; }
    public string? ShortDescription { get; set; }
    public double? Rating { get; set; }
}

public sealed class GameOffer
{
    public string Store { get; set; } = string.Empty;
    public string? Price { get; set; }
    public int DiscountPercent { get; set; }
    public string? Url { get; set; }
}

/// <summary>Everything "Read more" shows about one game (API League: search, retrieve, similar games). Kept between runs so a game is asked once.</summary>
public sealed class GameDetails
{
    public string Key { get; set; } = string.Empty;
    public int ApiId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? ShortDescription { get; set; }
    public string? ReleaseDate { get; set; }
    public string? Developer { get; set; }
    public string? Genres { get; set; }
    public string? Themes { get; set; }
    public string? Platforms { get; set; }
    public string? PlayModes { get; set; }
    public int? RatingPercent { get; set; }
    public int? RatingCount { get; set; }
    public int? PlaytimeMedianHours { get; set; }
    public string? Link { get; set; }
    public string? Image { get; set; }
    public List<GameOffer> Offers { get; set; } = new();
    public List<SimilarGame> Similar { get; set; } = new();
    public DateTime FetchedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>"Read more" details and the Store's "Similar games" lists, saved to gamedetails.json / similar.json.</summary>
public static class GameDetailsCache
{
    private static readonly object Gate = new();
    private static Dictionary<string, GameDetails> _details = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, List<SimilarGame>> _similar = new(StringComparer.OrdinalIgnoreCase);

    public static GameDetails? Get(string key) { lock (Gate) return _details.TryGetValue(key, out var d) ? d : null; }
    public static void Set(GameDetails d) { lock (Gate) _details[d.Key] = d; }

    /// <summary>Games similar to the wishlist game called <paramref name="seed"/>.</summary>
    public static List<SimilarGame>? SimilarTo(string seed) { lock (Gate) return _similar.TryGetValue(seed, out var l) ? l : null; }
    public static void SetSimilar(string seed, List<SimilarGame> list) { lock (Gate) _similar[seed] = list; }
    public static IReadOnlyList<string> Seeds() { lock (Gate) return _similar.Keys.ToList(); }

    /// <summary>The similar games of all seeds, each game once, in seed order (games in <paramref name="exclude"/> left out).</summary>
    public static List<SimilarGame> AllSimilar(IEnumerable<string>? exclude = null)
    {
        var skip = new HashSet<string>(exclude ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        lock (Gate)       // from the wishlist / library games asked about, and from every game whose Read more page was opened
            return _similar.Values.SelectMany(l => l).Concat(_details.Values.SelectMany(d => d.Similar)).Where(g => !skip.Contains(g.Name)).DistinctBy(g => g.Id).ToList();
    }

    /// <summary>The saved picture of a similar game (from SteamGridDB, else API League) in <paramref name="folder"/>, or null when it is not saved yet.</summary>
    public static string? CoverFile(string? folder, int id)
    {
        if (string.IsNullOrWhiteSpace(folder) || id == 0)
            return null;
        foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".webp" })
        {
            var f = Path.Combine(folder, $"similar-{id}{ext}");
            if (File.Exists(f))
                return f;
        }

        return null;
    }

    public static void ClearDetails() { lock (Gate) _details = new(StringComparer.OrdinalIgnoreCase); }
    public static void ClearSimilar() { lock (Gate) _similar = new(StringComparer.OrdinalIgnoreCase); }

    public static void LoadDetails(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<List<GameDetails>>(File.ReadAllText(path)) is { } l)
                lock (Gate) _details = l.Where(d => d.Key.Length > 0).ToDictionary(d => d.Key, StringComparer.OrdinalIgnoreCase);
        }
        catch { }
    }

    public static void SaveDetails(string path)
    {
        try
        {
            List<GameDetails> copy;
            lock (Gate) copy = _details.Values.ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(copy));
        }
        catch { }
    }

    public static void LoadSimilar(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, List<SimilarGame>>>(File.ReadAllText(path)) is { } d)
                lock (Gate) _similar = new Dictionary<string, List<SimilarGame>>(d, StringComparer.OrdinalIgnoreCase);
        }
        catch { }
    }

    public static void SaveSimilar(string path)
    {
        try
        {
            Dictionary<string, List<SimilarGame>> copy;
            lock (Gate) copy = new Dictionary<string, List<SimilarGame>>(_similar);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(copy));
        }
        catch { }
    }
}
