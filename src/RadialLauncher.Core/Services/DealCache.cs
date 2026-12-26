using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

/// <summary>Prices of one game from gg.deals (current best retail and keyshop price, the lowest ever, the currency).</summary>
public sealed class DealInfo
{
    public string AppId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public decimal? CurrentRetail { get; set; }
    public decimal? CurrentKeyshops { get; set; }
    public decimal? HistoricalRetail { get; set; }
    public decimal? HistoricalKeyshops { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTime FetchedUtc { get; set; } = DateTime.UtcNow;
    /// <summary>When gg.deals was last asked for this game's prices (null = never).</summary>
    public DateTime? PricesUtc { get; set; }
    /// <summary>Steam's own store price now and before the discount (in the currency of the region), and the discount in per cent.</summary>
    public decimal? SteamPrice { get; set; }
    public decimal? SteamRegularPrice { get; set; }
    public int DiscountPercent { get; set; }
    /// <summary>Bundles that currently contain the game (gg.deals).</summary>
    public List<string> Bundles { get; set; } = new();

    /// <summary>At, or within 2 %, of the lowest price ever.</summary>
    public bool AtHistoricalLow => BestNow is { } now && LowestEver is { } low && low > 0 && now <= low * 1.02m;

    public decimal? BestNow => new[] { CurrentRetail, CurrentKeyshops }.Where(p => p is not null).DefaultIfEmpty(null).Min();
    public decimal? LowestEver => new[] { HistoricalRetail, HistoricalKeyshops }.Where(p => p is not null).DefaultIfEmpty(null).Min();
}

/// <summary>Store prices and the wishlist they belong to, kept between runs (gg.deals allows about 100 requests an hour).</summary>
public static class DealCache
{
    private static readonly object Gate = new();
    private static Dictionary<string, DealInfo> _deals = new(StringComparer.OrdinalIgnoreCase);
    private static List<string> _steamWishlist = new();
    private static Dictionary<string, List<string>> _lists = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Folder for the covers of Store games (set at start-up).</summary>
    public static string? ArtFolder { get; set; }

    public static string? CoverPath(string appId)
    {
        if (string.IsNullOrWhiteSpace(ArtFolder))
            return null;
        var file = Path.Combine(ArtFolder, appId + ".jpg");
        return File.Exists(file) ? file : null;
    }

    /// <summary>Steam's transparent logo of the game (saved with the cover), or null.</summary>
    public static string? LogoPath(string appId)
    {
        if (string.IsNullOrWhiteSpace(ArtFolder))
            return null;
        var file = Path.Combine(ArtFolder, appId + "_logo.png");
        return File.Exists(file) ? file : null;
    }

    public static DealInfo? Get(string appId)
    {
        lock (Gate)
            return _deals.TryGetValue(appId, out var d) ? d : null;
    }

    public static void Set(DealInfo deal)
    {
        lock (Gate)
            _deals[deal.AppId] = deal;
    }

    /// <summary>A Store list ("popular", "best", "new") as the app ids, in order.</summary>
    public static IReadOnlyList<string> List(string key)
    {
        lock (Gate)
            return _lists.TryGetValue(key, out var l) ? l.ToList() : new List<string>();
    }

    public static void SetList(string key, IEnumerable<string> ids)
    {
        lock (Gate)
            _lists[key] = ids.ToList();
    }

    public static IReadOnlyList<DealInfo> AllDeals()
    {
        lock (Gate)
            return _deals.Values.ToList();
    }

    public static IReadOnlyList<string> SteamWishlist { get { lock (Gate) return _steamWishlist.ToList(); } }

    public static void SetSteamWishlist(IEnumerable<string> ids)
    {
        lock (Gate)
            _steamWishlist = ids.ToList();
    }

