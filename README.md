# RadialLauncher

A controller-first launcher for **home-theater PCs and gaming desktops**: Windows, Linux (Bazzite, CachyOS, Ubuntu, …) and macOS. Open it with a hotkey, a remote or a gamepad button and launch games, apps, streaming services and system actions from a menu that looks like a PlayStation, Xbox, Steam or a classic radial menu. Built with **.NET 8** and **Avalonia 11**.

Everything in the app, including Settings, prompts and the on-screen keyboard, can be used with a controller alone.

---

## Highlights

### Menus and themes
- **13 console and launcher styles** plus the classic ones: PS5, PS4, PS3 (XMB), Xbox One, Xbox 360, Xbox app, Steam, Epic, GOG, EA, Battle.net, Rockstar, Ubisoft, and **Radial, Classic, Windows 8 Tiles, Carousel, Spotlight, Dock bar, Corner dock**.
- Cover art where the theme supports it (PS5, Xbox One, tiles, carousel, Steam-like themes); icons everywhere else. Each theme has its own animation, optional startup video and sound, and its own menu order.
- Theme, opacity, blur, UI scale, fonts per language and target screen are all in Settings.
- **Per-theme startup, loading and sounds**: at the end of each theme's tab (Settings → Themes) you can give that theme its own startup splash (video, picture or built-in animation), startup sound, loading screen, navigation sound (with preview) and looping background sound. Turning features on and the defaults live in Features & System; consoles and launchers default to their own animation, other themes to the RadialLauncher one.

### Controller everywhere
- D-pad / left stick to move, **A** to press, **B** to go back, **LB/RB** to switch tabs, right stick to scroll.
- **Controller mapper** (Settings → Controller): profiles, button, stick and trigger remapping, light bar colour, automatic profile per game, live view.
- **Virtual keyboard**: open it anywhere with a chord you choose (for example Share + a button); A on any text box opens it.
- Hints show the glyphs of the controller that is actually connected (PlayStation, Xbox, …) and the active profile.

