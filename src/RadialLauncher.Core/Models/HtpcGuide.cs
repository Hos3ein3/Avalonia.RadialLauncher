namespace RadialLauncher.Core.Models;

public sealed record HtpcApp(string Name, string What, string Url, string? InstallCommand = null);
public sealed record HtpcStep(string Id, string Title, string Detail, string? Command = null, string? Url = null);
/// <summary>A tool or tweak. <see cref="Action"/> "install-sdl2" runs the launcher's own SDL2 installer.</summary>
public sealed record HtpcTool(string Name, string What, string? Url = null, string? Command = null, string? Action = null);
public sealed record HtpcOsGuide(string Key, string Title, string Intro, IReadOnlyList<HtpcStep> Steps, IReadOnlyList<HtpcApp> Apps, IReadOnlyList<HtpcTool> Tools, IReadOnlyList<string> LauncherTips);

/// <summary>The built-in HTPC (living-room PC) guide: what to install and set up on each operating system to get a console-like box.</summary>
public static class HtpcGuide
{
    public const string Linux = "linux";
    public const string Windows = "windows";
    public const string Mac = "mac";

    public static string KeyForCurrentOs() => OperatingSystem.IsWindows() ? Windows : OperatingSystem.IsMacOS() ? Mac : Linux;

    public static IReadOnlyList<HtpcOsGuide> All { get; } = new List<HtpcOsGuide> { BuildLinux(), BuildWindows(), BuildMac() };

    public static HtpcOsGuide For(string key) => All.FirstOrDefault(g => g.Key == key) ?? All[0];

    private static HtpcOsGuide BuildLinux() => new(
        Linux,
        "Bazzite / CachyOS / Linux",
        "Best choice for a console-like HTPC: boots straight into a game-ready desktop, updates itself, and runs Steam, Heroic and emulators with the latest drivers. " +
        "Bazzite (immutable Fedora, gaming-first, has a Steam Gaming Mode image) is the easiest; CachyOS (Arch-based, tuned kernel and packages) is the fastest to tinker with.",
        new HtpcStep[]
        {
            new("linux-os", "Pick the system image", "Bazzite: choose the Deck/HTPC image for your GPU (AMD/Intel or NVIDIA) so you boot into Steam Gaming Mode or a game-ready desktop. CachyOS: the KDE or GNOME installer is fine.", Url: "https://bazzite.gg"),
            new("linux-update", "Update everything once", "Bazzite updates itself; check Settings → System. On CachyOS run the update command below, then reboot.", Command: "sudo pacman -Syu"),
            new("linux-drivers", "Use the right GPU driver", "Bazzite ships AMD/Intel/NVIDIA drivers in the matching image. On CachyOS use the Hello app's driver installer (NVIDIA: the nvidia-open / nvidia packages)."),
            new("linux-autologin", "Automatic login and no sleep", "Settings → Users → Automatic login, and Power → turn off 'Automatic suspend' so the TV box stays reachable."),
            new("linux-flatpak", "Install your apps", "Use the app list below (Flatpak works on both Bazzite and CachyOS). Copy the install commands into a terminal."),
            new("linux-uinput", "Let RadialLauncher type and click", "The virtual keyboard, controller-to-mouse and saved-login typing use /dev/uinput. Add your user to the input group and allow uinput, then log out and in.", Command: "sudo usermod -aG input $USER"),
            new("linux-xdotool", "Install xdotool (X11 sessions)", "Needed for key shortcuts and for noticing which program is in front. On Wayland these features are limited; an X11 / Gamescope session is the most complete.", Command: "sudo pacman -S xdotool"),
            new("linux-keyring", "Install a keyring tool", "Lets RadialLauncher keep your saved logins in the system keyring (secret-tool). Bazzite already has it; on CachyOS:", Command: "sudo pacman -S libsecret"),
            new("linux-controller", "Pair your controller", "Bluetooth settings or USB. PS4/PS5 and Xbox pads work out of the box through SDL2; check Settings → Input & Controls → Controller support (SDL2)."),
            new("linux-autostart", "Start RadialLauncher with the PC", "Settings → Features & System → 'Launch RadialLauncher automatically' and 'Show the menu when RadialLauncher starts'."),
            new("linux-dualboot", "Dual boot with Windows (optional)", "Keep Windows for games that need it. Use Power → Restart into another OS in the menu; save your sudo password under Settings → Credentials so it does not ask each time.")
        },
        new HtpcApp[]
        {
            new("Steam", "Your PC game library, Steam Input and Big Picture.", "https://store.steampowered.com", "flatpak install -y flathub com.valvesoftware.Steam"),
            new("Heroic Games Launcher", "Epic, GOG and Amazon games without Windows.", "https://heroicgameslauncher.com", "flatpak install -y flathub com.heroicgameslauncher.hgl"),
            new("Lutris", "Everything else: Battle.net, EA, Ubisoft and emulators in one place.", "https://lutris.net", "flatpak install -y flathub net.lutris.Lutris"),
            new("Jellyfin Media Player", "Your own movie and TV library, remote friendly.", "https://jellyfin.org", "flatpak install -y flathub com.github.iwalton3.jellyfin-media-player"),
            new("Kodi", "The classic media centre: local files, add-ons, live TV.", "https://kodi.tv", "flatpak install -y flathub tv.kodi.Kodi"),
            new("Plex HTPC", "Plex's living-room app.", "https://www.plex.tv", "flatpak install -y flathub tv.plex.PlexHTPC"),
            new("Moonlight", "Stream games from another PC (use Sunshine on the host).", "https://moonlight-stream.org", "flatpak install -y flathub com.moonlight_stream.Moonlight"),
            new("Spotify", "Music.", "https://www.spotify.com", "flatpak install -y flathub com.spotify.Client"),
            new("MPV", "Light, fast video player for any file.", "https://mpv.io", "flatpak install -y flathub io.mpv.Mpv"),
            new("Firefox", "YouTube, Netflix and web apps (press F11 for full screen).", "https://www.mozilla.org/firefox", "flatpak install -y flathub org.mozilla.firefox")
        },
        new HtpcTool[]
        {
            new("SDL2 (controller support)", "Gives RadialLauncher rumble, battery, light bar and every controller type. Usually already installed.", Command: "sudo pacman -S sdl2"),
            new("ujust (Bazzite helper)", "Bazzite's menu of one-line setup tasks: drivers, Steam, emulators, Waydroid ...", Command: "ujust"),
            new("CachyOS gaming meta", "Installs Steam, Wine, Lutris and the gaming tweaks in one go.", Command: "sudo pacman -S cachyos-gaming-meta"),
            new("Gamescope session", "A console-like session that boots straight into Steam (Bazzite Deck image does this for you).", Url: "https://github.com/ValveSoftware/gamescope"),
            new("CEC / TV remote", "Control the PC with your TV remote through HDMI-CEC (needs a USB-CEC adapter such as Pulse-Eight).", Url: "https://www.pulse-eight.com")
        },
        new[]
        {
            "Settings → Controller: map the controller to keyboard and mouse per game, and open the virtual keyboard with a button combination.",
            "Settings → Features: turn on 'Hide taskbar', the Task manager and Games library for a console feel.",
            "Pick the PlayStation 5, Xbox or Steam Big Picture menu style under Settings → Themes."
        });

