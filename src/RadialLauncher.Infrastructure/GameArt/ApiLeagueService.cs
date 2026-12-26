using System.Globalization;
using System.Text.Json;
using RadialLauncher.Core.Services;

namespace RadialLauncher.Infrastructure.GameArt;

/// <summary>
/// API League (apileague.com) game APIs, one key for all three: Search Games (3 tokens), Retrieve Game (2) and Find Similar Games (2).
/// Only the game's name or API League id is sent. Results are cached by <see cref="GameDetailsCache"/> so a game is asked about once.
/// </summary>
public sealed class ApiLeagueService
{
    private const string Base = "https://api.apileague.com/";
    private readonly HttpClient _http;

    /// <summary>Why the last request failed ("quota used up", "invalid key" ...), or null.</summary>
    public string? LastError { get; private set; }

    public ApiLeagueService(IHttpClientFactory? factory = null) => _http = RadialLauncher.Infrastructure.Http.HttpFactory.Create(factory, TimeSpan.FromSeconds(20));

    private async Task<JsonDocument?> GetAsync(string apiKey, string path, CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, Base + path);
            req.Headers.TryAddWithoutValidation("x-api-key", apiKey);
            using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
            {
                LastError = (int)res.StatusCode switch
                {
                    401 or 403 => "API League did not accept the key.",
                    402 or 429 => "The API League quota for today is used up.",
                    _ => $"API League answered {(int)res.StatusCode}."
                };
                return null;
            }

            LastError = null;
            return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            LastError = "API League could not be reached.";
            return null;
        }
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()) ? v.GetString() : null;

    private static int? Int(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

    private static string? Names(JsonElement e, string array, int take = 6)
    {
        if (!e.TryGetProperty(array, out var list) || list.ValueKind != JsonValueKind.Array)
            return null;
        var names = list.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : Str(x, "name")).Where(n => !string.IsNullOrWhiteSpace(n)).Take(take).ToList();
        return names.Count == 0 ? null : string.Join(", ", names);
    }

    public static SimilarGame ParseGame(JsonElement g)
    {
        double? rating = g.TryGetProperty("rating", out var r) && r.ValueKind == JsonValueKind.Object && r.TryGetProperty("mean", out var m) && m.ValueKind == JsonValueKind.Number ? m.GetDouble() : null;
        return new SimilarGame
        {
            Id = Int(g, "id") ?? 0,
            Name = Str(g, "name") ?? string.Empty,
            Year = Int(g, "year"),
            Genre = Str(g, "genre"),
            Link = Str(g, "link"),
            Image = Str(g, "image"),
            ShortDescription = Str(g, "short_description"),
            Rating = rating
        };
    }

    /// <summary>The best match for a name: an exact (case-insensitive) name, else the first result. Null when nothing was found.</summary>
    public static SimilarGame? BestMatch(IEnumerable<SimilarGame> results, string name)
    {
        var list = results.Where(r => r.Id != 0).ToList();
        return list.FirstOrDefault(r => string.Equals(r.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) ?? list.FirstOrDefault();
    }

    public async Task<List<SimilarGame>> SearchAsync(string apiKey, string query, int limit = 5, CancellationToken ct = default)
    {
        using var doc = await GetAsync(apiKey, $"search-games?query={Uri.EscapeDataString(query)}&limit={limit}&number={limit}", ct).ConfigureAwait(false);
        if (doc is null || !doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            return new List<SimilarGame>();
        return results.EnumerateArray().Select(ParseGame).ToList();
    }

    public async Task<List<SimilarGame>> SimilarAsync(string apiKey, int id, int limit = 10, CancellationToken ct = default)
    {
        using var doc = await GetAsync(apiKey, $"list-similar-games?id={id}&limit={limit}", ct).ConfigureAwait(false);
        if (doc is null || !doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            return new List<SimilarGame>();
        return results.EnumerateArray().Select(ParseGame).Where(g => g.Name.Length > 0).ToList();
    }

    public static GameDetails ParseDetails(JsonElement root, string key)
    {
        var d = new GameDetails
        {
            Key = key,
            ApiId = Int(root, "id") ?? 0,
            Name = Str(root, "name") ?? string.Empty,
            Description = Str(root, "description"),
            ShortDescription = Str(root, "short_description"),
            ReleaseDate = Str(root, "release_date"),
            Developer = Str(root, "developer"),
            Genres = Names(root, "genres"),
            Themes = Names(root, "themes"),
            Platforms = Names(root, "platforms", 8),
            PlayModes = Names(root, "play_modes"),
            Link = Str(root, "link"),
            Image = Str(root, "image"),
        };
        if (root.TryGetProperty("rating", out var r) && r.ValueKind == JsonValueKind.Object)
        {
            if (r.TryGetProperty("mean", out var m) && m.ValueKind == JsonValueKind.Number)
                d.RatingPercent = (int)Math.Round(m.GetDouble() * 100);
            d.RatingCount = Int(r, "count");
        }

        if (root.TryGetProperty("playtime", out var p) && p.ValueKind == JsonValueKind.Object)
            d.PlaytimeMedianHours = Int(p, "median");
        if (root.TryGetProperty("offers", out var offers) && offers.ValueKind == JsonValueKind.Array)
            foreach (var o in offers.EnumerateArray().Take(8))
            {
                string? price = null;
                var discount = 0;
                if (o.TryGetProperty("price", out var pr) && pr.ValueKind == JsonValueKind.Object)
                {
                    if (pr.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Number)
                        price = v.GetDecimal().ToString("0.00", CultureInfo.InvariantCulture) + " " + (Str(pr, "currency") ?? "");
                    discount = Int(pr, "discount_percent") ?? 0;
                }

                d.Offers.Add(new GameOffer { Store = Str(o, "store_name") ?? "", Price = price?.Trim(), DiscountPercent = discount, Url = Str(o, "url") });
            }

        return d;
    }

    public async Task<GameDetails?> RetrieveAsync(string apiKey, int id, string key, CancellationToken ct = default)
    {
        using var doc = await GetAsync(apiKey, $"retrieve-game?id={id}", ct).ConfigureAwait(false);
        return doc is null ? null : ParseDetails(doc.RootElement, key);
    }

    /// <summary>Search → retrieve → similar games for one game, kept in the cache (up to 7 tokens, once per game).</summary>
    public async Task<GameDetails?> DetailsForAsync(string apiKey, string name, string key, bool force = false, CancellationToken ct = default)
    {
        if (!force && GameDetailsCache.Get(key) is { } cached && cached.ApiId != 0)
            return cached;
        var found = BestMatch(await SearchAsync(apiKey, name, 5, ct).ConfigureAwait(false), name);
        if (found is null)
            return null;
        var details = await RetrieveAsync(apiKey, found.Id, key, ct).ConfigureAwait(false);
        if (details is null)
            return null;
        details.Similar = await SimilarAsync(apiKey, found.Id, 10, ct).ConfigureAwait(false);
        GameDetailsCache.Set(details);
        return details;
    }

    /// <summary>The Store's "Similar games" for one wishlist game (4–5 tokens).</summary>
    public async Task<bool> FillSimilarAsync(string apiKey, string seedName, CancellationToken ct = default)
    {
        var found = BestMatch(await SearchAsync(apiKey, seedName, 5, ct).ConfigureAwait(false), seedName);
        if (found is null)
            return false;
        var list = await SimilarAsync(apiKey, found.Id, 6, ct).ConfigureAwait(false);
        if (list.Count == 0)
            return false;
        GameDetailsCache.SetSimilar(seedName, list);
        return true;
    }
}
