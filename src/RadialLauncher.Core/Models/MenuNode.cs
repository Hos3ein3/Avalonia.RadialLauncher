namespace RadialLauncher.Core.Models;

public sealed class MenuNode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string? IconPath { get; set; }
    public string? ShortcutKey { get; set; }
    public string? CustomColorHex { get; set; }
    public MenuNodeType Type { get; set; } = MenuNodeType.Category;
    public TileSize TileSize { get; set; } = TileSize.Auto;
    public int? MaxSlicesPerRing { get; set; }
    public bool IsEnabled { get; set; } = true;
    public AppItemDetails? AppDetails { get; set; }
    public List<MenuNode> Children { get; set; } = new();

    public MenuNode Clone() => new()
    {
        Id = Id,
        Name = Name,
        IconPath = IconPath,
        ShortcutKey = ShortcutKey,
        CustomColorHex = CustomColorHex,
        Type = Type,
        TileSize = TileSize,
        MaxSlicesPerRing = MaxSlicesPerRing,
        IsEnabled = IsEnabled,
        AppDetails = AppDetails?.Clone(),
        Children = Children.Select(c => c.Clone()).ToList()
    };
}
