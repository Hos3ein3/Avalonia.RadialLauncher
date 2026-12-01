namespace RadialLauncher.Core.Models;

/// <summary>
/// Controller behaviour while a particular game is running. Example: while "The Last of Us Part II" runs, the touchpad and
/// Start no longer do anything in the launcher, so a button press meant for the game never opens the menu.
/// It only applies while no menu is open; with a menu open the normal mapping is used so you can still navigate.
/// </summary>
public sealed class GameControllerProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New game profile";
    public bool Enabled { get; set; } = true;

    /// <summary>Process names of the game, separated by commas (with or without ".exe"), e.g. "tlou-ii, tlou-ii.exe".</summary>
    public string ProcessNames { get; set; } = string.Empty;

    /// <summary>The launcher ignores every button (except the open-menu chord) while the game runs.</summary>
    public bool IgnoreAllButtons { get; set; }

    /// <summary>Button (or stick direction) → action that replaces the normal mapping. "None" = ignore that button.</summary>
    public Dictionary<string, ControllerAction> Overrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public GameControllerProfile Clone() => new()
    {
        Id = Id,
        Name = Name,
        Enabled = Enabled,
        ProcessNames = ProcessNames,
        IgnoreAllButtons = IgnoreAllButtons,
        Overrides = new Dictionary<string, ControllerAction>(Overrides, StringComparer.OrdinalIgnoreCase)
    };

    public IReadOnlyList<string> ProcessList() => ProcessNames
        .Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(NormalizeProcessName)
        .Where(n => n.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    public static string NormalizeProcessName(string name)
    {
        var n = name.Trim();
        if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            n = n[..^4];
        return n;
    }

    /// <summary>First enabled profile whose game is running (names compared ignoring case and ".exe"; Linux truncates names to 15 characters).</summary>
    public static GameControllerProfile? FindActive(IEnumerable<GameControllerProfile> profiles, IReadOnlyCollection<string> runningProcessNames)
    {
        var running = runningProcessNames.Select(NormalizeProcessName).ToList();
        foreach (var profile in profiles.Where(p => p.Enabled))
        {
            foreach (var wanted in profile.ProcessList())
            {
                if (running.Any(r =>
                        r.Equals(wanted, StringComparison.OrdinalIgnoreCase) ||
                        (r.Length >= 15 && wanted.StartsWith(r, StringComparison.OrdinalIgnoreCase))))
                    return profile;
            }
        }

        return null;
    }
}
