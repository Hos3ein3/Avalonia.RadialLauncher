using System.Text.Json;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.Infrastructure.GameArt;

public sealed record GameRef(string Name, string? SteamAppId);

/// <summary>
/// Collects game information. RAWG (api.rawg.io, needs a free key) gives release date, genres, ratings, Metacritic and the average playtime;
/// the Steam Web API (needs a key and your SteamID64, profile "Game details" public) gives your time played and last played.
/// Only game names / Steam ids are sent. Epic, GOG and the other launchers offer no public API for this.
/// </summary>
public sealed class GameInfoService
{
    private readonly HttpClient _http;

    public GameInfoService(IHttpClientFactory? factory = null) => _http = RadialLauncher.Infrastructure.Http.HttpFactory.Create(factory, TimeSpan.FromSeconds(20));

    private async Task<JsonDocument?> GetAsync(string url, CancellationToken ct)
    {
        try
        {
            using var res = await _http.GetAsync(url, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                return null;
            return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    private static string? Join(JsonElement root, string array, int take = 3)
    {
        if (!root.TryGetProperty(array, out var list) || list.ValueKind != JsonValueKind.Array)
            return null;
        var names = list.EnumerateArray().Take(take).Select(e => e.TryGetProperty("name", out var n) ? n.GetString() : null).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        return names.Count == 0 ? null : string.Join(", ", names);
    }

    /// <summary>RAWG: search by name, then read the game's details. Null when nothing matches.</summary>
    public async Task<GameInfo?> RawgAsync(string apiKey, string name, string key, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(name))
            return null;
        using var search = await GetAsync($"https://api.rawg.io/api/games?key={Uri.EscapeDataString(apiKey)}&search={Uri.EscapeDataString(name)}&search_precise=true&page_size=1", ct).ConfigureAwait(false);
        if (search is null || !search.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array || results.GetArrayLength() == 0)
            return null;
        var first = results[0];
        if (!first.TryGetProperty("id", out var idEl))
            return null;
        var id = idEl.GetInt32();
        var info = new GameInfo
        {
            Key = key,
            RawgId = id,
            Released = first.TryGetProperty("released", out var rel) && rel.ValueKind == JsonValueKind.String ? rel.GetString() : null,
            Rating = first.TryGetProperty("rating", out var rt) && rt.ValueKind == JsonValueKind.Number ? rt.GetDouble() : null,
            Metacritic = first.TryGetProperty("metacritic", out var mc) && mc.ValueKind == JsonValueKind.Number ? mc.GetInt32() : null,
            AveragePlaytimeHours = first.TryGetProperty("playtime", out var pt) && pt.ValueKind == JsonValueKind.Number ? pt.GetInt32() : null,
            Genres = Join(first, "genres"),
            Esrb = first.TryGetProperty("esrb_rating", out var es) && es.ValueKind == JsonValueKind.Object && es.TryGetProperty("name", out var en) ? en.GetString() : null
        };

        using var details = await GetAsync($"https://api.rawg.io/api/games/{id}?key={Uri.EscapeDataString(apiKey)}", ct).ConfigureAwait(false);
        if (details is not null)
        {
            info.Developers = Join(details.RootElement, "developers", 2);
            info.Website = details.RootElement.TryGetProperty("website", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null;
            info.Genres ??= Join(details.RootElement, "genres");
            info.Summary = GameInfoText.Shorten(details.RootElement.TryGetProperty("description_raw", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null);
        }

        return info;
    }

    /// <summary>RAWG details only (one request): developer, website and the short summary of a game that is already known.</summary>
    public async Task FillDetailsAsync(string apiKey, GameInfo info, CancellationToken ct = default)
    {
        if (info.RawgId is not { } id || string.IsNullOrWhiteSpace(apiKey))
            return;
        using var details = await GetAsync($"https://api.rawg.io/api/games/{id}?key={Uri.EscapeDataString(apiKey)}", ct).ConfigureAwait(false);
        if (details is null)
            return;
        info.Developers ??= Join(details.RootElement, "developers", 2);
        info.Summary = GameInfoText.Shorten(details.RootElement.TryGetProperty("description_raw", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null);
    }

    /// <summary>Steam Web API: every game of the account with the minutes played and the time of the last play.</summary>
    public async Task<Dictionary<string, (int Minutes, DateTime? LastPlayed)>> SteamOwnedAsync(string apiKey, string steamId64, CancellationToken ct = default)
    {
        var result = new Dictionary<string, (int, DateTime?)>();
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(steamId64))
            return result;
        using var doc = await GetAsync($"https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/?key={Uri.EscapeDataString(apiKey)}&steamid={Uri.EscapeDataString(steamId64.Trim())}&include_appinfo=true&include_played_free_games=true&format=json", ct).ConfigureAwait(false);
        if (doc is not null && doc.RootElement.TryGetProperty("response", out var resp) && resp.TryGetProperty("games", out var games) && games.ValueKind == JsonValueKind.Array)
            foreach (var g in games.EnumerateArray())
            {
                if (!g.TryGetProperty("appid", out var app))
                    continue;
                var minutes = g.TryGetProperty("playtime_forever", out var pf) ? pf.GetInt32() : 0;
                DateTime? last = g.TryGetProperty("rtime_last_played", out var rl) && rl.GetInt64() > 0 ? DateTimeOffset.FromUnixTimeSeconds(rl.GetInt64()).UtcDateTime : null;
                result[app.GetInt32().ToString()] = (minutes, last);
            }
        return result;
    }

    /// <summary>Fills the cache for the games: RAWG facts for the ones without them, Steam play time for all Steam games. Returns how many games got information.</summary>
    public async Task<int> FetchAsync(IEnumerable<GameRef> games, string rawgKey, string steamKey, string steamId64, IProgress<string>? progress = null, CancellationToken ct = default, bool force = false)
    {
        var list = games.Where(g => !string.IsNullOrWhiteSpace(g.Name)).DistinctBy(g => GameInfoCache.KeyFor(g.Name, g.SteamAppId)).ToList();
        var owned = await SteamOwnedAsync(steamKey, steamId64, ct).ConfigureAwait(false);
        var touched = 0;
        var done = 0;
        using var gate = new SemaphoreSlim(3);
        await Task.WhenAll(list.Select(async g =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var key = GameInfoCache.KeyFor(g.Name, g.SteamAppId);
                var info = GameInfoCache.Get(key);
                // RAWG is asked once per game (and again only on request / after a month for games it did not know): it allows 20 000 requests a month
                var askRawg = force || info is null || (!info.HasRawg && (info.RawgCheckedUtc is null || info.RawgCheckedUtc < DateTime.UtcNow.AddDays(-30)));
                if (askRawg && !string.IsNullOrWhiteSpace(rawgKey))
                {
                    var fresh = await RawgAsync(rawgKey, g.Name, key, ct).ConfigureAwait(false);
                    if (fresh is not null)
                    {
                        fresh.PlayedMinutes = info?.PlayedMinutes;
                        fresh.LastPlayedUtc = info?.LastPlayedUtc;
                        info = fresh;
                    }
                    else
                        info ??= new GameInfo { Key = key };
                    info.RawgCheckedUtc = DateTime.UtcNow;
                }
                // a game fetched before summaries existed: one request for its description
                if (info is { HasRawg: true, Summary: null } && !string.IsNullOrWhiteSpace(rawgKey))
                    await FillDetailsAsync(rawgKey, info, ct).ConfigureAwait(false);
                if (g.SteamAppId is not null && owned.TryGetValue(g.SteamAppId, out var own))
                {
                    info ??= new GameInfo { Key = key };
                    info.PlayedMinutes = own.Minutes;
                    info.LastPlayedUtc = own.LastPlayed;
                }

                if (info is not null)
                {
                    info.FetchedUtc = DateTime.UtcNow;
                    GameInfoCache.Set(info);
                    Interlocked.Increment(ref touched);
                }
            }
            finally
            {
                progress?.Report($"Game information: {Interlocked.Increment(ref done)}/{list.Count}");
                gate.Release();
            }
        })).ConfigureAwait(false);
        return touched;
    }
}
