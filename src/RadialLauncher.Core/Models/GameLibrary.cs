namespace RadialLauncher.Core.Models;

/// <summary>One game in the Game Library (found by a scanner or added by hand). Everything here can be edited.</summary>
public sealed class GameLibraryEntry
{
    /// <summary>Stable id, e.g. "steam:620" or "manual:3f2a…". Scans use it to update an entry instead of duplicating it.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Library key from <see cref="GameSources"/> ("steam", "heroic", "manual" ...).</summary>
    public string Source { get; set; } = GameSources.Manual;
    public string Name { get; set; } = string.Empty;
    public LaunchType LaunchType { get; set; } = LaunchType.Executable;
    public string Command { get; set; } = string.Empty;
    public string? Arguments { get; set; }
    public string? WorkingDirectory { get; set; }
    /// <summary>Cover / icon image (PNG or JPG).</summary>
    public string? ArtworkPath { get; set; }
    /// <summary>Small square icon and transparent logo (SteamGridDB), saved next to the cover.</summary>
    public string? IconPath { get; set; }
    public string? LogoPath { get; set; }
    /// <summary>The library's own id (Steam app id, Epic app name ...), used to look up artwork.</summary>
    public string? ExternalId { get; set; }
    public bool Hidden { get; set; }
    /// <summary>Set when the user changed this entry; later scans then keep their values.</summary>
    public bool UserEdited { get; set; }

    public GameLibraryEntry Clone() => new()
    {
        Id = Id,
        Source = Source,
        Name = Name,
        LaunchType = LaunchType,
        Command = Command,
        Arguments = Arguments,
        WorkingDirectory = WorkingDirectory,
        ArtworkPath = ArtworkPath,
        IconPath = IconPath,
        LogoPath = LogoPath,
        ExternalId = ExternalId,
        Hidden = Hidden,
        UserEdited = UserEdited
    };
}

public static class GameSources
{
    public const string Manual = "manual";

    public sealed record Source(string Key, string DisplayName, string Platforms);

    public static readonly IReadOnlyList<Source> All =
    [
        new("steam", "Steam", "Windows, Linux, macOS"),
        new("heroic", "Heroic (Epic / GOG / Amazon)", "Windows, Linux, macOS"),
        new("lutris", "Lutris", "Linux"),
        new("bottles", "Bottles", "Linux"),
        new("itch", "itch.io", "Windows, Linux, macOS"),
        new("epic", "Epic Games Launcher", "Windows"),
        new("gog", "GOG Galaxy", "Windows"),
        new("ubisoft", "Ubisoft Connect", "Windows"),
        new("ea", "EA app", "Windows"),
        new("rockstar", "Rockstar Games Launcher", "Windows")
    ];

    public static string DisplayName(string key) =>
        key == Manual ? "My games" : All.FirstOrDefault(s => s.Key == key)?.DisplayName ?? key;
}
