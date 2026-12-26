using System.Text.Json;
using RadialLauncher.Core.Services;

namespace RadialLauncher.Infrastructure.GameArt;

/// <summary>Asks protondb.com how well a Steam game runs on Linux (platinum, gold ...). Only the Steam app id is sent; ratings are kept in <see cref="ProtonDbCache"/>.</summary>
public sealed class ProtonDbService
{
    private readonly HttpClient _http;

    public ProtonDbService(IHttpClientFactory? factory = null) => _http = RadialLauncher.Infrastructure.Http.HttpFactory.Create(factory, TimeSpan.FromSeconds(15));

    public async Task<string?> TierAsync(string steamAppId, CancellationToken ct = default)
    {
        try
        {
            using var res = await _http.GetAsync($"https://www.protondb.com/api/v1/reports/summaries/{Uri.EscapeDataString(steamAppId)}.json", ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                return null;
            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
            return doc.RootElement.TryGetProperty("tier", out var t) ? t.GetString() : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Looks up every id (a few at a time), stores the answers in the cache and returns how many got a rating.</summary>
    public async Task<int> FetchAsync(IEnumerable<string> steamAppIds, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var ids = steamAppIds.Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
        var found = 0;
        using var gate = new SemaphoreSlim(4);
        var done = 0;
        await Task.WhenAll(ids.Select(async id =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var tier = await TierAsync(id, ct).ConfigureAwait(false);
                if (tier is not null)
                {
                    ProtonDbCache.Set(id, tier);
                    Interlocked.Increment(ref found);
                }
            }
            finally
            {
                progress?.Report($"ProtonDB: {Interlocked.Increment(ref done)}/{ids.Count}");
                gate.Release();
            }
        })).ConfigureAwait(false);
        return found;
    }
}
