using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RadialLauncher.Core.Services;

namespace RadialLauncher.Infrastructure.GameArt;

/// <summary>
/// The Store: prices from gg.deals (api.gg.deals, free key, 100 games a minute and 1000 an hour, up to 100 games per request, see <see cref="GgDealsBudget"/>), the Steam wishlist of a
/// public profile, and the cover pictures from Steam's own image server. Only Steam app ids and the region are sent to gg.deals.
/// </summary>
public sealed class StoreService
{
    private readonly HttpClient _http;
    private readonly GgDealsBudget _budget;

    public StoreService(IHttpClientFactory? factory = null, GgDealsBudget? budget = null)
    {
        _http = RadialLauncher.Infrastructure.Http.HttpFactory.Create(factory, TimeSpan.FromSeconds(20));
        _budget = budget ?? GgDealsBudget.Shared;
    }

    private static decimal? Money(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && decimal.TryParse(v.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;

    /// <summary>Prices of Steam games (by app id); the answers go into <see cref="DealCache"/>. Returns how many games had prices.</summary>
    public async Task<int> PricesAsync(string apiKey, IEnumerable<string> appIds, string region, CancellationToken ct = default, IProgress<string>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
            return 0;
        var found = 0;
        var queue = new Queue<string>(appIds.Distinct());
        var refused = 0;
        while (queue.Count > 0)
        {
            // never ask for more than the minute / hour still allows (a request over the limit gets nothing back)
            var allowed = await _budget.ReserveAsync(Math.Min(100, queue.Count), ct, progress).ConfigureAwait(false);
            if (allowed <= 0)
                break;
            var chunk = Enumerable.Range(0, allowed).Select(_ => queue.Dequeue()).ToArray();
            var url = $"https://api.gg.deals/v1/prices/by-steam-app-id/?ids={string.Join(",", chunk)}&key={Uri.EscapeDataString(apiKey)}&region={Uri.EscapeDataString(string.IsNullOrWhiteSpace(region) ? "us" : region)}";
            try
            {
                using var res = await _http.GetAsync(url, ct).ConfigureAwait(false);
                if ((int)res.StatusCode == 429 && refused++ < 2)
                {
                    _budget.MinuteIsFull();                        // gg.deals counted differently from us: wait a minute and ask again
                    foreach (var id in chunk.Reverse())
                        queue = new Queue<string>(queue.Prepend(id));
                    continue;
                }

                if (!res.IsSuccessStatusCode)
                    continue;
                using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
                if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                    continue;
                foreach (var game in data.EnumerateObject())
                {
                    if (game.Value.ValueKind != JsonValueKind.Object)
                        continue;
                    var prices = game.Value.TryGetProperty("prices", out var p) && p.ValueKind == JsonValueKind.Object ? p : default;
                    if (prices.ValueKind != JsonValueKind.Object)
                        continue;
                    var deal = DealCache.Get(game.Name) ?? new DealInfo { AppId = game.Name };      // keeps what Steam and the bundles said
                    deal.Title = game.Value.TryGetProperty("title", out var t) ? t.GetString() ?? game.Name : game.Name;
                    deal.Url = game.Value.TryGetProperty("url", out var u) ? u.GetString() ?? string.Empty : string.Empty;
                    deal.CurrentRetail = Money(prices, "currentRetail");
                    deal.CurrentKeyshops = Money(prices, "currentKeyshops");
                    deal.HistoricalRetail = Money(prices, "historicalRetail");
                    deal.HistoricalKeyshops = Money(prices, "historicalKeyshops");
                    deal.Currency = prices.TryGetProperty("currency", out var c) ? c.GetString() ?? "USD" : "USD";
                    deal.PricesUtc = deal.FetchedUtc = DateTime.UtcNow;
                    DealCache.Set(deal);
                    found++;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
            }
        }

        return found;
    }

    /// <summary>
    /// Steam's own store lists (no key): top sellers = most popular, specials = best deals (biggest discount first), new releases.
    /// Stores each game's name, Steam price and discount in <see cref="DealCache"/> and the three lists as app ids.
    /// </summary>
    public async Task<int> FeaturedAsync(string region, CancellationToken ct = default)
    {
        try
        {
            var cc = string.IsNullOrWhiteSpace(region) ? "us" : region.Trim().ToLowerInvariant();
            if (cc == "eu")
                cc = "de";                      // Steam has no "eu" country: the euro shop of Germany
            using var res = await _http.GetAsync($"https://store.steampowered.com/api/featuredcategories/?cc={Uri.EscapeDataString(cc)}&l=en", ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                return 0;
            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
            var count = 0;
            List<string> Read(string category, Func<IEnumerable<(string Id, int Discount)>, IEnumerable<string>>? order = null)
            {
                var ids = new List<(string Id, int Discount)>();
                if (doc.RootElement.TryGetProperty(category, out var cat) && cat.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
                    foreach (var i in items.EnumerateArray())
                    {
                        if (!i.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.Number)
                            continue;
                        var id = idEl.GetInt32().ToString(CultureInfo.InvariantCulture);
                        var deal = DealCache.Get(id) ?? new DealInfo { AppId = id };
                        if (string.IsNullOrWhiteSpace(deal.Title) && i.TryGetProperty("name", out var n))
                            deal.Title = n.GetString() ?? id;
                        if (string.IsNullOrWhiteSpace(deal.Url))
                            deal.Url = $"https://store.steampowered.com/app/{id}/";
                        var discount = i.TryGetProperty("discount_percent", out var dp) && dp.ValueKind == JsonValueKind.Number ? dp.GetInt32() : 0;
                        deal.DiscountPercent = discount;
                        deal.SteamPrice = i.TryGetProperty("final_price", out var fp) && fp.ValueKind == JsonValueKind.Number ? fp.GetInt64() / 100m : null;
                        deal.SteamRegularPrice = i.TryGetProperty("original_price", out var op) && op.ValueKind == JsonValueKind.Number ? op.GetInt64() / 100m : deal.SteamPrice;
                        if (deal.PricesUtc is null && i.TryGetProperty("currency", out var cu) && cu.ValueKind == JsonValueKind.String)
                            deal.Currency = cu.GetString() ?? deal.Currency;
                        DealCache.Set(deal);
                        ids.Add((id, discount));
                        count++;
                    }

                return (order is null ? ids.Select(x => x.Id) : order(ids)).ToList();
            }

            DealCache.SetList("popular", Read("top_sellers"));
            DealCache.SetList("best", Read("specials", ids => ids.OrderByDescending(x => x.Discount).Select(x => x.Id)));
            DealCache.SetList("new", Read("new_releases"));
            return count;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Many more candidates than Steam's front-page lists (about ten deals): Steam's search results for discounted games (the 100 most relevant)
    /// and for the best sellers (100). Their name, Steam price and discount go into <see cref="DealCache"/>; the ids are returned (deals first).
    /// </summary>
    public async Task<List<string>> SearchPoolAsync(string region, CancellationToken ct = default)
    {
        var ids = new List<string>();
        var cc = string.IsNullOrWhiteSpace(region) ? "us" : region.Trim().ToLowerInvariant();
        if (cc == "eu")
            cc = "de";
        foreach (var filter in new[] { "specials=1", "filter=topsellers" })
        {
            try
            {
                using var res = await _http.GetAsync($"https://store.steampowered.com/search/results/?query&start=0&count=100&{filter}&infinite=1&cc={Uri.EscapeDataString(cc)}&l=en", ct).ConfigureAwait(false);
                if (!res.IsSuccessStatusCode)
                    continue;
                using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
                if (!doc.RootElement.TryGetProperty("results_html", out var htmlEl) || htmlEl.GetString() is not { Length: > 0 } html)
                    continue;
                foreach (Match row in Regex.Matches(html, "<a [^>]*data-ds-appid=\"(?<id>\\d+)\"(?<body>.*?)</a>", RegexOptions.Singleline))
                {
                    var id = row.Groups["id"].Value;
                    var body = row.Groups["body"].Value;
                    var deal = DealCache.Get(id) ?? new DealInfo { AppId = id };
                    if (string.IsNullOrWhiteSpace(deal.Title) && Regex.Match(body, "<span class=\"title\">(?<t>.*?)</span>", RegexOptions.Singleline) is { Success: true } t)
                        deal.Title = System.Net.WebUtility.HtmlDecode(t.Groups["t"].Value).Trim();
                    if (string.IsNullOrWhiteSpace(deal.Url))
                        deal.Url = $"https://store.steampowered.com/app/{id}/";
                    var final = Regex.Match(body, "data-price-final=\"(?<p>\\d+)\"");
                    var discount = Regex.Match(body, "data-discount=\"(?<d>\\d+)\"");
                    if (final.Success && long.TryParse(final.Groups["p"].Value, out var cents) && cents > 0)
                    {
                        deal.SteamPrice = cents / 100m;
                        var pct = discount.Success && int.TryParse(discount.Groups["d"].Value, out var d) ? d : 0;
                        deal.DiscountPercent = pct;
                        deal.SteamRegularPrice = pct is > 0 and < 100 ? Math.Round(cents / 100m / (1 - pct / 100m), 2) : cents / 100m;
                    }

                    DealCache.Set(deal);
                    if (!ids.Contains(id))
                        ids.Add(id);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
            }
        }

        return ids;
    }

    /// <summary>
    /// The "best deals" list as gg.deals ranks it, not Steam: every candidate priced by gg.deals is ordered by how far its best price now (shops and
    /// keyshops, whichever is lower) is under the regular price, so a game that is cheap in a keyshop but not discounted on Steam is in the list too.
    /// </summary>
    public static List<string> RankByGgDeals(IEnumerable<string> candidates, int take = 60)
    {
        var ranked = new List<(string Id, decimal Cut, decimal Now)>();
        foreach (var id in candidates.Distinct())
        {
            if (DealCache.Get(id) is not { PricesUtc: not null } d || d.BestNow is not { } now || now <= 0)
                continue;
            var regular = new[] { d.SteamRegularPrice, d.SteamPrice, d.HistoricalRetail }.Where(p => p is > 0).DefaultIfEmpty(null).Max();
            if (regular is not { } reg || now >= reg)
                continue;
            ranked.Add((id, (reg - now) / reg, now));
        }

        return ranked.OrderByDescending(x => x.Cut).ThenBy(x => x.Now).Take(take).Select(x => x.Id).ToList();
    }

    /// <summary>Bundles that currently contain each game (gg.deals bundles API); their names go into <see cref="DealInfo.Bundles"/>.</summary>
    public async Task<int> BundlesAsync(string apiKey, IEnumerable<string> appIds, CancellationToken ct = default)
    {
        var withBundles = 0;
        foreach (var chunk in appIds.Distinct().Chunk(100))
        {
            if (!_budget.TryReserve(chunk.Length))
                break;                                             // the prices matter more: bundles only use what is left over
            try
            {
                using var res = await _http.GetAsync($"https://api.gg.deals/v1/bundles/by-steam-app-id/?ids={string.Join(",", chunk)}&key={Uri.EscapeDataString(apiKey)}", ct).ConfigureAwait(false);
                if (!res.IsSuccessStatusCode)
                    continue;
                using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
                if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
                    continue;
                foreach (var game in data.EnumerateObject())
                {
                    if (game.Value.ValueKind != JsonValueKind.Object || !game.Value.TryGetProperty("bundles", out var list) || list.ValueKind != JsonValueKind.Array || DealCache.Get(game.Name) is not { } deal)
                        continue;
                    deal.Bundles = list.EnumerateArray().Select(b =>
                        b.ValueKind == JsonValueKind.String ? b.GetString()
                        : b.ValueKind == JsonValueKind.Object ? (b.TryGetProperty("title", out var t) ? t.GetString() : b.TryGetProperty("name", out var n) ? n.GetString() : null)
                        : null).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!).ToList();
                    if (deal.Bundles.Count == 0 && list.GetArrayLength() > 0)
                        deal.Bundles = Enumerable.Range(1, list.GetArrayLength()).Select(i => $"bundle {i}").ToList();
                    if (deal.Bundles.Count > 0)
                        withBundles++;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
            }
        }

        return withBundles;
    }

    public sealed record RefreshResult(int Wishlist, int Listed, int Priced, int Covers);

    /// <summary>
    /// Everything the Store needs: the Steam wishlist, Steam's lists, gg.deals prices and bundles for all of them (at most 200 games a run, two
    /// requests), the covers, and the "historical low" list. Stale = older than <paramref name="maxAge"/>.
    /// </summary>
    public async Task<RefreshResult> RefreshAllAsync(RadialLauncher.Core.Models.AppSettings settings, string ggKey, string? artFolder, TimeSpan maxAge, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (settings.StoreIncludeSteamWishlist && !string.IsNullOrWhiteSpace(settings.SteamId64))
        {
            progress?.Report("Reading your Steam wishlist…");
            var wish = await SteamWishlistAsync(settings.SteamId64, ct).ConfigureAwait(false);
            if (wish.Count > 0)
                DealCache.SetSteamWishlist(wish);
        }

        progress?.Report("Reading Steam's popular games and deals…");
        var listed = await FeaturedAsync(settings.GgDealsRegion, ct).ConfigureAwait(false);

        progress?.Report("Reading more of Steam's deals and best sellers…");
        var pool = await SearchPoolAsync(settings.GgDealsRegion, ct).ConfigureAwait(false);
        var wishlist = DealCache.WishlistIds(settings);
        var all = wishlist.Concat(DealCache.List("popular")).Concat(DealCache.List("best")).Concat(DealCache.List("new")).Concat(pool).Distinct().ToList();
        var due = all.Where(id => DealCache.Get(id) is not { PricesUtc: { } at } || at < DateTime.UtcNow - maxAge).Take(200).ToList();
        var priced = 0;
        if (due.Count > 0)
        {
            progress?.Report($"Asking gg.deals about {due.Count} game(s)…");
            priced = await PricesAsync(ggKey, due, settings.GgDealsRegion, ct, progress).ConfigureAwait(false);
            await BundlesAsync(ggKey, due.Take(40), ct).ConfigureAwait(false);          // bundles for the first games only: every id counts against the limit
        }

        var covers = 0;
        if (!string.IsNullOrWhiteSpace(artFolder))
        {
            progress?.Report("Downloading covers…");
            covers = await CoversAsync(all, artFolder, ct).ConfigureAwait(false);
        }

        // the best deals in the order of gg.deals' prices (keyshops too), over everything that was priced; without prices Steam's own order stays
        if (RankByGgDeals(all) is { Count: > 0 } best)
            DealCache.SetList("best", best);
        DealCache.SetList("low", DealCache.AllDeals().Where(d => d.AtHistoricalLow && all.Contains(d.AppId)).OrderBy(d => d.BestNow ?? decimal.MaxValue).Select(d => d.AppId));
        return new RefreshResult(wishlist.Count, listed, priced, covers);
    }

    /// <summary>The app ids on the Steam wishlist of a public profile (no key needed); empty when the profile is private.</summary>
    public async Task<List<string>> SteamWishlistAsync(string steamId64, CancellationToken ct = default)
    {
        var ids = new List<string>();
        if (string.IsNullOrWhiteSpace(steamId64))
            return ids;
        try
        {
            using var res = await _http.GetAsync($"https://api.steampowered.com/IWishlistService/GetWishlist/v1/?steamid={Uri.EscapeDataString(steamId64.Trim())}", ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode)
                return ids;
            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false), cancellationToken: ct).ConfigureAwait(false);
            if (doc.RootElement.TryGetProperty("response", out var r) && r.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
                foreach (var i in items.EnumerateArray())
                    if (i.TryGetProperty("appid", out var a))
                        ids.Add(a.GetInt32().ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
        }

        return ids;
    }

    /// <summary>Downloads the portrait cover of each game from Steam's image server into <paramref name="folder"/> (only the missing ones).</summary>
    public async Task<int> CoversAsync(IEnumerable<string> appIds, string folder, CancellationToken ct = default)
    {
        Directory.CreateDirectory(folder);
        var saved = 0;
        foreach (var id in appIds.Distinct())
        {
            // the game's own logo (transparent PNG from Steam's image server), used instead of a shop icon
            var logo = Path.Combine(folder, id + "_logo.png");
            if (!File.Exists(logo))
                try { await File.WriteAllBytesAsync(logo, await _http.GetByteArrayAsync($"https://cdn.akamai.steamstatic.com/steam/apps/{id}/logo.png", ct).ConfigureAwait(false), ct).ConfigureAwait(false); saved++; }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            var file = Path.Combine(folder, id + ".jpg");
            if (File.Exists(file))
                continue;
            foreach (var url in new[]
                     {
                         $"https://cdn.akamai.steamstatic.com/steam/apps/{id}/library_600x900.jpg",
                         $"https://cdn.akamai.steamstatic.com/steam/apps/{id}/header.jpg"
                     })
            {
                try
                {
                    var bytes = await _http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
                    await File.WriteAllBytesAsync(file, bytes, ct).ConfigureAwait(false);
                    saved++;
                    break;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                }
            }
        }

        return saved;
    }
}
