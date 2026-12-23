using System.Text.Json.Serialization;

namespace RadialLauncher.Core.Models;

public sealed class MenuConfig
{
    public const int CurrentSchemaVersion = 2;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public string Version { get; set; } = "0.00.000";

    public bool ReduceAnimation
    {
        get => Settings.ReduceAnimation;
        set => Settings.ReduceAnimation = value;
    }

    public AppSettings Settings { get; set; } = new();

    public MenuNode Root { get; set; } = new()
    {
        Id = Guid.Empty,
        Name = "Home",
        Type = MenuNodeType.Category
    };

    public List<MenuProfile> Profiles { get; set; } = new();

    /// <summary>Games found by the library scanners plus the ones added by hand.</summary>
    public List<GameLibraryEntry> GameLibrary { get; set; } = new();

    /// <summary>Per-theme order of icons / folders: style key → parent id → ordered child ids. Used when <see cref="AppSettings.MenuOrderPerTheme"/> is on.</summary>
    public Dictionary<string, Dictionary<string, List<string>>> StyleMenuOrders { get; set; } = new();

    [JsonIgnore]
    public bool IsLegacyV1 => SchemaVersion < CurrentSchemaVersion;

    public MenuConfig Clone() => new()
    {
        SchemaVersion = SchemaVersion,
        Version = Version,
        Settings = Settings.Clone(),
        Root = Root.Clone(),
        Profiles = Profiles.Select(p => p.Clone()).ToList(),
        GameLibrary = GameLibrary.Select(g => g.Clone()).ToList(),
        StyleMenuOrders = MenuOrderService.CloneAll(StyleMenuOrders)
    };

    public string IncrementVersion()
    {
        Version = FormatNextVersion(Version);
        return Version;
    }

    public static string FormatNextVersion(string? current)
    {
        var major = 0;
        var minor = 0;
        var patch = 0;

        if (!string.IsNullOrWhiteSpace(current))
        {
            var parts = current.Trim().Split('.');
            if (parts.Length == 3 &&
                int.TryParse(parts[0], out var parsedMajor) && parsedMajor >= 0 &&
                int.TryParse(parts[1], out var parsedMinor) && parsedMinor >= 0 &&
                int.TryParse(parts[2], out var parsedPatch) && parsedPatch >= 0)
            {
                major = parsedMajor;
                minor = parsedMinor;
                patch = parsedPatch;
            }
        }

        patch++;
        if (patch >= 1000)
        {
            patch = 0;
            minor++;
            if (minor >= 100)
            {
                minor = 0;
                major++;
            }
        }

        return $"{major}.{minor:00}.{patch:000}";
    }
}
