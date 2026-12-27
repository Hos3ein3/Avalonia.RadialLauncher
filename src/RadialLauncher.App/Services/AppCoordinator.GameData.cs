using Avalonia.Threading;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.GameArt;

namespace RadialLauncher.App.Services;

// ProtonDB ratings and game information are fetched in the background, so the labels are there without pressing anything.
public sealed partial class AppCoordinator
{
    private bool _gameDataBusy;

    private string DataFile(string name) => Path.Combine(_platform.GetAppDataDirectory(), name);

    private void StartGameDataRefresh(int delayMs = 0, bool force = false)
    {
        if (_gameDataBusy)
            return;
        _ = Task.Run(async () =>
        {
            if (delayMs > 0)
                await Task.Delay(delayMs);
            await RefreshGameDataAsync(force);
        });
    }

    /// <summary>The Refresh button of the Store (F5 / Y): asks gg.deals, Steam, RAWG and the other sources again now, with a busy ring on the cards being loaded.</summary>
    private void RefreshStoreNow()
    {
        if (_gameDataBusy)
        {
            ShowToast("Store", "The Store is already refreshing.");
            return;
        }

        StartGameDataRefresh(0, force: true);
    }

    private async Task RefreshGameDataAsync(bool force = false)
    {
        if (_gameDataBusy)
            return;
        _gameDataBusy = true;
        try
        {
            var settings = _currentConfig.Settings;
            var changed = false;
            // PlayStation 5: the Store is fetched when it is opened (or Refresh is pressed), not when the launcher starts
            var storeNow = settings.ShowStore && (!ThemePagesActive || force || _storeRequested);

            // Store: the logos of the shop / tracker sites (no key needed)
            if (storeNow && settings.StoreShowSites && !string.IsNullOrWhiteSpace(StoreSites.IconFolder))
            {
                var sites = StoreSites.All.Where(x => StoreSites.IconPath(x) is null).Select(x => "site:" + x.Url).ToList();
                using (CardLoading.Begin(sites))
                    if (await new SiteIconService().FetchMissingAsync(StoreSites.All) > 0)
                        changed = true;
            }

            // Store: wishlist prices (gg.deals) and covers; refreshed when missing or older than six hours
            var ggKey = GgDealsKey.Resolve(settings.GgDealsApiKey, _platform.GetAppDataDirectory());
            if (storeNow && !string.IsNullOrWhiteSpace(ggKey))
            {
                // prices fetched in another currency before the region became EU are asked again at once
                var wrongCurrency = settings.GgDealsRegion == "eu" && DealCache.AllDeals().Any(d => d.PricesUtc is not null && d.Currency != "EUR");
                force |= wrongCurrency;
                var anyDue = force || DealCache.WishlistIds(settings).Concat(DealCache.List("popular")).Concat(DealCache.List("best")).Concat(DealCache.List("new")).Count() == 0
                             || DealCache.AllDeals().All(d => d.PricesUtc is null || d.PricesUtc < DateTime.UtcNow.AddHours(-6))
                             || DealCache.List("popular").Count == 0;
                if (anyDue)
                {
                    // the Store card and every game of it show a busy ring until its prices, lists and covers are in
                    var storeKeys = new List<string> { "store" };
                    storeKeys.AddRange(DealCache.WishlistIds(settings).Concat(DealCache.List("popular")).Concat(DealCache.List("best")).Concat(DealCache.List("new")).Concat(DealCache.List("low")).Distinct().Select(id => "steam:" + id));
                    using (CardLoading.Begin(storeKeys))
                    {
                        var result = await new StoreService().RefreshAllAsync(settings, ggKey, DealCache.ArtFolder, force ? TimeSpan.Zero : TimeSpan.FromHours(6));
                        DealCache.Save(DataFile("store.json"));
                        changed = result.Priced > 0 || result.Listed > 0 || result.Covers > 0;
                    }
                }
            }

            // Store: a game whose cover gg.deals / Steam did not give (the Historical low list for one) gets one from SteamGridDB
            if (storeNow && await FillMissingStoreCoversAsync(settings))
                changed = true;

            // Store: games similar to the wishlist (API League; a few wishlist games per run, then kept in similar.json)
            var leagueKey = ApiLeagueKey.Resolve(settings.ApiLeagueApiKey, _platform.GetAppDataDirectory());
            if (storeNow && settings.StoreShowSimilar && !string.IsNullOrWhiteSpace(leagueKey))
            {
                using (CardLoading.Begin("store:similar"))
                    if (await FillSimilarGamesAsync(settings, leagueKey))
                        changed = true;
            }

            var refs = new List<GameRef>();
            foreach (var g in _currentConfig.GameLibrary.Where(g => !g.Hidden && !string.IsNullOrWhiteSpace(g.Name)))
                refs.Add(new GameRef(g.Name, g.Source == "steam" ? g.ExternalId : null));
            void Walk(MenuNode n)
            {
                if (n.Type == MenuNodeType.App && ProtonDbCache.SteamAppIdOf(n) is { } id)
                    refs.Add(new GameRef(n.Name, id));
                foreach (var c in n.Children) Walk(c);
            }
            Walk(_currentConfig.Root);
            // the Store's games too: gg.deals gives prices only, so their description, genres, rating... come from RAWG (kept in gameinfo.json)
            if (storeNow)
                refs.InsertRange(0, StoreGameRefs(refs));
            if (refs.Count == 0)
            {
                if (changed)
                    Dispatcher.UIThread.Post(() => _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: false));
                return;
            }

            if (settings.ShowProtonDbBadges)
            {
                var missing = refs.Select(r => r.SteamAppId).Where(id => !string.IsNullOrWhiteSpace(id) && ProtonDbCache.TierFor(id) is null).Distinct().Take(150).ToList();
                if (missing.Count > 0)
                {
                    using (CardLoading.Begin(missing.Select(id => "steam:" + id)))
                        if (await new ProtonDbService().FetchAsync(missing!) > 0)
                        {
                            ProtonDbCache.Save(DataFile("protondb.json"));
                            changed = true;
                        }
                }
            }

            var rawgKey = RawgKey.Resolve(settings.RawgApiKey, _platform.GetAppDataDirectory());
            var hasRawg = !string.IsNullOrWhiteSpace(rawgKey);
            var hasSteam = !string.IsNullOrWhiteSpace(settings.SteamApiKey) && !string.IsNullOrWhiteSpace(settings.SteamId64);
            if (settings.ShowGameInfo && (hasRawg || hasSteam))
            {
                var stale = DateTime.UtcNow.AddHours(-12);
                var due = refs.Where(r =>
                {
                    var info = GameInfoCache.Get(GameInfoCache.KeyFor(r.Name, r.SteamAppId));
                    return info is null || (hasRawg && info.HasRawg && info.Summary is null) || (hasRawg && !info.HasRawg && (info.RawgCheckedUtc is null || info.RawgCheckedUtc < DateTime.UtcNow.AddDays(-30))) || (hasSteam && r.SteamAppId is not null && info.FetchedUtc < stale);
                }).Take(100).ToList();
                if (due.Count > 0)
                {
                    using (CardLoading.Begin(due.Select(r => CardLoading.GameKey(r.Name, r.SteamAppId))))
                        if (await new GameInfoService().FetchAsync(due, rawgKey, settings.SteamApiKey, settings.SteamId64) > 0)
                        {
                            GameInfoCache.Save(DataFile("gameinfo.json"));
                            changed = true;
                        }
                }
            }

            if (changed)
                Dispatcher.UIThread.Post(() => _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: false));
        }
        catch
        {
            // best effort: the menus simply stay without the labels
        }
        finally
        {
            _gameDataBusy = false;
        }
    }

    /// <summary>The Store's games (up to 150) as game references, so RAWG is asked about them first; games already in <paramref name="known"/> are left out.</summary>
    public static List<GameRef> StoreGameRefs(IReadOnlyCollection<GameRef> known) =>
        DealCache.AllDeals().Where(d => !string.IsNullOrWhiteSpace(d.Title) && !known.Any(r => r.SteamAppId == d.AppId))
            .Take(150).Select(d => new GameRef(d.Title, d.AppId)).ToList();

    /// <summary>
    /// Pictures and facts for similar games, always looking in what is saved first: the cover comes from SteamGridDB (else API League's own picture)
    /// and is kept as similar-{id}.*, the facts come from RAWG and are kept in gameinfo.json. At most <paramref name="maxLookups"/> new games per call.
    /// </summary>
    private async Task<bool> EnrichSimilarAsync(IReadOnlyList<SimilarGame> games, AppSettings settings, int maxLookups)
    {
        var changed = false;
        using var loading = CardLoading.Begin(games.Select(g => GameInfoCache.KeyFor(g.Name, null)));
        var folder = DealCache.ArtFolder;
        var dir = _platform.GetAppDataDirectory();
        var sgdbKey = SteamGridDbKey.Resolve(settings.SteamGridDbApiKey, dir);
        var rawgKey = RawgKey.Resolve(settings.RawgApiKey, dir);

        if (!string.IsNullOrWhiteSpace(folder))
        {
            Directory.CreateDirectory(folder);
            var client = new SteamGridDbClient();
            var http = RadialLauncher.Infrastructure.Http.HttpFactory.Create(null, TimeSpan.FromSeconds(20));
            var lookups = 0;
            foreach (var g in games.Where(g => g.Id != 0 && GameDetailsCache.CoverFile(folder, g.Id) is null))
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(sgdbKey) && lookups < maxLookups)
                    {
                        lookups++;
                        var found = (await client.SearchAsync(sgdbKey, g.Name)).FirstOrDefault(x => string.Equals(x.Name, g.Name, StringComparison.OrdinalIgnoreCase)) ?? (await client.SearchAsync(sgdbKey, g.Name)).FirstOrDefault();
                        if (found is not null && (await client.AssetsAsync(sgdbKey, found.Id, SgdbKind.Cover, 1)).FirstOrDefault() is { } asset)
                        {
                            await client.SaveAsync(asset.Url, folder, $"similar-{g.Id}");
                            changed = true;
                            continue;
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(g.Image))
                    {
                        await File.WriteAllBytesAsync(Path.Combine(folder, $"similar-{g.Id}.jpg"), await http.GetByteArrayAsync(g.Image));
                        changed = true;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UriFormatException) { }
            }
        }

        if (!string.IsNullOrWhiteSpace(rawgKey) && settings.ShowGameInfo)
        {
            var due = games.Where(g => GameInfoCache.Get(GameInfoCache.KeyFor(g.Name, null)) is null).Take(maxLookups * 2)
                .Select(g => new GameRef(g.Name, null)).ToList();
            if (due.Count > 0 && await new GameInfoService().FetchAsync(due, rawgKey, string.Empty, string.Empty) > 0)
            {
                GameInfoCache.Save(DataFile("gameinfo.json"));
                changed = true;
            }
        }

        return changed;
    }

    private async Task<bool> FillSimilarGamesAsync(AppSettings settings, string key)
    {
        var service = new ApiLeagueService();
        var changed = false;
        var seeds = DealCache.WishlistIds(settings).Select(DealCache.Get).Where(d => d is not null && !string.IsNullOrWhiteSpace(d.Title))
            .Select(d => d!.Title).Concat(_currentConfig.GameLibrary.Where(g => !g.Hidden).Select(g => g.Name))        // then the games you own
            .Where(t => !string.IsNullOrWhiteSpace(t) && GameDetailsCache.SimilarTo(t) is null && GameDetailsCache.Get(GameInfoCache.KeyFor(t, null)) is null).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();
        foreach (var seed in seeds)
        {
            if (await service.FillSimilarAsync(key, seed))
                changed = true;
            else if (service.LastError is not null)
                break;                              // key rejected / quota used up: try again later
        }

        if (await EnrichSimilarAsync(GameDetailsCache.AllSimilar().Take(60).ToList(), settings, 20))
            changed = true;

        if (changed)
            GameDetailsCache.SaveSimilar(DataFile("similar.json"));
        return changed;
    }

    /// <summary>"Refresh game information" in the item menu: asks ProtonDB, RAWG and Steam again about this one game and shows the new facts.</summary>
    private async Task RefreshGameInformationAsync(MenuNode node)
    {
        var settings = _currentConfig.Settings;
        var steamId = ProtonDbCache.SteamAppIdOf(node);
        var rawgKey = RawgKey.Resolve(settings.RawgApiKey, _platform.GetAppDataDirectory());
        var parts = new List<string>();
        using var loading = CardLoading.Begin(CardLoading.KeyOf(node) ?? CardLoading.GameKey(node.Name, steamId));       // this card shows a busy ring meanwhile
        try
        {
            if (steamId is not null && settings.ShowProtonDbBadges)
            {
                var tier = await new ProtonDbService().TierAsync(steamId);
                if (tier is not null)
                {
                    ProtonDbCache.Set(steamId, tier);
                    ProtonDbCache.Save(DataFile("protondb.json"));
                    parts.Add("ProtonDB " + ProtonDbCache.Label(tier));
                }
            }

            var hasSteam = !string.IsNullOrWhiteSpace(settings.SteamApiKey) && !string.IsNullOrWhiteSpace(settings.SteamId64);
            if (!string.IsNullOrWhiteSpace(rawgKey) || (steamId is not null && hasSteam))
            {
                await new GameInfoService().FetchAsync([new GameRef(node.Name, steamId)], rawgKey, settings.SteamApiKey, settings.SteamId64, null, default, force: true);
                GameInfoCache.Save(DataFile("gameinfo.json"));
                if (GameInfoDisplay.Detail(node) is { } detail)
                    parts.Add(detail);
            }
            else if (parts.Count == 0)
            {
                ShowToast("Game information", "Add a RAWG key (or a Steam key and SteamID64) in Settings → Game Settings first.");
                return;
            }

            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: false);
            ShowToast(node.Name, parts.Count == 0 ? "No new information was found." : string.Join("\n", parts));
        }
        catch (Exception ex)
        {
            ShowToast("Game information", "Refreshing failed: " + ex.Message);
        }
    }
}