    private static HtpcOsGuide BuildWindows() => new(
        Windows,
        "Windows",
        "Best for the widest game support and every launcher. It needs the most tuning to feel like a console: remove the clutter, set auto-login, and let RadialLauncher be the front end.",
        new HtpcStep[]
        {
            new("win-install", "Clean install and updates", "Install Windows 11 (or 10) fresh, run Windows Update fully, then install your GPU driver from NVIDIA / AMD / Intel."),
            new("win-sdl2", "Install SDL2 for controllers", "Gives RadialLauncher every controller type (DualSense, DualShock 4, Switch Pro ...), rumble, battery and light bar. Use the button below."),
            new("win-debloat", "Debloat Windows (carefully)", "Make a restore point first. Use a trusted open-source tool (below) to remove ads, telemetry and pre-installed apps. Do not run scripts you have not read."),
            new("win-power", "Power: never sleep, high performance", "Settings → System → Power: Screen and sleep to 'Never' while plugged in; choose the Best performance mode."),
            new("win-autologin", "Automatic sign-in", "Press Win+R, type netplwiz, untick 'Users must enter a user name and password'. (Needs a local account or PIN-less setup.)", Command: "netplwiz"),
            new("win-startup", "Trim startup apps", "Task Manager → Startup apps: disable everything you do not need so the box boots straight to the launcher."),
            new("win-apps", "Install launchers and media apps", "See the app list below. Playnite can merge all your launchers into one library."),
            new("win-controller", "Controllers", "Xbox pads work directly. For PlayStation pads install SDL2 (above); if you use DS4Windows or Steam Input for the same pad, turn one of them off to avoid double input."),
            new("win-autostart", "Start RadialLauncher at sign-in", "Settings → Features & System: 'Launch automatically', 'Show the menu when RadialLauncher starts', and 'Hide the OS taskbar' for a clean console look."),
            new("win-dualboot", "Dual boot with Bazzite (optional)", "Power → Restart into another OS in the menu (asks for administrator rights once per restart).")
        },
        new HtpcApp[]
        {
            new("Steam", "Your PC game library and Big Picture.", "https://store.steampowered.com"),
            new("Playnite", "One library for Steam, Epic, GOG, EA, Ubisoft, Xbox and emulators.", "https://playnite.link"),
            new("Epic Games Launcher", "Epic store and free games.", "https://store.epicgames.com"),
            new("GOG Galaxy", "DRM-free games and library merging.", "https://www.gog.com/galaxy"),
            new("Jellyfin Media Player", "Your own movies and shows.", "https://jellyfin.org"),
            new("Kodi", "Media centre with add-ons.", "https://kodi.tv"),
            new("Plex HTPC", "Plex for the living room.", "https://www.plex.tv"),
            new("Moonlight + Sunshine", "Stream games from your main PC to the HTPC (or the other way round).", "https://moonlight-stream.org"),
            new("Spotify", "Music.", "https://www.spotify.com"),
            new("VLC / MPV", "Play anything.", "https://www.videolan.org"),
            new("Microsoft Edge / Chrome", "Netflix, YouTube, Disney+ (F11 for full screen).", "https://www.microsoft.com/edge")
        },
        new HtpcTool[]
        {
            new("Install SDL2 now", "Downloads SDL2.dll for RadialLauncher (the same as Input & Controls → Controller support).", Action: "install-sdl2"),
            new("Win11Debloat", "Open-source script that removes pre-installed apps and telemetry, with a clear list of what it changes.", Url: "https://github.com/Raphire/Win11Debloat"),
            new("WinUtil (Chris Titus)", "Open-source toolbox for tweaks, installs and updates.", Url: "https://github.com/ChrisTitusTech/winutil"),
            new("Pulse-Eight USB-CEC adapter", "Use the TV remote to control the PC.", Url: "https://www.pulse-eight.com"),
            new("Flirc", "Learn any IR remote as keyboard keys.", Url: "https://flirc.tv")
        },
        new[]
        {
            "Settings → Controller works like DS4Windows for every pad: per-game profiles by program name.",
            "Settings → Features: 'Hide taskbar' and the controller-friendly Task manager help a lot on Windows.",
            "Settings → Updates: automatic updates keep the box current without a keyboard."
        });

