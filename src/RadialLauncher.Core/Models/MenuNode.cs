namespace RadialLauncher.Core.Models;

public sealed class MenuNode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string? IconPath { get; set; }
    public string? ShortcutKey { get; set; }
    public string? CustomColorHex { get; set; }
    /// <summary>Picture shown on this item's tile / poster in themes that support cover art (consoles and launchers).</summary>
    public string? CoverArtPath { get; set; }
    /// <summary>A transparent logo picture shown on the cover instead of the name (from SteamGridDB). Empty = the default look (the name).</summary>
    public string? LogoPath { get; set; }
    /// <summary>A price tag drawn on the tile (Store items); set when the menu is built, not saved.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? PriceBadge { get; set; }
    /// <summary>Extra lines about the item (Store prices); set when the menu is built, not saved.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? InfoText { get; set; }
    /// <summary>"-80%" on a Store tile, and whether the game is at (or very near) its lowest price ever; set when the menu is built, not saved.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? DiscountBadge { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HistoricalLow { get; set; }
    /// <summary>The Steam app id of a Store game (its command is a gg.deals page, so the id cannot be read from it); set when the menu is built, not saved.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? SteamAppIdHint { get; set; }
    /// <summary>A game of the Store (so "Read more" is offered); set when the menu is built, not saved.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool StoreGame { get; set; }
    /// <summary>The Store category and everything inside it (the Refresh button and hint belong to it); set when the menu is built, not saved.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool StoreSection { get; set; }
    /// <summary>The key this card shows a loading ring under while its information is fetched; set when the menu is built, not saved.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string? LoadKey { get; set; }
    public MenuNodeType Type { get; set; } = MenuNodeType.Category;
    public TileSize TileSize { get; set; } = TileSize.Auto;
    public int? MaxSlicesPerRing { get; set; }
    public bool IsEnabled { get; set; } = true;
    public AppItemDetails? AppDetails { get; set; }
    public List<MenuNode> Children { get; set; } = new();

    /// <summary>
    /// True for a stand-in for one of the built-in system categories (Recent, Media, Running, Timer, Present, Devices, Power).
    /// It only marks the position of that category in the menu; the real content is filled in when the menu opens.
    /// </summary>
    public bool IsSystemPlaceholder { get; set; }

    public MenuNode Clone() => new()
    {
        Id = Id,
        Name = Name,
        IconPath = IconPath,
        ShortcutKey = ShortcutKey,
        CustomColorHex = CustomColorHex,
        CoverArtPath = CoverArtPath,
        LogoPath = LogoPath,
        PriceBadge = PriceBadge,
        InfoText = InfoText,
        DiscountBadge = DiscountBadge,
        HistoricalLow = HistoricalLow,
        SteamAppIdHint = SteamAppIdHint,
        StoreGame = StoreGame,
        StoreSection = StoreSection,
        LoadKey = LoadKey,
        Type = Type,
        TileSize = TileSize,
        MaxSlicesPerRing = MaxSlicesPerRing,
        IsEnabled = IsEnabled,
        IsSystemPlaceholder = IsSystemPlaceholder,
        AppDetails = AppDetails?.Clone(),
        Children = Children.Select(c => c.Clone()).ToList()
    };
}
