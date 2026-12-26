namespace RadialLauncher.Core.Models;

/// <summary>
/// A saved login for a launcher or application. The password is NOT part of this object: it lives encrypted in the credential vault
/// (never in menu.json, never in exports or diagnostics).
/// </summary>
public sealed class CredentialEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New login";
    /// <summary>Process names of the program (comma separated, e.g. "steam, steamwebhelper"). Used to know whose window is in front.</summary>
    public string Programs { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    /// <summary>What is typed: {USER}, {PASS}, {TAB}, {ENTER}, {SPACE}, {ESC}, {DELAY 500}, or any other text.</summary>
    public string Sequence { get; set; } = "{USER}{TAB}{PASS}{ENTER}";
    /// <summary>Offer to fill when the program comes to the front showing a sign-in window.</summary>
    public bool OfferWhenLoginAppears { get; set; } = true;
    /// <summary>Fill straight away without asking (only when the window title says it is a sign-in window).</summary>
    public bool FillWithoutAsking { get; set; }
    /// <summary>Words in the window title that mean "this is a sign-in window" (comma separated).</summary>
    public string WindowHints { get; set; } = "sign in, log in, login, sign-in, welcome";

    public IEnumerable<string> ProgramList() =>
        Programs.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ControllerRemapSettings.NormalizeProgram);

    public IEnumerable<string> HintList() =>
        WindowHints.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public bool MatchesProgram(string? program) =>
        !string.IsNullOrWhiteSpace(program) && ProgramList().Any(p => string.Equals(p, ControllerRemapSettings.NormalizeProgram(program), StringComparison.OrdinalIgnoreCase));

    public bool TitleLooksLikeSignIn(string? title) =>
        !string.IsNullOrWhiteSpace(title) && HintList().Any(h => title.Contains(h, StringComparison.OrdinalIgnoreCase));

    public CredentialEntry Clone() => (CredentialEntry)MemberwiseClone();
}

/// <summary>Starting points for the popular launchers. Programs and steps are best guesses: edit them if a launcher behaves differently.</summary>
public static class CredentialPresets
{
    /// <summary>Fixed id of the entry that holds your administrator (sudo) password, used to restart into another OS on Linux without a prompt.</summary>
    public static readonly Guid SystemPasswordId = Guid.Parse("c0de0000-0000-0000-0000-000000000001");

    public static CredentialEntry SystemPassword() => new()
    {
        Id = SystemPasswordId,
        Name = "Administrator password (sudo) - restart into another OS",
        Programs = string.Empty,
        OfferWhenLoginAppears = false
    };

    public static IReadOnlyList<CredentialEntry> All { get; } = new List<CredentialEntry>
    {
        new() { Name = "Steam", Programs = "steam, steamwebhelper", Sequence = "{USER}{TAB}{PASS}{ENTER}", WindowHints = "sign in, steam" },
        new() { Name = "Rockstar Games Launcher", Programs = "Launcher, SocialClubHelper, PlayGTAV", Sequence = "{USER}{TAB}{PASS}{ENTER}", WindowHints = "sign in, rockstar" },
        new() { Name = "Epic Games Launcher", Programs = "EpicGamesLauncher, EpicWebHelper", Sequence = "{USER}{ENTER}{DELAY 1500}{PASS}{ENTER}", WindowHints = "sign in, epic games" },
        new() { Name = "GOG Galaxy", Programs = "GalaxyClient", Sequence = "{USER}{TAB}{PASS}{ENTER}", WindowHints = "sign in, log in, gog" },
        new() { Name = "Ubisoft Connect", Programs = "UbisoftConnect, upc", Sequence = "{USER}{TAB}{PASS}{ENTER}", WindowHints = "sign in, log in, ubisoft" },
        new() { Name = "EA app", Programs = "EADesktop, EALauncher", Sequence = "{USER}{ENTER}{DELAY 1500}{PASS}{ENTER}", WindowHints = "sign in, log in, ea" },
        new() { Name = "Battle.net", Programs = "Battle.net, BlizzardError", Sequence = "{USER}{TAB}{PASS}{ENTER}", WindowHints = "log in, sign in, battle.net" },
        new() { Name = "Xbox app", Programs = "XboxPcApp, GamingServices", Sequence = "{USER}{ENTER}{DELAY 1500}{PASS}{ENTER}", WindowHints = "sign in, xbox" },
        new() { Name = "Custom application", Programs = string.Empty, Sequence = "{USER}{TAB}{PASS}{ENTER}" }
    };
}
