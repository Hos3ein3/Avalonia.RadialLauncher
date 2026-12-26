using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Services;

/// <summary>
/// Which cards are waiting for information from the internet right now. A fetch marks the games / sites / lists it is working on
/// (<see cref="Begin"/>) and every card of the menu shows a small busy ring over itself until it is done. Keys: a game's
/// <see cref="GameInfoCache.KeyFor"/>, "site:{url}", "store" and "store:similar".
/// </summary>
public static class CardLoading
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, int> Counts = new(StringComparer.OrdinalIgnoreCase);

    public static event Action? Changed;

    public static bool Any { get { lock (Gate) return Counts.Count > 0; } }

    public static string GameKey(string name, string? steamAppId) => GameInfoCache.KeyFor(name, steamAppId);

    public static IDisposable Begin(params string[] keys) => Begin((IEnumerable<string>)keys);

    public static IDisposable Begin(IEnumerable<string> keys)
    {
        var list = keys.Where(k => !string.IsNullOrWhiteSpace(k)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        lock (Gate)
            foreach (var k in list)
                Counts[k] = Counts.GetValueOrDefault(k) + 1;
        Changed?.Invoke();
        return new Scope(list);
    }

    private static void End(List<string> keys)
    {
        lock (Gate)
            foreach (var k in keys)
                if (Counts.TryGetValue(k, out var n))
                {
                    if (n <= 1) Counts.Remove(k);
                    else Counts[k] = n - 1;
                }

        Changed?.Invoke();
    }

    private sealed class Scope(List<string> keys) : IDisposable
    {
        private int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
                End(keys);
        }
    }

    public static bool IsLoading(string? key)
    {
        if (string.IsNullOrEmpty(key))
            return false;
        lock (Gate)
            return Counts.ContainsKey(key);
    }

    /// <summary>The key a card is known by while loading: its own LoadKey, else (for games) the game information key.</summary>
    public static string? KeyOf(MenuNode node)
    {
        if (!string.IsNullOrEmpty(node.LoadKey))
            return node.LoadKey;
        return node.Type == MenuNodeType.App && GameInfoDisplay.IsGame(node) ? GameKey(node.Name, ProtonDbCache.SteamAppIdOf(node)) : null;
    }

    /// <summary>True while this card - or, for a folder of the Store, anything inside it - is loading.</summary>
    public static bool IsLoading(MenuNode node)
    {
        if (!Any)
            return false;
        if (IsLoading(KeyOf(node)))
            return true;
        return node.StoreSection && node.Type == MenuNodeType.Category && node.Children.Any(IsLoading);
    }
}