    private static HtpcOsGuide BuildMac() => new(
        Mac,
        "macOS",
        "Quiet, small and great for media (Plex, Jellyfin, Infuse, streaming). Game support is limited, so it works best as a media and streaming box with Moonlight for PC games.",
        new HtpcStep[]
        {
            new("mac-brew", "Install Homebrew", "The standard package manager for macOS; the next steps use it.", Url: "https://brew.sh"),
            new("mac-sdl2", "Install SDL2 for controllers", "Required on macOS for the full controller support in RadialLauncher.", Command: "brew install sdl2"),
            new("mac-permissions", "Grant permissions", "System Settings → Privacy & Security: Accessibility (shortcuts, virtual keyboard, saved logins) and Screen Recording (blur). The Permissions tab shows what is missing."),
            new("mac-sleep", "Keep it awake", "System Settings → Displays / Lock Screen / Energy: never sleep while on power; turn on 'Wake for network access'.", Command: "sudo pmset -a sleep 0"),
            new("mac-login", "Automatic login and launch", "System Settings → Users & Groups → Automatic login; then Features & System → 'Launch RadialLauncher automatically'."),
            new("mac-dock", "Clean screen", "Hide the Dock and menu bar (System Settings → Desktop & Dock / Control Centre) so the launcher fills the screen."),
            new("mac-apps", "Install your apps", "See the list below."),
            new("mac-controller", "Pair a controller", "Bluetooth settings (hold PS + Share / the Xbox pair button). RadialLauncher reads it through SDL2.")
        },
        new HtpcApp[]
        {
            new("Plex", "Your library and Plex's free streaming.", "https://www.plex.tv", "brew install --cask plex"),
            new("Jellyfin Media Player", "Self-hosted media.", "https://jellyfin.org"),
            new("Infuse", "Beautiful player for local and network files.", "https://firecore.com/infuse"),
            new("IINA", "Modern video player.", "https://iina.io", "brew install --cask iina"),
            new("VLC", "Plays anything.", "https://www.videolan.org", "brew install --cask vlc"),
            new("Moonlight", "Stream PC games from a Windows/Linux PC with Sunshine.", "https://moonlight-stream.org", "brew install --cask moonlight"),
            new("Steam", "Native macOS games only.", "https://store.steampowered.com", "brew install --cask steam"),
            new("Spotify", "Music.", "https://www.spotify.com", "brew install --cask spotify"),
            new("Kodi", "Media centre.", "https://kodi.tv", "brew install --cask kodi")
        },
        new HtpcTool[]
        {
            new("SDL2", "Controller support (rumble, battery, light bar).", Command: "brew install sdl2"),
            new("caffeinate", "Keeps the Mac awake from Terminal while something runs.", Command: "caffeinate -d"),
            new("Pulse-Eight USB-CEC adapter", "Use the TV remote with the Mac.", Url: "https://www.pulse-eight.com")
        },
        new[]
        {
            "macOS has no uinput: the virtual keyboard and controller mapper type through Accessibility, so grant that permission first.",
            "Use the Xbox or PlayStation 5 menu style and turn on 'Show the menu when RadialLauncher starts'."
        });
}
