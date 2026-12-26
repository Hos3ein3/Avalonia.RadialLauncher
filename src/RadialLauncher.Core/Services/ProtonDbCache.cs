using System.Text.Json;
using System.Text.RegularExpressions;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

/// <summary>ProtonDB ratings (how well a Windows game runs on Linux through Proton), remembered between runs so menus can show them at once.</summary>
public static class ProtonDbCache
{
    private static readonly object Gate = new();
    private static Dictionary<string, string> _tiers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The ratings ProtonDB uses, best first.</summary>
    public static readonly string[] Tiers = ["native", "platinum", "gold", "silver", "bronze", "borked", "pending"];

    public static string? TierFor(string? steamAppId)
    {
        if (string.IsNullOrWhiteSpace(steamAppId))
            return null;
        lock (Gate)
            return _tiers.TryGetValue(steamAppId.Trim(), out var t) ? t : null;
    }

    public static string? TierFor(MenuNode node) => TierFor(SteamAppIdOf(node));

    public static void Set(string steamAppId, string tier)
    {
        lock (Gate)
            _tiers[steamAppId.Trim()] = tier.Trim().ToLowerInvariant();
    }

    public static void Clear()
    {
        lock (Gate)
            _tiers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public static int Count { get { lock (Gate) return _tiers.Count; } }

    public static void Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return;
            var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
            if (data is null)
                return;
            lock (Gate)
                _tiers = new Dictionary<string, string>(data, StringComparer.OrdinalIgnoreCase);
        }
        catch { }
    }

    public static void Save(string path)
    {
        try
        {
            Dictionary<string, string> copy;
            lock (Gate)
                copy = new Dictionary<string, string>(_tiers);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(copy));
        }
        catch { }
    }

    private static readonly Regex SteamUri = new(@"steam://(?:rungameid|run|launch|nav/games/details)/(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The Steam app id of an item that launches a Steam game (steam://rungameid/620), or null.</summary>
    public static string? SteamAppIdOf(MenuNode? node)
    {
        if (!string.IsNullOrWhiteSpace(node?.SteamAppIdHint))
            return node.SteamAppIdHint;
        var cmd = node?.AppDetails?.Command;
        if (string.IsNullOrWhiteSpace(cmd))
            return null;
        var m = SteamUri.Match(cmd);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>The wording shown on a tile for a rating.</summary>
    public static string Label(string tier) => tier.ToLowerInvariant() switch
    {
        "native" => "Native",
        "platinum" => "Platinum",
        "gold" => "Gold",
        "silver" => "Silver",
        "bronze" => "Bronze",
        "borked" => "Borked",
        "pending" => "Pending",
        _ => tier
    };
}
