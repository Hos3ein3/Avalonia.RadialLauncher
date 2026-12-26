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
    private readonly IPlatformService _platform;
    private readonly ILogger<GameLibraryService> _logger;

    public GameLibraryService(IPlatformService platform, ILogger<GameLibraryService> logger, IHttpClientFactory? httpFactory = null)
    {
        _platform = platform;
        _logger = logger;
        _sgdb = new RadialLauncher.Infrastructure.GameArt.SteamGridDbClient(httpFactory);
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

    private readonly RadialLauncher.Infrastructure.GameArt.SteamGridDbClient _sgdb;

    /// <summary>
    /// Downloads cover art, a small icon and a logo from SteamGridDB for games that lack them (or all of them with
    /// <paramref name="replaceExisting"/>). Only the game name or Steam app id is sent to steamgriddb.com. Returns how many games got something new.
    /// </summary>
    public async Task<int> FetchArtworkAsync(IList<GameLibraryEntry> library, string apiKey, bool replaceExisting,
        IProgress<string>? progress, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return 0;

        var dir = Path.Combine(_platform.GetAppDataDirectory(), "game-art");
        Directory.CreateDirectory(dir);
        static bool Missing(string? path) => string.IsNullOrWhiteSpace(path) || !File.Exists(path);

        var saved = 0;
        var targets = library
            .Where(g => !g.Hidden && (replaceExisting || Missing(g.ArtworkPath) || Missing(g.IconPath) || Missing(g.LogoPath)))
            .ToList();

        for (var i = 0; i < targets.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var game = targets[i];
            progress?.Report($"SteamGridDB: {i + 1}/{targets.Count} — {game.Name}");
            try
            {
                var gameId = await ResolveGameIdAsync(game, apiKey, cancellationToken).ConfigureAwait(false);
                if (gameId is null)
                    continue;
                var safe = string.Concat(game.Id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_'));
                var any = false;

                async Task<string?> Grab(RadialLauncher.Infrastructure.GameArt.SgdbKind kind, string suffix)
                {
                    var assets = await _sgdb.AssetsAsync(apiKey, gameId.Value, kind, 1, cancellationToken).ConfigureAwait(false);
                    return assets.Count == 0 ? null : await _sgdb.SaveAsync(assets[0].Url, dir, safe + suffix, cancellationToken).ConfigureAwait(false);
                }

                if (replaceExisting || Missing(game.ArtworkPath))
                    if (await Grab(RadialLauncher.Infrastructure.GameArt.SgdbKind.Cover, string.Empty) is { } cover) { game.ArtworkPath = cover; any = true; }
                if (replaceExisting || Missing(game.IconPath))
                    if (await Grab(RadialLauncher.Infrastructure.GameArt.SgdbKind.Icon, "_icon") is { } icon) { game.IconPath = icon; any = true; }
                if (replaceExisting || Missing(game.LogoPath))
                    if (await Grab(RadialLauncher.Infrastructure.GameArt.SgdbKind.Logo, "_logo") is { } logo) { game.LogoPath = logo; any = true; }
                if (any)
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

    private async Task<int?> ResolveGameIdAsync(GameLibraryEntry game, string apiKey, CancellationToken ct)
    {
        if (game.Source == "steam" && !string.IsNullOrWhiteSpace(game.ExternalId) && await _sgdb.BySteamIdAsync(apiKey, game.ExternalId, ct).ConfigureAwait(false) is { } bySteam)
            return bySteam.Id;
        var found = await _sgdb.SearchAsync(apiKey, game.Name, ct).ConfigureAwait(false);
        return found.Count > 0 ? found[0].Id : null;
    }
}