### Built for a living-room setup
- **Gallery**: put pictures, sounds and videos in the Gallery folder and open them from the menu with the built-in picture viewer and media player (sound and video need the free [VLC](https://www.videolan.org/) installed).
- **Screen saver**: starts after the mouse, keyboard and controller have all been idle. Built-in animations (starfield, bubbles, big clock and every startup animation) or a picture slideshow, with clock, darkening, and "never during a game".
- **Startup splash**: image, sound, animation or video; **loading screen** after launching an app; **menu background sound** that loops while the menu is open and stops when it closes.
- **Task manager** with total RAM, CPU, GPU and network use, split into Consumption and Applications.
- **Restart into another OS** (Linux ↔ Windows) from the power menu, with an optional saved sudo password.
- **HTPC Guide** (Settings): step-by-step checklists to build a great HTPC on Linux (Bazzite/CachyOS), Windows and macOS.

### Saved logins for launchers
Steam, Epic, Rockstar and friends sign you out at random. Settings → Credentials stores a login per launcher or app in an **encrypted vault** (AES-GCM; the key lives in Windows DPAPI, the macOS Keychain, `secret-tool` or a `0600` file) and types it for you when the sign-in window appears. Passwords are never written to `menu.json`, exports or logs.

### Games and apps
- Launch types: executables, Flatpak, desktop entries and URLs, media actions, running apps, keyboard shortcuts, timers, focus modes, audio and display actions, OS restart, and gallery items.
- Game library import, per-game controller profiles, context-aware profiles, multiple user profiles.
- Menu editor with drag and drop, installed-apps picker, icon picker, test launch, import/export, and a list of built-in categories you can switch on or off per theme.

### Errors and diagnostics
If something goes wrong, a controller-friendly screen shows exactly what would be shared and lets you **send it to the developer** (a pre-filled GitHub issue; nothing is sent automatically). Logs are deleted after 10 days and kept under 25 MB.

### Updates
Settings → Updates checks GitHub releases, downloads the zip for your OS, installs it, restarts and **opens Settings once** after the update. How it works: [docs/UPDATER.md](docs/UPDATER.md). How to publish a release: [docs/UPDATING.md](docs/UPDATING.md).

---

## Media folders

Each feature keeps its own folder under `Assets/myMedia` (in your user data folder for installed builds), so uploads never mix. **Settings → Media** manages all of them: add files, create sub-folders, open the folder, delete files.

| Folder | Used for |
|---|---|
| `myMedia` | Startup splash images, sounds and videos, confirmation pages |
| `myMedia/gallery` | Gallery menu category (sub-folders become menu folders) |
| `myMedia/screensaver` | Screen saver slideshow pictures |
| `myMedia/themes` | Videos, pictures and sounds chosen for one theme (Settings → Themes) |
| `myMedia/menu-sound` | Background sound looped while the menu is open |

Uploads are kept outside the program folder, so updating the app never deletes them.

---

## Install

Download the zip for your OS from the [Releases](https://github.com/Hos3ein3/Avalonia.RadialLauncher/releases) page (`win-x64`, `linux-x64`, `osx-arm64`), unpack it somewhere you can write to, and run `RadialLauncher.App`. The app runs in the tray / background.

Open the menu with the shortcut you set in Settings, the controller chord (default **Back + Start**, or Share on PlayStation pads), or:

```bash
RadialLauncher.App --show      # open the menu
RadialLauncher.App --manage    # open Settings
```

On Wayland, global hotkeys are not available to apps: bind a desktop shortcut to `RadialLauncher.App --show`. See [docs/PLATFORM-NOTES.md](docs/PLATFORM-NOTES.md) for the known limits per desktop.

**Optional:** install [VLC](https://www.videolan.org/) for Gallery sound/video playback and startup videos.

---

## Build and run from source

Prerequisite: the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```bash
dotnet restore
dotnet build
dotnet test                                              # headless UI + unit tests
dotnet run --project src/RadialLauncher.App              # tray mode
dotnet run --project src/RadialLauncher.App -- --show    # open the menu
dotnet run --project src/RadialLauncher.App -- --manage  # open Settings
dotnet run --project src/RadialLauncher.App -- --dev     # developer mode
```

Project layout:

| Folder | What it holds |
|---|---|
| `src/RadialLauncher.App` | Avalonia UI: windows, controls, view models, services |
| `src/RadialLauncher.Core` | Models, settings, interfaces (no UI) |
| `src/RadialLauncher.Infrastructure` | Platform code: gamepad (SDL/evdev), launching, power menu, credentials vault, overlay and focus |
| `tests/RadialLauncher.Tests` | xUnit + Avalonia headless tests, including controller-navigation tests |
| `docs/` | [UPDATING.md](docs/UPDATING.md) (releases), [PLATFORM-NOTES.md](docs/PLATFORM-NOTES.md) (manual publish, overlay and focus notes) |

Every new window or dialog must be fully usable with a controller (register it with `DialogOverlay`) and have a test that drives it through `DialogOverlay.HandleButton`; see `tests/RadialLauncher.Tests/DialogControllerTests.cs`.

---

## Releasing

Raise `<Version>` in `src/RadialLauncher.App/RadialLauncher.App.csproj` (or run `scripts/bump-version.sh 1.0.12`), commit and push to `main`. GitHub Actions builds the Windows, Linux and macOS zips and publishes the release; installed apps offer the update. Details in [docs/UPDATING.md](docs/UPDATING.md).

---

## More documentation

- [feature-status.md](feature-status.md): what each feature does and how it is verified
- [docs/PLATFORM-NOTES.md](docs/PLATFORM-NOTES.md): manual publishing per OS, overlay and focus behaviour, what still needs real-hardware testing
- [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md): licenses of the libraries used

Settings, menus and the credentials vault live in your user data folder, not in the install folder, so updates keep them.