    public static void Clear()
    {
        lock (Gate)
        {
            _deals = new Dictionary<string, DealInfo>(StringComparer.OrdinalIgnoreCase);
            _steamWishlist = new List<string>();
            _lists = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private sealed class Stored
    {
        public List<DealInfo> Deals { get; set; } = new();
        public List<string> SteamWishlist { get; set; } = new();
        public Dictionary<string, List<string>> Lists { get; set; } = new();
    }

    public static void Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return;
            var data = JsonSerializer.Deserialize<Stored>(File.ReadAllText(path));
            if (data is null)
                return;
            lock (Gate)
            {
                _deals = data.Deals.Where(d => !string.IsNullOrWhiteSpace(d.AppId)).ToDictionary(d => d.AppId, StringComparer.OrdinalIgnoreCase);
                _steamWishlist = data.SteamWishlist;
                _lists = new Dictionary<string, List<string>>(data.Lists ?? new(), StringComparer.OrdinalIgnoreCase);
            }
        }
        catch { }
    }

    public static void Save(string path)
    {
        try
        {
            Stored copy;
            lock (Gate)
                copy = new Stored { Deals = _deals.Values.ToList(), SteamWishlist = _steamWishlist.ToList(), Lists = _lists.ToDictionary(k => k.Key, k => k.Value.ToList()) };
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(copy));
        }
        catch { }
    }

    private static readonly Regex Digits = new(@"(?:app/|^)(\d{2,9})(?:\D|$)", RegexOptions.Compiled);

    /// <summary>Steam app ids from a text with one id or Steam store link per line (blank lines and comments are ignored).</summary>
    public static List<string> ParseWishlist(string? text)
    {
        var ids = new List<string>();
        foreach (var raw in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (raw.StartsWith('#'))
                continue;
            var m = Digits.Match(raw);
            if (m.Success && !ids.Contains(m.Groups[1].Value))
                ids.Add(m.Groups[1].Value);
        }

        return ids;
    }

    /// <summary>Every id the Store lists: the typed wishlist, then the Steam wishlist (when switched on).</summary>
    public static List<string> WishlistIds(AppSettings settings)
    {
        var ids = ParseWishlist(settings.StoreWishlist);
        if (settings.StoreIncludeSteamWishlist)
            foreach (var id in SteamWishlist)
                if (!ids.Contains(id))
                    ids.Add(id);
        return ids;
    }

    public static string Money(decimal? amount, string currency)
    {
        if (amount is not { } a)
            return "–";
        var symbol = currency.ToUpperInvariant() switch { "USD" => "$", "EUR" => "€", "GBP" => "£", "CAD" => "CA$", "AUD" => "A$", "BRL" => "R$", "PLN" => "zł ", _ => currency + " " };
        return symbol + a.ToString("0.00", CultureInfo.InvariantCulture);
    }

    /// <summary>The price on a tile: the best price now.</summary>
    public static string Badge(DealInfo d) => d.BestNow is not null ? Money(d.BestNow, d.Currency) : Money(d.SteamPrice, d.Currency);

    /// <summary>"-80% on Steam ($19.99 → $3.99) · shops $3.99 · keyshops $3.50 · lowest ever $2.99 · in 2 bundles · prices by gg.deals".</summary>
    public static string Detail(DealInfo d)
    {
        var parts = new List<string>();
        if (d.AtHistoricalLow) parts.Add("★ at its lowest price ever");
        if (d.DiscountPercent > 0 && d.SteamPrice is not null)
            parts.Add($"-{d.DiscountPercent}% on Steam ({Money(d.SteamRegularPrice, d.Currency)} → {Money(d.SteamPrice, d.Currency)})");
        if (d.CurrentRetail is not null) parts.Add("shops " + Money(d.CurrentRetail, d.Currency));
        if (d.CurrentKeyshops is not null) parts.Add("keyshops " + Money(d.CurrentKeyshops, d.Currency));
        if (d.LowestEver is not null && !d.AtHistoricalLow) parts.Add("lowest ever " + Money(d.LowestEver, d.Currency));
        if (d.Bundles.Count > 0) parts.Add(d.Bundles.Count == 1 ? "in a bundle: " + d.Bundles[0] : $"in {d.Bundles.Count} bundles");
        parts.Add("prices by gg.deals");
        return string.Join(" · ", parts);
    }
}
