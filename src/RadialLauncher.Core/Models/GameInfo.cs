namespace RadialLauncher.Core.Models;

/// <summary>What is known about a game: facts from RAWG and, for Steam games, the time played and last played from the Steam Web API.</summary>
public sealed class GameInfo
{
    public string Key { get; set; } = string.Empty;
    public int? RawgId { get; set; }
    public string? Released { get; set; }
    public double? Rating { get; set; }
    public int? Metacritic { get; set; }
    /// <summary>RAWG's average time players spend with the game, in hours.</summary>
    public int? AveragePlaytimeHours { get; set; }
    public string? Genres { get; set; }
    public string? Developers { get; set; }
    public string? Esrb { get; set; }
    public string? Website { get; set; }
    /// <summary>A short description (the first sentences of RAWG's text); empty string = RAWG has none.</summary>
    public string? Summary { get; set; }
    public int? PlayedMinutes { get; set; }
    public DateTime? LastPlayedUtc { get; set; }
    public DateTime FetchedUtc { get; set; } = DateTime.UtcNow;
    /// <summary>When RAWG was last asked about this game (also when it found nothing), so the 20 000 requests a month are not spent twice.</summary>
    public DateTime? RawgCheckedUtc { get; set; }
    public bool HasRawg => RawgId is not null;
}
