using System.Net.Http.Headers;
using System.Text.Json;

namespace RadialLauncher.Infrastructure.GameArt;

public enum SgdbKind { Cover, Hero, Logo, Icon }

public sealed record SgdbGame(int Id, string Name);

public sealed record SgdbAsset(int Id, string Url, string ThumbUrl, int Width, int Height, string? Style);

/// <summary>SteamGridDB (steamgriddb.com) API v2: find a game, list its covers / heroes / logos / icons, download one. Only the game name or Steam id is sent.</summary>
public sealed class SteamGridDbClient
{
    private const string BaseUrl = "https://www.steamgriddb.com/api/v2";
    private readonly HttpClient _http;

    public SteamGridDbClient(IHttpClientFactory? factory = null) => _http = RadialLauncher.Infrastructure.Http.HttpFactory.Create(factory, TimeSpan.FromSeconds(20));

    private async Task<JsonDocument?> GetAsync(string route, string apiKey, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, BaseUrl + route);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
            return null;
        return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<SgdbGame>> SearchAsync(string apiKey, string term, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(term))
            return [];
        using var doc = await GetAsync("/search/autocomplete/" + Uri.EscapeDataString(term.Trim()), apiKey, ct).ConfigureAwait(false);
        var list = new List<SgdbGame>();
        if (doc is not null && doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            foreach (var g in data.EnumerateArray().Take(12))
                if (g.TryGetProperty("id", out var id) && g.TryGetProperty("name", out var name))
                    list.Add(new SgdbGame(id.GetInt32(), name.GetString() ?? string.Empty));
        return list;
    }

    /// <summary>The SteamGridDB game for a Steam app id (exact), or null.</summary>
    public async Task<SgdbGame?> BySteamIdAsync(string apiKey, string steamAppId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(steamAppId))
            return null;
        using var doc = await GetAsync("/games/steam/" + Uri.EscapeDataString(steamAppId.Trim()), apiKey, ct).ConfigureAwait(false);
        if (doc is not null && doc.RootElement.TryGetProperty("data", out var g) && g.ValueKind == JsonValueKind.Object && g.TryGetProperty("id", out var id))
            return new SgdbGame(id.GetInt32(), g.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty);
        return null;
    }

    /// <summary>One page (up to 50) of pictures, <paramref name="page"/> counting from 0.</summary>
    public async Task<IReadOnlyList<SgdbAsset>> AssetsAsync(string apiKey, int gameId, SgdbKind kind, int max = 50, CancellationToken ct = default, int page = 0)
    {
        var route = kind switch
        {
            SgdbKind.Cover => $"/grids/game/{gameId}?dimensions=600x900,342x482&mimes=image/png,image/jpeg&types=static",
            SgdbKind.Hero => $"/heroes/game/{gameId}?mimes=image/png,image/jpeg&types=static",
            SgdbKind.Logo => $"/logos/game/{gameId}?mimes=image/png&types=static",
            _ => $"/icons/game/{gameId}?mimes=image/png&types=static"
        };
        if (page > 0)
            route += "&page=" + page;
        using var doc = await GetAsync(route, apiKey, ct).ConfigureAwait(false);
        var list = new List<SgdbAsset>();
        if (doc is not null && doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array)
            foreach (var a in data.EnumerateArray().Take(max))
            {
                if (!a.TryGetProperty("url", out var url) || url.GetString() is not { Length: > 0 } u)
                    continue;
                var thumb = a.TryGetProperty("thumb", out var t) ? t.GetString() ?? u : u;
                list.Add(new SgdbAsset(a.TryGetProperty("id", out var id) ? id.GetInt32() : 0, u, thumb,
                    a.TryGetProperty("width", out var w) ? w.GetInt32() : 0, a.TryGetProperty("height", out var h) ? h.GetInt32() : 0,
                    a.TryGetProperty("style", out var st) ? st.GetString() : null));
            }
        return list;
    }

    public async Task<byte[]> DownloadAsync(string url, CancellationToken ct = default) =>
        await _http.GetByteArrayAsync(url, ct).ConfigureAwait(false);

    /// <summary>Downloads a picture into <paramref name="folder"/> as <paramref name="baseName"/>.png / .jpg and returns the file path.</summary>
    public async Task<string> SaveAsync(string url, string folder, string baseName, CancellationToken ct = default)
    {
        Directory.CreateDirectory(folder);
        var ext = Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant();
        if (ext is not (".png" or ".jpg" or ".jpeg" or ".webp"))
            ext = ".png";
        foreach (var old in Directory.EnumerateFiles(folder, baseName + ".*"))
            try { File.Delete(old); } catch { }
        var file = Path.Combine(folder, baseName + ext);
        await File.WriteAllBytesAsync(file, await DownloadAsync(url, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        return file;
    }
}
