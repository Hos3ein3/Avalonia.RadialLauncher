using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Controls;

/// <summary>The small ProtonDB rating label (Platinum, Gold ...) drawn in a corner of a Steam game's tile.</summary>
public static class ProtonBadge
{
    public static Color ColorFor(string tier) => tier.ToLowerInvariant() switch
    {
        "native" => Color.Parse("#2FBF71"),
        "platinum" => Color.Parse("#B7C9DD"),
        "gold" => Color.Parse("#D9B93A"),
        "silver" => Color.Parse("#A9AFB6"),
        "bronze" => Color.Parse("#CD7F32"),
        "borked" => Color.Parse("#E5484D"),
        _ => Color.Parse("#6B7280")
    };

    /// <summary>The icon of a rating (all from the built-in set).</summary>
    public static string IconFor(string tier) => tier.ToLowerInvariant() switch
    {
        "native" => "builtin:os_linux",
        "platinum" => "builtin:crown",
        "gold" => "builtin:trophy",
        "silver" or "bronze" => "builtin:award",
        "borked" => "builtin:bug",
        _ => "builtin:clock"
    };

    /// <summary>The rating as a small round badge: an icon on the rating's colour. Null when it is no Steam game, has no rating yet, or the labels are off.</summary>
    public static Control? For(MenuNode node, AppSettings? settings, double scale = 1.0)
    {
        if (settings is { ShowProtonDbBadges: false } || ProtonDbCache.TierFor(node) is not { } tier)
            return null;
        var back = ColorFor(tier);
        var light = (back.R * 0.299) + (back.G * 0.587) + (back.B * 0.114) > 150;
        var size = 28 * scale;
        var badge = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(back),
            BorderBrush = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)),
            BorderThickness = new Thickness(1.5),
            Margin = new Thickness(6),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            IsHitTestVisible = true,
            Child = new PathIcon
            {
                Data = BuiltInIcons.GetGeometry(IconFor(tier)),
                Width = size * 0.56,
                Height = size * 0.56,
                Foreground = light ? Brushes.Black : Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        ToolTip.SetTip(badge, $"ProtonDB: {ProtonDbCache.Label(tier)} - how well this game runs on Linux with Proton");
        return badge;
    }

    private static Border Pill(string text, string color, double scale, bool dark = false) => new()
    {
        Background = new SolidColorBrush(Color.Parse(color)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)),
        BorderThickness = new Thickness(1.5),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(8 * scale, 3 * scale),
        Child = new TextBlock { Text = text, FontSize = 12 * scale, FontWeight = FontWeight.Bold, Foreground = dark ? Brushes.Black : Brushes.White }
    };

    /// <summary>
    /// A Store item's tags in one column in the bottom-right corner (the price lowest, the discount "-80%" above it and a gold "LOW" when it is at its
    /// lowest price ever above that), so they never cover each other, whatever the size of the tile.
    /// </summary>
    public static Control? PriceTag(MenuNode node, double scale = 1.0)
    {
        if (string.IsNullOrWhiteSpace(node.PriceBadge) && string.IsNullOrWhiteSpace(node.DiscountBadge) && !node.HistoricalLow)
            return null;
        scale = Math.Clamp(scale, 0.7, 1.0);
        var column = new StackPanel { Orientation = Orientation.Vertical, Spacing = 3, Margin = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
        if (node.HistoricalLow)
            column.Children.Add(Pill("★ LOW", "#EAB308", scale, dark: true));
        if (!string.IsNullOrWhiteSpace(node.DiscountBadge))
            column.Children.Add(Pill(node.DiscountBadge, "#DC2626", scale));
        if (!string.IsNullOrWhiteSpace(node.PriceBadge))
            column.Children.Add(Pill(node.PriceBadge, "#16A34A", scale));
        foreach (var pill in column.Children.OfType<Border>())
            pill.HorizontalAlignment = HorizontalAlignment.Right;
        return column;
    }

    /// <summary>Puts the ProtonDB badge (and a Store item's price tag) over the tile's own content (the tile keeps working as before).</summary>
    public static void AddTo(Border tile, MenuNode node, AppSettings? settings, double scale = 1.0)
    {
        var badge = For(node, settings, scale);
        var price = PriceTag(node, scale);
        var loadable = CardLoading.KeyOf(node) is not null || (node.StoreSection && node.Type == MenuNodeType.Category);
        if ((badge is null && price is null && !loadable) || tile.Child is null)
            return;
        var old = tile.Child;
        tile.Child = null;
        var grid = new Grid { Children = { old } };
        if (badge is not null) grid.Children.Add(badge);
        if (price is not null) grid.Children.Add(price);
        if (loadable) grid.Children.Add(new CardLoadingOverlay(node));       // a busy ring while this card's information is being fetched
        tile.Child = grid;
    }
}
