using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Core.Models;

/// <summary>One physical controller you gave a name and a colour (for example "PS5 white" and "PS5 black").</summary>
public sealed class ControllerIdentity
{
    public string Id { get; set; } = string.Empty;
    /// <summary>The name the system reports for it.</summary>
    public string DeviceName { get; set; } = string.Empty;
    /// <summary>Your name for it; empty = the system's name.</summary>
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#38BDF8";
    /// <summary>Show its name and status (battery, charging) in the menus.</summary>
    public bool ShowInMenus { get; set; } = true;
    public DateTime LastSeenUtc { get; set; } = DateTime.UtcNow;
    /// <summary>What the light bar of this controller does (PlayStation controllers only). Default = the launcher does not touch it.</summary>
    public LightbarMode LightbarMode { get; set; } = LightbarMode.Default;
    public string LightbarColorHex { get; set; } = "#2D7DFF";

    public ControllerIdentity Clone() => (ControllerIdentity)MemberwiseClone();
}

/// <summary>What the menus show for one controller right now.</summary>
public sealed record ControllerStatus(string Id, string Name, string ColorHex, bool Connected, int? BatteryPercent, bool IsCharging, bool ShowInMenus)
{
    public string Text => BatteryPercent is { } p ? $"{Name} {p}%{(IsCharging ? " ⚡" : string.Empty)}" : Connected ? Name : Name + " (not connected)";
}

public static class ControllerRoster
{
    /// <summary>True for DualSense / DualShock controllers, the ones with a light bar.</summary>
    public static bool IsPlayStationPad(string? deviceName)
    {
        var n = deviceName ?? string.Empty;
        return new[] { "dualsense", "dualshock", "ps5", "ps4", "playstation", "sony", "wireless controller" }.Any(x => n.Contains(x, StringComparison.OrdinalIgnoreCase))
               && !n.Contains("xbox", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"PS5" or "PS4" for the picture and the text; null for other controllers.</summary>
    public static string? PlayStationModel(string? deviceName)
    {
        if (!IsPlayStationPad(deviceName))
            return null;
        var n = deviceName ?? string.Empty;
        return n.Contains("dualsense", StringComparison.OrdinalIgnoreCase) || n.Contains("ps5", StringComparison.OrdinalIgnoreCase) ? "PS5" : "PS4";
    }

    public static readonly string[] Palette = { "#F8FAFC", "#1F2937", "#38BDF8", "#EF4444", "#22C55E", "#F59E0B", "#A855F7", "#EC4899" };

    /// <summary>Short device name: "DualSense Wireless Controller" → "DualSense".</summary>
    public static string ShortName(string device)
    {
        var d = (device ?? string.Empty).Trim();
        foreach (var junk in new[] { " Wireless Controller", " Controller", " Gamepad", " Wireless" })
            if (d.EndsWith(junk, StringComparison.OrdinalIgnoreCase) && d.Length > junk.Length)
                d = d[..^junk.Length];
        return string.IsNullOrWhiteSpace(d) ? "Controller" : d;
    }

    /// <summary>Adds the connected controllers that are not known yet (each with a fresh name and colour) and refreshes the known ones.</summary>
    public static List<ControllerIdentity> Merge(IReadOnlyList<ControllerIdentity>? known, IReadOnlyList<ControllerBatteryInfo> connected, DateTime? now = null)
    {
        var list = (known ?? new List<ControllerIdentity>()).Select(k => k.Clone()).ToList();
        var utc = now ?? DateTime.UtcNow;
        foreach (var c in connected)
        {
            var id = string.IsNullOrWhiteSpace(c.Id) ? "slot:" + c.Name + ":1" : c.Id;
            var entry = list.FirstOrDefault(k => k.Id == id);
            if (entry is null)
            {
                var sameModel = list.Count(k => string.Equals(k.DeviceName, c.Name, StringComparison.OrdinalIgnoreCase));
                entry = new ControllerIdentity
                {
                    Id = id,
                    DeviceName = c.Name,
                    Name = sameModel > 0 ? $"{ShortName(c.Name)} {sameModel + 1}" : string.Empty,
                    ColorHex = Palette[list.Count % Palette.Length]
                };
                list.Add(entry);
            }

            entry.DeviceName = c.Name;
            entry.LastSeenUtc = utc;
        }

        return list;
    }

    public static string DisplayName(ControllerIdentity i) => string.IsNullOrWhiteSpace(i.Name) ? ShortName(i.DeviceName) : i.Name.Trim();

    /// <summary>The list the menus and the Settings page use: every known controller, connected ones first.</summary>
    public static List<ControllerStatus> Status(IReadOnlyList<ControllerIdentity>? known, IReadOnlyList<ControllerBatteryInfo> connected)
    {
        var merged = Merge(known, connected);
        var live = connected.ToDictionary(c => string.IsNullOrWhiteSpace(c.Id) ? "slot:" + c.Name + ":1" : c.Id, c => c, StringComparer.Ordinal);
        return merged
            .Select(i => live.TryGetValue(i.Id, out var c)
                ? new ControllerStatus(i.Id, DisplayName(i), i.ColorHex, true, c.BatteryPercent, c.IsCharging, i.ShowInMenus)
                : new ControllerStatus(i.Id, DisplayName(i), i.ColorHex, false, null, false, i.ShowInMenus))
            .OrderByDescending(s => s.Connected)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
