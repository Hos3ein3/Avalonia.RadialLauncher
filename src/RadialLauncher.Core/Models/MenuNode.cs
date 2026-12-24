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
        Type = Type,
        TileSize = TileSize,
        MaxSlicesPerRing = MaxSlicesPerRing,
        IsEnabled = IsEnabled,
        IsSystemPlaceholder = IsSystemPlaceholder,
        AppDetails = AppDetails?.Clone(),
        Children = Children.Select(c => c.Clone()).ToList()
    };
}
