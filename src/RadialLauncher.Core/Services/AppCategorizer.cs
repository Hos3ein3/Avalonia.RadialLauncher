using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

/// <summary>One program or game found by "Scan this computer", with the category it is suggested for.</summary>
public sealed class ScanSuggestion
{
    public string Category { get; init; } = AppCategorizer.Other;
    public string Name { get; init; } = string.Empty;
    public LaunchType LaunchType { get; init; } = LaunchType.Executable;
    public string Command { get; init; } = string.Empty;
    public string? Arguments { get; init; }
    public string? IconPath { get; init; }
    public string? Source { get; init; }
    public bool Selected { get; set; }
}

/// <summary>Sorts what a scan finds into a handful of menu categories (by the desktop file's own categories where there are some, else by name).</summary>
public static class AppCategorizer
{
    public const string Games = "Games";
    public const string Launchers = "Launchers & stores";
    public const string Browsers = "Browsers";
    public const string Media = "Media & streaming";
    public const string Social = "Chat & social";
    public const string Creative = "Creative";
    public const string Development = "Development";
    public const string Office = "Office & productivity";
    public const string System = "System & utilities";
    public const string Other = "Other";

    /// <summary>Display order, and the icon of the menu category that is created.</summary>
    public static IReadOnlyList<(string Name, string Icon)> All { get; } =
    [
        (Games, "builtin:games"), (Launchers, "builtin:store"), (Browsers, "builtin:browser"), (Media, "builtin:video"),
        (Social, "builtin:chat"), (Creative, "builtin:palette"), (Development, "builtin:code"), (Office, "builtin:briefcase"),
        (System, "builtin:settings"), (Other, "builtin:apps")
    ];

    public static string IconFor(string category) => All.FirstOrDefault(c => c.Name == category).Icon ?? "builtin:apps";

    /// <summary>Categories ticked by default; system tools and unknown programs are left for the person to opt into.</summary>
    public static bool SelectedByDefault(string category) => category is not (System or Other);

    private static readonly string[] LauncherWords =
    [
        "steam", "epic games", "gog galaxy", "battle.net", "ubisoft connect", "uplay", "ea app", "origin", "rockstar games launcher",
        "heroic", "lutris", "bottles", "itch", "playnite", "riot client", "minecraft launcher", "xbox", "geforce experience", "nvidia app",
        "amazon games", "prism launcher", "retroarch", "emulationstation", "pegasus", "cemu", "yuzu", "ryujinx", "pcsx2", "rpcs3", "ppsspp", "duckstation"
    ];

    private static readonly (string Category, string[] Words)[] Rules =
    [
        (Browsers, ["chrome", "chromium", "firefox", "edge", "brave", "opera", "vivaldi", "safari", "tor browser", "zen browser", "librewolf", "waterfox", "floorp"]),
        (Social, ["discord", "telegram", "whatsapp", "slack", "teams", "zoom", "skype", "signal", "messenger", "thunderbird", "outlook", "mail", "element", "viber", "facetime", "twitch"]),
        (Media, ["vlc", "spotify", "kodi", "plex", "netflix", "youtube", "mpv", "itunes", "music", "tv", "prime video", "disney", "jellyfin", "emby", "media player", "podcasts", "stremio", "crunchyroll", "hbo", "apple tv", "deezer", "tidal", "celluloid", "totem", "rhythmbox", "haruna", "smplayer", "movies"]),
        (Creative, ["photoshop", "illustrator", "premiere", "after effects", "lightroom", "gimp", "blender", "krita", "inkscape", "davinci", "audacity", "figma", "obs", "paint", "affinity", "darktable", "kdenlive", "shotcut", "handbrake", "ableton", "fl studio", "reaper", "ardour", "lmms", "photos"]),
        (Development, ["visual studio", "vscode", "code", "intellij", "pycharm", "rider", "webstorm", "clion", "android studio", "xcode", "terminal", "powershell", "command prompt", "cmd", "git", "docker", "postman", "sublime", "notepad++", "vim", "emacs", "konsole", "gnome-terminal", "wsl", "putty", "winscp", "filezilla", "dbeaver", "unity hub", "godot", "unreal"]),
        (Office, ["word", "excel", "powerpoint", "onenote", "libreoffice", "writer", "calc", "impress", "notion", "obsidian", "acrobat", "pdf", "evernote", "onlyoffice", "wps", "okular", "evince", "calendar", "todo", "keep", "access", "publisher"]),
        (System, ["settings", "control panel", "task manager", "calculator", "notepad", "explorer", "files", "uninstall", "update", "terminal", "disk", "system", "monitor", "registry", "device manager", "defender", "backup", "recovery", "bluetooth", "network", "printer", "snipping", "character map", "magnifier", "narrator", "run", "about", "driver", "nvidia control", "radeon", "task scheduler", "services", "event viewer", "remote desktop", "winver", "clock", "weather", "maps", "camera", "store"])
    ];

    /// <summary>Suggests a category for an entry. <paramref name="hint"/> is the desktop file's Categories= text (Linux) when there is one.</summary>
    public static string Classify(string name, string? command = null, string? hint = null)
    {
        var n = (name ?? string.Empty).ToLowerInvariant();
        if (LauncherWords.Any(w => ContainsWord(n, w)))
            return Launchers;

        if (!string.IsNullOrWhiteSpace(hint))
        {
            var h = hint.ToLowerInvariant();
            if (h.Contains("game")) return Games;
            if (h.Contains("webbrowser")) return Browsers;
            if (h.Contains("instantmessaging") || h.Contains("chat") || h.Contains("email") || h.Contains("ircclient") || h.Contains("videoconference")) return Social;
            if (h.Contains("audio") || h.Contains("video") || h.Contains("player") || h.Contains("tv")) return Media;
            if (h.Contains("graphics") || h.Contains("photography") || h.Contains("2dgraphics") || h.Contains("3dgraphics")) return Creative;
            if (h.Contains("development") || h.Contains("ide") || h.Contains("terminalemulator")) return Development;
            if (h.Contains("office") || h.Contains("wordprocessor") || h.Contains("spreadsheet") || h.Contains("presentation")) return Office;
            if (h.Contains("settings") || h.Contains("system") || h.Contains("utility") || h.Contains("filemanager")) return System;
        }

        foreach (var (category, words) in Rules)
            if (words.Any(w => ContainsWord(n, w)))
                return category;
        return Other;
    }

    /// <summary>True when <paramref name="word"/> appears in the text as a whole word (so "code" does not match "decoder", "tv" not "settv").</summary>
    private static bool ContainsWord(string text, string word)
    {
        var from = 0;
        while (true)
        {
            var i = text.IndexOf(word, from, StringComparison.Ordinal);
            if (i < 0)
                return false;
            var before = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
            var end = i + word.Length;
            var after = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            if (before && after)
                return true;
            from = i + 1;
        }
    }
}
