using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.GameLibrary;

public sealed record GameScanResult(IReadOnlyList<GameLibraryEntry> Library, int Added, int Updated, int Removed, int Found);

/// <summary>Scans the game launchers, merges the result into the editable library, and fetches cover art.</summary>
public sealed class GameLibraryService
{
    private static readonly HttpClient Http = CreateClient();

    private readonly IPlatformService _platform;
    private readonly ILogger<GameLibraryService> _logger;

    public GameLibraryService(IPlatformService platform, ILogger<GameLibraryService> logger)
    {
        _platform = platform;
        _logger = logger;
    }

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("RadialLauncher");
        return c;
    }

    /// <summary>Launchers worth showing a scan button for on this computer.</summary>
    public IReadOnlyList<GameSources.Source> SourcesForThisPlatform() => GameSources.All
        .Where(s => s.Platforms.Contains(_platform.IsWindows ? "Windows" : _platform.IsMacOS ? "macOS" : "Linux", StringComparison.OrdinalIgnoreCase))
        .ToList();

    /// <summary>
    /// Scans one launcher and merges it into <paramref name="current"/>. Entries the user edited are kept as they are;
    /// games that were uninstalled disappear unless they were edited or added by hand.
    /// </summary>
    public Task<GameScanResult> ScanAsync(string sourceKey, IReadOnlyList<GameLibraryEntry> current, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var found = GameScanners.Scan(sourceKey);
            var library = current.Select(g => g.Clone()).ToList();
            int added = 0, updated = 0, removed = 0;

            foreach (var f in found)
            {
                var existing = library.FirstOrDefault(g => g.Id == f.Id);
                if (existing is null)
                {
                    library.Add(f);
                    added++;
                    continue;
                }

                if (existing.UserEdited)
                    continue;

                var changed = existing.Name != f.Name || existing.Command != f.Command || existing.Arguments != f.Arguments;
                existing.Name = f.Name;
                existing.LaunchType = f.LaunchType;
                existing.Command = f.Command;
                existing.Arguments = f.Arguments;
                existing.WorkingDirectory = f.WorkingDirectory;
                existing.ExternalId = f.ExternalId;
                // Keep art that was fetched or picked; take the launcher's own art only when there is none.
                if (string.IsNullOrWhiteSpace(existing.ArtworkPath) || !File.Exists(existing.ArtworkPath))
                    existing.ArtworkPath = f.ArtworkPath;
                if (changed)
                    updated++;
            }

            var foundIds = found.Select(f => f.Id).ToHashSet();
            removed = library.RemoveAll(g => g.Source == sourceKey && !g.UserEdited && !foundIds.Contains(g.Id));

            return new GameScanResult(library, added, updated, removed, found.Count);
        }, cancellationToken);
    }

    /// <summary>
    /// Downloads cover art from SteamGridDB for games that have none (or all of them with <paramref name="replaceExisting"/>).
    /// Only the game name or Steam app id is sent to steamgriddb.com. Returns how many covers were saved.
    /// </summary>
    public async Task<int> FetchArtworkAsync(IList<GameLibraryEntry> library, string apiKey, bool replaceExisting,
        IProgress<string>? progress, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return 0;

        var dir = Path.Combine(_platform.GetAppDataDirectory(), "game-art");
        Directory.CreateDirectory(dir);

        var saved = 0;
        var targets = library
            .Where(g => !g.Hidden && (replaceExisting || string.IsNullOrWhiteSpace(g.ArtworkPath) || !File.Exists(g.ArtworkPath)))
            .ToList();

        for (var i = 0; i < targets.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var game = targets[i];
            progress?.Report($"SteamGridDB: {i + 1}/{targets.Count} — {game.Name}");
            try
            {
                var url = await FindGridUrlAsync(game, apiKey, cancellationToken).ConfigureAwait(false);
                if (url is null)
                    continue;

                var ext = Path.GetExtension(new Uri(url).AbsolutePath);
                if (!ext.Equals(".png", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
                    ext = ".png";

                var safe = string.Concat(game.Id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
                var file = Path.Combine(dir, safe + ext);
                var bytes = await Http.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
                await File.WriteAllBytesAsync(file, bytes, cancellationToken).ConfigureAwait(false);
                game.ArtworkPath = file;
                saved++;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "SteamGridDB lookup failed for {Game}.", game.Name);
            }
        }

        return saved;
    }

    private static async Task<string?> FindGridUrlAsync(GameLibraryEntry game, string apiKey, CancellationToken ct)
    {
        const string baseUrl = "https://www.steamgriddb.com/api/v2";
        const string filter = "dimensions=600x900,342x482&mimes=image/png,image/jpeg&types=static";

        string? route = null;
        if (game.Source == "steam" && !string.IsNullOrWhiteSpace(game.ExternalId))
        {
            route = $"{baseUrl}/grids/steam/{game.ExternalId}?{filter}";
        }
        else
        {
            using var search = await GetJsonAsync($"{baseUrl}/search/autocomplete/{Uri.EscapeDataString(game.Name)}", apiKey, ct).ConfigureAwait(false);
            if (search is not null && search.RootElement.TryGetProperty("data", out var list) && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0)
                route = $"{baseUrl}/grids/game/{list[0].GetProperty("id").GetInt32()}?{filter}";
        }

        if (route is null)
            return null;

        using var grids = await GetJsonAsync(route, apiKey, ct).ConfigureAwait(false);
        if (grids is not null && grids.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0)
            return data[0].GetProperty("url").GetString();

        return null;
    }

    private static async Task<JsonDocument?> GetJsonAsync(string url, string apiKey, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        using var res = await Http.SendAsync(req, ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode)
            return null;

        return await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
    }
}
