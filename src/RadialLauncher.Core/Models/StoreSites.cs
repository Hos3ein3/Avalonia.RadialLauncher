namespace RadialLauncher.Core.Models;

public sealed record StoreSite(string Name, string Url, string Group);

/// <summary>The web shops, deal trackers and game-info sites the Store category links to; each opens in the browser chosen in Features &amp; System.</summary>
public static class StoreSites
{
    public const string Stores = "Game stores";
    public const string Deals = "Deals and price trackers";
    public const string Info = "Game information";

    public static readonly IReadOnlyList<StoreSite> All =
    [
        new("Steam", "https://store.steampowered.com/", Stores),
        new("Epic Games Store", "https://store.epicgames.com/", Stores),
        new("GOG", "https://www.gog.com/", Stores),
        new("Ubisoft Store", "https://store.ubisoft.com/", Stores),
        new("EA", "https://www.ea.com/games", Stores),
        new("Battle.net Shop", "https://shop.battle.net/", Stores),
        new("Xbox / Microsoft Store", "https://www.xbox.com/games/store", Stores),
        new("Rockstar Games Store", "https://store.rockstargames.com/", Stores),
        new("Bethesda", "https://bethesda.net/", Stores),
        new("Square Enix Store", "https://store.na.square-enix-games.com/", Stores),
        new("Paradox Store", "https://store.paradoxplaza.com/", Stores),
        new("itch.io", "https://itch.io/", Stores),
        new("Humble Store", "https://www.humblebundle.com/store", Stores),
        new("Fanatical", "https://www.fanatical.com/", Stores),
        new("Green Man Gaming", "https://www.greenmangaming.com/", Stores),
        new("Gamesplanet", "https://us.gamesplanet.com/", Stores),
        new("GamersGate", "https://www.gamersgate.com/", Stores),
        new("IndieGala", "https://www.indiegala.com/", Stores),
        new("Instant Gaming", "https://www.instant-gaming.com/", Stores),
        new("CDKeys", "https://www.cdkeys.com/", Stores),
        new("Voidu", "https://www.voidu.com/", Stores),
        new("WinGameStore", "https://www.wingamestore.com/", Stores),
        new("DLGamer", "https://www.dlgamer.com/", Stores),
        new("Prime Gaming", "https://gaming.amazon.com/", Stores),
        new("Nintendo eShop", "https://www.nintendo.com/store/", Stores),
        new("PlayStation Store", "https://store.playstation.com/", Stores),

        new("gg.deals", "https://gg.deals/", Deals),
        new("IsThereAnyDeal", "https://isthereanydeal.com/", Deals),
        new("CheapShark", "https://www.cheapshark.com/", Deals),
        new("SteamDB sales", "https://steamdb.info/sales/", Deals),
        new("AllKeyShop", "https://www.allkeyshop.com/", Deals),
        new("DLCompare", "https://www.dlcompare.com/", Deals),
        new("DekuDeals (Nintendo)", "https://www.dekudeals.com/", Deals),
        new("PSPrices (PlayStation)", "https://psprices.com/", Deals),
        new("Epic free games", "https://store.epicgames.com/free-games", Deals),
        new("Humble Bundles", "https://www.humblebundle.com/bundles", Deals),
        new("r/GameDeals", "https://www.reddit.com/r/GameDeals/", Deals),

        new("ProtonDB", "https://www.protondb.com/", Info),
        new("HowLongToBeat", "https://howlongtobeat.com/", Info),
        new("PCGamingWiki", "https://www.pcgamingwiki.com/", Info),
        new("Metacritic", "https://www.metacritic.com/game/", Info),
        new("OpenCritic", "https://opencritic.com/", Info),
        new("RAWG", "https://rawg.io/", Info),
        new("SteamDB", "https://steamdb.info/", Info),
        new("SteamGridDB", "https://www.steamgriddb.com/", Info),
        new("Steam Charts", "https://steamcharts.com/", Info),
        new("Lutris", "https://lutris.net/", Info),
        new("Are We Anti-Cheat Yet?", "https://areweanticheatyet.com/", Info)
    ];

    public static string GroupIcon(string group) => group switch { Stores => "builtin:store", Deals => "builtin:award", _ => "builtin:book" };

    public static string Domain(StoreSite site) => new Uri(site.Url).Host;

    /// <summary>Folder where the sites' own icons are kept (set at start-up).</summary>
    public static string? IconFolder { get; set; }

    /// <summary>The saved icon of a site (its own apple-touch-icon / favicon), or null until it has been fetched.</summary>
    public static string? IconPath(StoreSite site)
    {
        if (string.IsNullOrWhiteSpace(IconFolder))
            return null;
        var file = Path.Combine(IconFolder, Domain(site) + ".png");
        return File.Exists(file) ? file : null;
    }
}
