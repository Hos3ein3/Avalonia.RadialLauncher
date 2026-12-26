using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Services;

/// <summary>The game information to show for a menu item (nothing when it is no game, has no information, or the setting is off).</summary>
public static class GameInfoDisplay
{
    private static HashSet<string> _libraryNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names of the games in the library (set when a menu is loaded), so their items count as games.</summary>
    public static IReadOnlyCollection<string> LibraryNames => _libraryNames;

    public static void SetLibrary(IEnumerable<string> names) => _libraryNames = new HashSet<string>(names.Where(n => !string.IsNullOrWhiteSpace(n)), StringComparer.OrdinalIgnoreCase);

    /// <summary>True for items that are games: library games, Steam games, Store games and anything with game information. They get "Read more".</summary>
    public static bool IsGame(MenuNode? node) =>
        node is { Type: MenuNodeType.App }
        && (node.StoreGame || ProtonDbCache.SteamAppIdOf(node) is not null || _libraryNames.Contains(node.Name) || GameInfoCache.Get(node) is not null);

    private static bool Enabled => InputDeviceTracker.LatestSettings?.ShowGameInfo != false;

    public static string? Headline(MenuNode? node)
    {
        if (!Enabled || GameInfoCache.Get(node) is not { } info)
            return null;
        var text = GameInfoText.Headline(info);
        return text.Length == 0 ? null : text;
    }

    public static string? Detail(MenuNode? node)
    {
        var facts = Enabled && GameInfoCache.Get(node) is { } info && GameInfoText.Detail(info) is { Length: > 0 } t ? t : null;
        if (node is { InfoText.Length: > 0 })
            return facts is null ? node.InfoText : node.InfoText + "\n" + facts;       // Store prices, then what RAWG knows
        return facts;
    }

    /// <summary>The short description of the game (RAWG), or null.</summary>
    public static string? Summary(MenuNode? node) =>
        Enabled && GameInfoCache.Get(node) is { Summary: { Length: > 0 } text } ? text : null;

    /// <summary>Two lines: what the game is, and the numbers about it. Null when there is nothing to show.</summary>
    public static string? Both(MenuNode? node)
    {
        var h = Headline(node);
        var d = Detail(node);
        return h is null ? d : d is null ? h : h + "\n" + d;
    }
}
