namespace RadialLauncher.Core.Models;

/// <summary>
/// Remembers the order of icons / folders as "parent id → ordered child ids" so the same menu can be shown in a
/// different order per theme (style) without duplicating the items themselves.
/// </summary>
public static class MenuOrderService
{
    public static Dictionary<string, List<string>> Extract(MenuNode root)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Walk(MenuNode node)
        {
            if (node.Children.Count == 0)
                return;
            result[node.Id.ToString("N")] = node.Children.Select(c => c.Id.ToString("N")).ToList();
            foreach (var child in node.Children)
                Walk(child);
        }

        Walk(root);
        return result;
    }

    /// <summary>Reorders children in place. Items missing from the stored order keep their relative order and go last.</summary>
    public static void Apply(MenuNode root, IReadOnlyDictionary<string, List<string>>? orders)
    {
        if (orders is null || orders.Count == 0)
            return;

        void Walk(MenuNode node)
        {
            if (node.Children.Count > 1 && orders.TryGetValue(node.Id.ToString("N"), out var ids))
            {
                var rank = new Dictionary<string, int>(StringComparer.Ordinal);
                for (var i = 0; i < ids.Count; i++)
                    rank.TryAdd(ids[i], i);
                node.Children = node.Children
                    .Select((c, i) => (c, i))
                    .OrderBy(x => rank.TryGetValue(x.c.Id.ToString("N"), out var r) ? r : int.MaxValue)
                    .ThenBy(x => x.i)
                    .Select(x => x.c)
                    .ToList();
            }

            foreach (var child in node.Children)
                Walk(child);
        }

        Walk(root);
    }

    public static Dictionary<string, Dictionary<string, List<string>>> CloneAll(IReadOnlyDictionary<string, Dictionary<string, List<string>>>? all) =>
        (all ?? new Dictionary<string, Dictionary<string, List<string>>>())
            .ToDictionary(
                kv => kv.Key,
                kv => kv.Value.ToDictionary(p => p.Key, p => new List<string>(p.Value), StringComparer.Ordinal),
                StringComparer.Ordinal);

    /// <summary>The key used for a theme; Auto has no order of its own.</summary>
    public static string? StyleKey(MenuStyleMode style) => style == MenuStyleMode.Auto ? null : style.ToString();
}
