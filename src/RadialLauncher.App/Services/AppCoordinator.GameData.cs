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

    private void StartGameDataRefresh(int delayMs = 0)
    {
        if (_gameDataBusy)
            return;
        _ = Task.Run(async () =>
        {
            if (delayMs > 0)
                await Task.Delay(delayMs);
            await RefreshGameDataAsync();
        });
    }

    private async Task RefreshGameDataAsync()
    {
        if (_gameDataBusy)
            return;
        _gameDataBusy = true;
        try
        {
            var settings = _currentConfig.Settings;
            var changed = false;

            // Store: the logos of the shop / tracker sites (no key needed)
            if (settings.ShowStore && settings.StoreShowSites && !string.IsNullOrWhiteSpace(StoreSites.IconFolder))
            {
                if (await new SiteIconService().FetchMissingAsync(StoreSites.All) > 0)
                    changed = true;
            }

            // Store: wishlist prices (gg.deals) and covers; refreshed when missing or older than six hours
            var ggKey = GgDealsKey.Resolve(settings.GgDealsApiKey, _platform.GetAppDataDirectory());
            if (settings.ShowStore && !string.IsNullOrWhiteSpace(ggKey))
            {
                var anyDue = DealCache.WishlistIds(settings).Concat(DealCache.List("popular")).Concat(DealCache.List("best")).Concat(DealCache.List("new")).Count() == 0
                             || DealCache.AllDeals().All(d => d.PricesUtc is null || d.PricesUtc < DateTime.UtcNow.AddHours(-6))
                             || DealCache.List("popular").Count == 0;
                if (anyDue)
                {
                    {
                        var result = await new StoreService().RefreshAllAsync(settings, ggKey, DealCache.ArtFolder, TimeSpan.FromHours(6));
                        DealCache.Save(DataFile("store.json"));
                        changed = result.Priced > 0 || result.Listed > 0 || result.Covers > 0;
                    }
                }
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
            if (settings.ShowStore)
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

    /// <summary>"Refresh game information" in the item menu: asks ProtonDB, RAWG and Steam again about this one game and shows the new facts.</summary>
    private async Task RefreshGameInformationAsync(MenuNode node)
    {
        var settings = _currentConfig.Settings;
        var steamId = ProtonDbCache.SteamAppIdOf(node);
        var rawgKey = RawgKey.Resolve(settings.RawgApiKey, _platform.GetAppDataDirectory());
        var parts = new List<string>();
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
