# RadialLauncher — Feature Status & Documentation

_Last updated: 2026-12-26 | Target: `.NET 8.0` / `Avalonia 11.3.23` | Tests: **239 passed, 0 failed, 0 skipped**_

---

## How to Run with `--dev`

- **From source (`dotnet run`)**:
  ```bash
  dotnet run --project src/RadialLauncher.App -- --dev
  ```
- **Compiled binary (macOS / Linux)**:
  ```bash
  /Users/mohammadhosein/Development/RadialLauncher/src/RadialLauncher.App/bin/Debug/net8.0/RadialLauncher.App --dev
  ```
- **Compiled binary (Windows)**:
  ```powershell
  .\RadialLauncher.App.exe --dev
  ```

---

## 1. Core Launcher & Multi-OS `--show` Command
- **Status**: Implemented & Verified
- **How it works**:
  - `Program.cs` parses `--show` (`AppCommand.Show`) and `--dev` (`Program.IsDevLaunch`). Primary instances invoke `AppCoordinator.HandleCommandAsync(AppCommand.Show)` → `ShowRadialMenu()`, and secondary instances forward commands over `SingleInstanceService` (named pipes on Windows/macOS, Unix domain sockets on Linux).
  - `ShowRadialMenu()` dispatches to the active menu style (`Radial`, `Windows8Tiles`, `Spotlight`, `DockBar`, `Carousel`, or `Classic`) and brings the window to the foreground.

## 2. Menu Styles, UI Scaling & Fonts per Language
- **Status**: Implemented & Verified
- **How it works**:
  - 6 menu styles: **Radial**, **Classic**, **DockBar**, **Spotlight**, **Windows 8 Tiles**, and **Carousel** (see sections 12–13). The tray menu's *Menu Mode* lists all of them.
  - **UI Scale**: 50%–550% (`UiScalePercent`), plus **Font Scale**: 80%–200% (`FontScalePercent`). Optionally saved **per screen and per menu style** (section 12).
  - **Fonts per Language**: Separate **English / Latin Font** (`EnglishFontFamily`) and **Persian Font** (`PersianFontFamily`) pickers in Settings → **Appearance & Fonts**, applied dynamically to `AppFontFamily`. Both lists contain curated fonts plus every installed system font; the bundled **Vazirmatn** (OFL) is always the Arabic-script fallback, and the font chain contains both languages so mixed text always has glyphs (`ThemeService`, `AppFont`).
  - **Date & Time Display**: `ShowDateAndTime` with `ClockScalePercent` across all menu windows (`MenuClockHelper.AttachClock`).

## 3. Menu Editor, Script Launching & Confirmation Media
- **Status**: Implemented & Verified
- **Files**: `src/RadialLauncher.App/Views/ManageWindow.axaml`, `src/RadialLauncher.App/ViewModels/ManageViewModel.cs`, `src/RadialLauncher.Infrastructure/Launching/ProcessLaunchers.cs`, `src/RadialLauncher.App/Services/AppCoordinator.cs`
- **How it works**:
  - Full CRUD for **Apps**, **Categories**, **Scripts**, and **Keyboard Shortcuts**, with OS-specific **Launch Type** guides (`Direct`, `Flatpak`, `AppImage`, `Command/URL`).
  - **macOS `Run in Terminal`**: Scripts (such as `.py` and `.sh`) resolve their interpreter via `ScriptLaunchHelper.TryResolveUnixScript` and execute inside `Terminal.app` via `osascript` (`do script`).
  - **Ask Before Launching & Confirmation Pages Media**: Uses `ConfirmationImageAsset` (images/GIFs) and `ConfirmationSoundAsset` from `Assets/myMedia` inside `ShowLaunchConfirmationAsync` with crash-safe `try/catch` media loading and `%` background blur.

## 4. Key Binding & Interactive SVG Controller Maps (`ControllerMapView`)
- **Status**: Implemented & Verified
- **Files**: `ControllerMapView.axaml`, `ControllerMapViewModel.cs`, `ControllerMapCatalog.cs`, `ControllerMapperControl.axaml.cs`, `Assets/ControllerMaps/controllers.json`
- **How it works**:
  - Renders 11 real SVG controller overlays (`DualSense`, `DualShock 4`, `Xbox Series X|S`, `Xbox One`, `Xbox 360`, `Switch Pro`, `Switch Joy-Cons`, `Steam Deck`, `Steam Controller` with visible `LG`/`RG`, `Arcade Stick`, `Simple Gamepad`) with full-interior hit regions, `:pointerover` highlights, color themes, and per-controller profile saving.
  - **Mouse & Keyboard Mapping**: Customizable navigation keys (`NavUpKey`, `NavDownKey`, `NavLeftKey`, `NavRightKey`, `NavConfirmKey`, `NavBackKey`, `NavCloseKey`, `NavTabKey`).

## 5. Real Controller Listener, Gamepad Mouse Mode & On-Screen Keyboard
- **Status**: Implemented & Verified
- **Files**: `GamepadInputService.cs`, `SyntheticInputService.cs`, `OnScreenKeyboardWindow.axaml`, `MouseModeIndicatorWindow.axaml`, `InputHintsBar.axaml`
- **How it works**:
  - **Controller Listener**: Cross-platform listener supporting optional SDL2 `GameController` (macOS/Linux/Windows), XInput (Windows), and `/dev/input/js0` (Linux), with rumble (`SDL_GameControllerRumble` / XInput) and lightbar LED feedback (`SDL_GameControllerSetLED`).
  - **Device-Aware Hints & Battery Pill**: `InputHintsBar` switches between Keyboard/Mouse, Xbox, and PlayStation glyphs and shows laptop + multi-controller battery percentages (`BatteryStatusService`).
  - **Gamepad Mouse Mode + OSK**: Configurable chord (default `Back+Start`), stick cursor with deadzone/acceleration, scroll stick, OS input injection (`SendInput` / `/dev/uinput` / `CGEvent`), floating indicator, and controller-navigable On-Screen Keyboard (`EN`, `NL`, `IT`, `FA`).
  - **SDL2 installer** (`Sdl2InstallService`, I/O Devices tab): *Install SDL2 with Homebrew* (macOS), *Download SDL2.dll* (Windows, SDL 2.30.9 next to the app or in the app-data folder), or the system package manager through `pkexec` (apt / dnf / pacman / zypper / `rpm-ostree` on immutable distros). The backend shows `None` until the gamepad is enabled and SDL2 (or a fallback) is available.

## 6. Platform Permissions, Focus/Fullscreen Handling & Accessibility
- **Status**: Implemented & Verified
- **Files**: `PermissionService.cs`, `WindowFocusHelper.cs`, `NarrationService.cs`
- **How it works**:
  - **Permissions Tab** (all OSes): Linux `/dev/input/*` & `/dev/uinput` + copyable udev rule, macOS `AXIsProcessTrusted` & `IOHIDCheckAccess` + System Settings buttons, Windows UIPI elevation check.
  - **Menu Display Tab**: `AlwaysOnTop`, `ActivationFallback` (`Notification`/`Tray`/`None`), `WarnOnFullscreenGame` (non-invasive foreground monitor-bounds check), and **Test show menu in 5 seconds**.
  - **Accessibility Tab**: Live-restorable **High Contrast** theme, Okabe-Ito **Color-Blind Accent** presets (now updates `FluentTheme.Palettes` live — no restart needed), `FontScalePercent`, `SoundVolumePercent`, **Reduced Motion**, and OS TTS **Narration** (`System.Speech` / `say` / `spd-say`).

## 7. Settings Tabs Restructure
- **Status**: Implemented & Verified
- **Files**: `src/RadialLauncher.App/Views/ManageWindow.axaml`
- **How it works**:
  - Settings are split into dedicated tabs, in this order: **Appearance & Fonts**, **Themes** (one sub-tab per menu style), **Accessibility**, **Menu Display**, **Media**, **Smart Profiles**, **Features & System**, **I/O Devices**, **Gamepad Mouse**, **Predefined Shortcuts**, **Permissions**, **Updates & Diagnostics**, **Developer** (`--dev`). Tab levels are visually separated by divider lines.
  - **Features & System Tab** includes two new live toggles:
    - **Show in Taskbar** (`ShowInTaskbar`, default `true`): on macOS uses `NSApplication setActivationPolicy:` via ObjC P/Invoke to add/remove from Dock; on Windows/Linux toggles `Window.ShowInTaskbar`.
    - **Show in Status Bar** (`ShowInStatusBar`, default `true`): toggles the system tray / menu-bar icon via `TrayIconService.SetVisible(app, bool)`.
  - Both settings persist to `AppSettings` and are applied on startup and whenever Config is saved (`AppCoordinator.ApplyShellVisibility`).

## 8. Media Manager (`Assets/myMedia`)
- **Status**: Implemented & Verified (headless tests)
- **Files**: `Services/SplashAssetsService.cs`, `Services/MediaFolderCatalog.cs`, `Controls/MediaFoldersPanel.cs`, `Views/ManageWindow.axaml(.cs)`, `RadialLauncher.App.csproj`
- **How it works**:
  - **Settings → Media**: add images, sounds and videos, open the folder, remove files, and below that **All media folders**: one section per feature folder with its files, *Add files…*, *Open folder*, two-press *Delete*, and (Gallery, Screen saver) *Create folder* and *Add here…* for sub-folders. All buttons are plain focusable controls, so the controller can drive them.
  - Each feature has its own folder so uploads never mix: `myMedia` (startup splash media, confirmation pages), `myMedia/gallery`, `myMedia/screensaver`, `myMedia/menu-sound`.
  - Installed builds keep `Assets/myMedia` in the **user data folder** (next to `menu.json`); only a source checkout uses `src/RadialLauncher.App/Assets/myMedia`. Earlier versions saved uploads next to the program, which an update or rebuild replaced; a saved path that no longer exists is looked up again by file name (`SplashAssetsService.ResolveUserFile`).
  - Deleting is restricted to the chosen media folder (`MediaFolderCatalog.Delete` rejects any path outside it).
  - **Publishing**: `RadialLauncher.App.csproj` includes `<Content Include="Assets\**">` so built-in assets (controller maps, fonts, localization) ship in every `dotnet publish`.

## 9. Toast / Popup Notifications
- **Status**: Implemented & Verified (fixed)
- **Files**: `src/RadialLauncher.App/Views/ToastNotificationWindow.axaml`, `src/RadialLauncher.App/Views/ToastNotificationWindow.axaml.cs`, `src/RadialLauncher.App/Services/AppCoordinator.cs`
- **How it works**:
  - Toast window uses `ThemeCardBrush`, `ThemeAccentBrush`, and `ThemeTextBrush` (not `SystemAccentColor` / `SystemRegionBrush` which are `Color` not `IBrush` and caused invisible/black popups).
  - Position is recalculated at `DispatcherPriority.Render` after the window is shown to ensure correct bottom-right placement.
  - `AppCoordinator.ShowToast` dispatches to the UI thread when called from a background context.

## 10. Updates, Crash Logs, Developer Mode & Help Guides
- **Status**: Implemented & Verified
- **Files**: `UpdateCheckService.cs`, `CrashLogService.cs`, `TriggerWizardWindow.axaml`, `HelpWindow.axaml`, `MarkdownRenderer.cs`
- **How it works**:
  - **Updates Tab**: Manual/startup GitHub Releases version check (notify-only, offline-safe, no personal data).
  - **Developer Tab (`--dev`)**: **Crash Logs & Diagnostics** (rolling 1 MB logs, path redaction, **Open log folder**, **Export diagnostics (zip)**, **Clear logs**, live **Developer Logs** viewer) and **Publish in Terminal** button.
    - **Publish in Terminal**: Finds `RadialLauncher.App.csproj` by walking parent directories, then opens the system terminal and runs `dotnet publish` there — the **app stays running** (no shutdown). OS/CPU/output-folder/self-contained are all configurable. Terminal is launched via `osascript` (macOS), `cmd.exe /k` (Windows), or tries `konsole → gnome-terminal → x-terminal-emulator → xterm` (Linux); falls back to background `dotnet publish` if no terminal is found.
  - **Help Window**: **Remapping & Overview**, rendered Markdown **Setup Guide** (`Windows_Guide.md`, `Bazzite_Guide.md`, `macOS_Guide.md`), **Dual-Boot Scripts** (`reboot-to-windows.sh`, `reboot-to-bazzite.ps1`), and **Trigger Setup Wizard**.
- **Personal Media & Localization**: `.gitignore` excludes `src/RadialLauncher.App/Assets/myMedia/` while tracking all other assets; `.resx` translations cover `EN`, `FA`, `IT`, `NL`.

## 11. Per-Theme Settings (Settings → Themes)
- **Status**: Implemented (visual behaviour not yet checked on every OS)
- **Files**: `AppSettings.cs`, `ManageViewModel.cs`, `ManageWindow.axaml`, plus each menu window
- **How it works**: every menu style has its own sub-tab. All options are persisted in `AppSettings`, validated in `Normalize()` and applied when the menu opens.
  - **Radial**: icon size, hub size/border/opacity, slice opacity and border width, hover emphasis, label size/length/backing opacity, hover tint, labels on hover only, shortcut pills, centre title, pagination dots, *Shrink outer rings* (off = rings keep their size on deep layers), ring geometry and glass gradient.
  - **Classic**: card width/height/spacing/corner radius/border width, header corner radius, window margin, icon size, label size/lines, breadcrumbs, filter box, header buttons, folder/shortcut badges, sub-folder search.
  - **Windows 8 Tiles**: *open folders as a new page or as a row below the tile row* (with full arrow-key navigation inside the opened folder), tile size/spacing/corner radius/icon size/label size/header size/brightness, random colours per opening, shortcut prefixes, item counts, header title/filter/buttons, window margin.
  - **Spotlight**: width, max results, list height, corner radius, border width, padding, search/result font sizes, icon size, row padding, upper-screen position, placeholder text, auto-select first result, search scope, search icon, path, badges, buttons, hints.
  - **Dock Bar**: top/bottom position, edge distance, icon size/spacing/corner radius, utility button size, padding, border width, tooltips, separator, scrollbar, buttons, hints. With *Blur* on it covers the screen with a blurred backdrop.
  - **Corner Docks**: size, fill opacity/colour, hover grow, icon size, border width/outline, distance from the corner, label size/length, fade until hover.

## 12. Carousel Theme, Background Colour & Per-Screen Scale
- **Status**: Implemented
- **Files**: `CarouselMenuWindow.axaml(.cs)`, `ThemeService.cs`, `ScreenScale.cs`, `UiScale.cs`
- **How it works**:
  - **Carousel** (`MenuStyleMode.Carousel`): a row of large cards, focused card enlarged. Arrow keys / mouse wheel / click; folders open on Enter. Settings: card size, corner radius, focus scale and border, spacing, visible cards, side opacity, vertical position, animation time, colourful or plain cards, labels, item counts, wrap-around, position text. It follows UI scale (also per screen), blur, opacity, background colour, accent, fonts, language, sound and the shared header-button option.
  - **Background colour** (Appearance & Fonts): empty by default; presets + red/green/blue sliders + hex box + Reset. `ThemeService.ApplyBackground` recolours surfaces, cards, radial slices/hub, borders and text, and switches the Fluent light/dark variant by brightness.
  - **Scale per screen and menu style**: `AppSettings.UiScaleByScreen` keyed `"<screen>|<style>"`. `ScreenScale.ResolveInto` sets `RuntimeUiScaleOverride` for the screen a window opens on; lookup falls back to a screen-only value, then the global scale.
  - **Full-screen dialogs** (`DialogOverlay`): confirmation, unsaved-changes, custom-timer and quit dialogs open as a blurred full-screen backdrop with the card centred, following scale, blur and opacity.

## 13. I/O Devices, System Information & Predefined Shortcuts
- **Status**: Implemented (Windows device enumeration through PowerShell is untested)
- **Files**: `DeviceInventoryService.cs`, `SystemInfoService.cs`, `Sdl2InstallService.cs`, `PredefinedShortcut.cs`
- **How it works**:
  - **I/O Devices tab**: *This computer* (OS release, kernel, CPU, GPU, RAM, disk, battery, displays, session/desktop, locale, time zone, app/.NET versions and folders, with *Copy system info*), displays, audio outputs/inputs (set default where the OS allows: `pactl`, `SwitchAudioSource`; output volume on macOS/Linux; mic mute), keyboards, mice and controllers (rumble test), plus per-section *Open OS settings*. Displays can be set as the target screen or have their scale edited.
  - **Predefined Shortcuts**: macOS / Windows / Linux (Bazzite, KDE) lists with search and copy; `--dev` shows every OS.
  - **Capture buttons** for the menu shortcut key and the open-menu hotkey (also in Key Binding); OS-reserved combinations cannot be captured and can be typed instead.

## 14. Features & System Integration
- **Status**: Implemented
- **How it works** (Settings → Features & System):
  - **Menu Behaviour**: remember the last folder, close the menu on focus loss, launch notification.
  - **Notifications & Quitting**: toast duration, position and width, delay before the menu opens, confirm before quitting.
  - **System & OS Integration**: OS notifications (macOS Notification Center / Linux `notify-send`), *Block menu in fullscreen* (Windows exclusive fullscreen), and per-OS notes.
  - Tray *Menu Mode* switches between all menu styles.

## 16. Gallery, Screen Saver & Background Sound
- **Status**: Implemented; headless-tested. Real-device playback needs VLC and testing on Windows/Linux.
- **Gallery**: menu category (Menu editor → Built-in categories) listing `myMedia/gallery` (sub-folders become folders). `LaunchType.OpenGallery` opens pictures in `ImageViewerWindow` (slideshow, fit/fill) and sounds/videos in `MediaPlayerWindow` (LibVLC; seek, volume, loop, playlist). Both have controller handlers via `DialogOverlay`. Settings → Gallery lists the files.
- **Screen saver** (Settings → Screen saver): `ScreenSaverService` starts `ScreenSaverWindow` when the OS idle time (Windows `GetLastInputInfo`, macOS `ioreg`, Linux `xprintidle`/GNOME) and the controller/launcher idle time both exceed the chosen minutes. Modes: built-in animation (starfield, bubbles, big clock, all splash animations) or slideshow of `myMedia/screensaver` (or a chosen folder) with shuffle, slow zoom, clock, darkening; skipped while a game-safe executable runs; any key, click, mouse move, controller button or stick ends it. Preview button included.
- **Menu background sound**: loops while a menu is open, stops when it closes (200 ms watcher, restart on end, player process killed on stop).

## 17. Log retention & error reports
- **Status**: Implemented; headless-tested.
- **Retention** (`Infrastructure/Logging/LogRetention.cs`): logs older than 10 days are deleted at start and daily, only the newest 10 `crash-*.log` are kept, one day's log is capped at 5 MB and the whole log folder at 25 MB (oldest first). Settings → Diagnostics has *Clean up old logs*.
- **Error screen** (`Views/ErrorReportWindow.cs`): an unhandled UI-thread exception no longer ends the tray app; a controller-usable screen shows the exact report (paths redacted) with *Send to developer*, *Save diagnostics (zip)*, *Copy details* and *Close*. After a hard crash the same screen is shown on the next start. Settings → Diagnostics → *Send diagnostics to the developer* opens it manually.
- **Sending**: nothing is sent automatically. *Send to developer* copies the full report to the clipboard, saves a diagnostics zip on the Desktop and opens a pre-filled GitHub issue (`CrashReportBuilder.IssueUrl`); the user presses Submit and can attach the zip. No server, key or email address is built into the app.

## 18. App icon, built-in icons & menu editor ordering
- **App icon**: `Assets/app-icon.ico` (16–256 px) is the .exe icon (`<ApplicationIcon>`), `Assets/app-icon.png` is set on every window at runtime (`Services/AppIcon.cs`), `Assets/tray-icon.png` is the crisp tray icon, `Assets/app-icon.icns` is for a macOS bundle.
- **Built-in icons**: 22 new drawn icons for HTPC / gaming hardware (remote, popcorn, clapperboard, projector, soundbar, graphics card, RAM, controller, handheld, VR headset, broadcast, library, vinyl, screenshot, screen record, favourites folder, ultrawide screen, speaker, RGB, leaderboard, living room, D-pad, face buttons, analog stick, streaming stick). Holes use the `F0` (even-odd) fill rule. A test checks every icon parses and stays inside the 24x24 grid.
- **Menu editor**: Live preview now shows Task manager, Gallery and (with an empty library) Games when enabled. The order of the built-in categories follows their position in the tree for all ten; the **items inside** a built-in category (for example Task manager → Consumption / Applications, Power entries) are ordered with *Move item up / down* when the category is selected (`AppSettings.BuiltInItemOrder`).

## 19. Per-theme startup, loading & sounds
- **Status**: Implemented; resolver and panel are headless-tested. Video/sound playback on Windows/Linux needs real-device testing.
- **Where**: each theme's own tab under Settings → Themes (Radial, Classic, Windows 8 Tiles, Spotlight, Dock Bar, Carousel; the Console styles and Launcher styles tabs have a theme picker for their group) ends with *Startup, loading & sounds*. `Controls/ThemeMediaPanel.cs`.
- **Defaults and switches** stay in Settings → Features & System (enable splash, loading screen, background sound, pick the general animation / video / sound). The general animation defaults to **Theme**: a console or launcher theme plays its own animation, every other theme the RadialLauncher one. A line at the top of each section shows what the theme will do right now.
- **Per theme you can choose**: startup (default / nothing / video / picture / built-in animation), startup sound (default / none / random / a file), loading screen (default / off / on, animation, longest wait) and background sound (default / none / a file). Choosing something applies to that theme only; Preview and Reset buttons are included.
- **How**: `AppSettings.ThemeMedia` (key = menu style) → `ThemeMediaResolver.Resolve` mixes the theme's own choices with the general settings and the older per-console video/sound; a missing file falls back to the default. Used by the startup splash, the loading screen and the background-sound watcher. Files chosen for a theme are copied to `myMedia/themes`.

## 21. HTPC Guide scrolling & developer error-screen test
- Settings panels built in code no longer put the padding on the ScrollViewer (it cut the last cards off); the margin is on the content instead (HTPC Guide, Gallery, Credentials, Screen saver, Controller mapper). A headless test scrolls the guide to its last line.
- With `--dev`, Settings → Diagnostics has *Test the error screen*: it raises a real exception, logs it and shows the error screen; *Send to developer* opens a pre-filled GitHub issue titled `[test] …` so you can check the whole path.

## 22. Navigation sound (moving between icons)
- **On / off**: Settings → Features & System → *Navigation sound* (`EnableSoundFeedback`). It used to sit under Menu Display → Interaction & Behaviour, which is why it was hard to find; it is now only in Features & System.
- **Which sound, per theme**: at the end of each theme's tab (Settings → Themes) a dropdown chooses the sound with a **Preview** button (plays the hover and then the click sound; it works even while the switch is off). Choices: Soft beep, Tick, Bubble pop, Glass bell, Retro blip, Wood block, PlayStation style, Xbox style, Silent. Defaults: PlayStation themes → PlayStation style, Xbox themes → Xbox style, other launchers → Tick, all other menus → Soft beep.
- **How**: sounds are drawn in code (`NavigationSoundSynth`, no audio files). `ThemeMediaSettings.NavigationSound` → `ThemeMediaResolver` → `AppCoordinator.ApplyNavigationSound()` sets `ISoundFeedbackService.Profile` whenever a menu opens or settings are saved.

## 23. Settings reorganised: date & time, per-controller chords, built-in keyboard
- **Date & time** moved from Menu Display to the Menu editor → *Built-in categories* list (switch on, *In this theme* per theme) with a *Date & time look* box: eight formats (full with seconds, short 24 h / 12 h, time only 24 h / 12 h / with seconds, date only, numeric) and the clock size (`ClockFormats`, `AppSettings.ClockFormat`).
- **Theme tabs**: the older per-console *Startup video* and *Menu background sound* rows were removed (they duplicated the per-theme section; saved values still work). The loading-screen animation drop-down in Features & System was removed (it is chosen per theme; the wait time stays).
- **Built-in keyboard**: Features & System has *Enable the built-in keyboard* (`EnableOnScreenKeyboard`, default on). Off = neither the chord nor A on a text box opens it.
- **Per-controller chords**: the menu chord and keyboard chord are at the bottom of Settings → Input & Controls, one expandable section per controller (the active one is open). Every drop-down shows the controller's button picture (drawn in code: PlayStation shapes, Xbox / Steam Deck / Switch letters, shoulders, sticks, D-pad) and its name. A controller without its own chord uses the general one (`AppSettings.MenuChordFor / OskChordFor`).

## 24. Profiles: looks, pictures, Profile menu, Connected devices
- **Context-aware profiles** (Settings → Profiles) now decide for themselves: *Swap the menu layout* and *Change the look* each follow the two general switches or are forced Yes / No, plus a **Menu style** (for example PlayStation 5 or Xbox One) and a **picture**. Two people can share one menu and still each get their own menu style: set both to *No, keep it* for the menu, *Yes* for the look, and pick the style. The style is applied at run time and never overwrites the style saved in Themes (`ProfileEffects`, `AppCoordinator._menuStyleOverride`).
- **User pictures**: Settings → Profiles → each user has *Picture…* / *Remove* (copied into the data folder, `users/avatars`; only our copy is ever deleted). Initials on a coloured circle when there is no picture.
- **Menu editor → Built-in categories** has two new entries:
  - **Connected devices**: this computer's battery, game controllers, and (on Linux) other devices the OS exposes, each with its battery percentage and charging state. Works in every theme because it is a normal menu category.
  - **Profile**: *Choose profile…* (opens the themed page), every user (switch user), and every context-aware profile plus *Automatic* (manual override).
- **Profile switch page** (`Views/ProfilePickerWindow.cs`): a full-screen page whose layout and colours match the theme: PlayStation 5 / 4 and Carousel = a row of big cards; Xbox One / 360 and Windows 8 tiles = a tile grid; PlayStation 3 and Dock = a bar of round pictures; Xbox app, Epic, GOG, EA, Battle.net and Classic = a list with a preview; Steam, Rockstar, Ubisoft and Spotlight = top tabs with a large card; Radial = pictures on a ring around a hub. Colours come from the console / launcher style or the app accent. Keyboard, mouse and controller (D-pad / LB RB move, A selects, B closes).

## 25. Header buttons, profile corner, multi-controller profiles, mapping preview, Xbox 360 blades
- **Header buttons**: *Task manager*, *Profile* and *Power* (Menu editor → Built-in categories) are no longer cards; when enabled and not hidden for the theme they are buttons next to Manage and Settings in every menu (`HeaderActionsBar`, `HeaderActions`). Task manager and Power open **in the menu itself** like the folders they used to be (`RadialMenuViewModel.OpenHeaderCategory`; Back returns), so keyboard and controller navigation, End task and *Restart into another OS* all work as before; Profile opens the themed profile page.
- **User picture in the top-left corner**: every menu except Radial and Dock shows the current user's picture there (`ProfileCornerButton`; in the console themes it is the first item of the controller-navigable top row: Up reaches it, A opens the profile page). Radial and Dock keep the Profile button in their button group. In the Classic, Tiles, Spotlight and Carousel menus the picture is a button reachable with mouse and keyboard focus (their controller navigation does not move between header buttons).
- **Header order**: Manage, Settings, then Task manager and Power; there is no Close button in any menu (Esc / the controller's B button closes it).
- **Corner order**: Back comes first, then the user's picture with the profile name under it; the Back button is not shown on the Home screen in any menu. The status line no longer repeats "User: name".
- **Switching user**: the previous user's context profile (name and menu style) no longer stays in the menu; it is worked out again for the new user.
- **My controllers** (Settings): every connected controller listed with its serial-based id (two pads of one model are told apart), your own name and colour, "Identify" (light bar + buzz), and *Show in menus*. The menus' status line shows a coloured dot, name and battery for each connected controller you show.
- **Mapping preview** (Settings → Controller → *Mapping preview*): the controller drawn with its buttons and what each does in the selected profile (changed buttons highlighted, optional shift layer, sticks and triggers).
- **Live preview** shows the date and time badge in the selected format (and size) when it is on for the theme.
- **Xbox 360** is now the blades dashboard (glossy green blades with vertical names, the open blade as a light panel with a green highlight bar). Colours are still editable in Themes.
- **Game Settings**: the Game library card moved from Features & System into the *Game Settings* tab (formerly Game-Safe Mode), above the game-safe list.

## 26. Switching users, what changes, adding profiles
- **What changes when you switch to a user** (Settings → Profiles, each user card): *Everything* (a whole setup of their own), *Only the look* (menu style, colours; the menu and every other setting stay) or *Choose what changes* (Menu, Menu style, Colours, Sounds & startup, Controller, Games), plus *Everything else is shared with* another user (`UserSwitchScope`, `SettingParts`, `ConfigParts.Overlay`). Edits to shared parts go back to the shared user when you switch away, so two people can share one menu and each keep their own look.
- **After a switch** (users and context-aware profiles): the themed loading screen for about 3.6 seconds, then the menu opens again with the new profile's menu, theme and settings.
- **Profile page**: the last card is *Add profile* in every theme; choosing it opens a small dialog with a name box (A opens the virtual keyboard) and two buttons: a profile with its own setup (copy of yours) or one that shares your menu and has only its own look.
- **Controller section**: *My controllers* is now the first tab inside the Controller section.
- **Add profile page** (`Views/AddProfileWindow.cs`): a full-screen page in the colours and corner shape of the menu style in use, with a name box, the two ways a profile can work and a picture: one of **113 built-in pictures** (`Assets/Avatars`, drawn for RadialLauncher: faces, animals, space and game icons) or an upload. Create / Cancel; B or Esc cancels and returns to the profile page.
- **Hints that match the input** (`PageHintsBar`): the profile page and the add page show keyboard keys while the keyboard / mouse is in use and the connected controller's own button pictures (Cross / Circle on PlayStation, A / B on Xbox …) as soon as a controller button is pressed.
- **User card in Settings**: *Switch to this user*, *Copy* and *Delete* sit in one row beside the name; the "what changes" choices are below.

## 27. Task manager, power and startup profile
- **Task manager rows** (the numbers and the programs to end) no longer close the menu when chosen (`MenuNode.KeepsMenuOpen()` in every menu window), and a prompt of ours (such as *End task?*) no longer makes "close menu when it loses focus" hide the menu. The live refresh keeps the folder you are in (headless tests for five console themes).
- **Power**: Shutdown and Restart are forced (`shutdown /f` on Windows, `systemctl … -i` on Linux), so they do not wait for programs. Each asks its own question first (*Shut the computer down now? …*, *Restart now and start Windows? …*); the prompt starts on Cancel and works with keyboard (arrows, Enter, Esc) and controller. *Restart into another OS* is shown on Windows and Linux when firmware entries are found (or the fallback items), and on a Mac only when a Boot Camp / Windows / Linux partition exists (Apple Silicon cannot start another OS), with a Startup Disk shortcut.
- **Features & System → Profile at startup**: off = RadialLauncher starts with the profile used last (default); on = the themed profile page opens first (skipped when there is only one profile).
- **113 built-in profile pictures** in `Assets/Avatars` (every one a different image; a test checks that). Settings → Profiles: *Change picture…* on every user and context-aware profile opens a prompt with all of them plus *Upload a picture…* and *Remove picture* (keyboard, mouse and controller).

## 28. Settings navigation and on-screen keyboard
- **Settings with a controller**: the D-pad stays on the open page (no wrapping, no jumping to other tabs); Up from the top row reaches the header buttons (Save/Cancel…), Down returns to where you were. LB/RB switch inner tabs, LT/RT the main tabs. The live preview is skipped (`DialogOverlay.SkipNavigation`).
- **Built-in keyboard**: it no longer takes the focus (non-activating overlay), so keys reach the app you are typing into. When one of our own windows has a text box focused (add profile, Settings…) the keys are typed straight into it. It has a **Close** key (last key of the bottom row), Esc, and Back/Start/Guide or the chord close it.

## 29. Scan this computer (set up the menu automatically)
- **Settings → Features & System → Set up my menu automatically → Scan this computer…** finds installed programs (Start Menu on Windows, `.desktop` files and Flatpaks on Linux, `/Applications` on macOS) and the games of the launchers the Game Library knows (Steam, Epic, GOG, Heroic, Lutris, Bottles, itch, Ubisoft, EA, Rockstar).
- `AppCategorizer` sorts them into Games, Launchers & stores, Browsers, Media & streaming, Chat & social, Creative, Development, Office & productivity, System & utilities and Other (a `.desktop` file's own `Categories=` first, then whole-word name rules).
- The result page (`ScanSuggestionsWindow`, a DialogOverlay page: mouse, keyboard, controller) lists them by category with *Select all / None* per category, *Recommended* (everything except System & utilities and Other) and *Select none*. *Add selected (N)* puts each kind into its own folder of the menu (an existing folder with that name is reused); nothing is saved until Save.
- Programs already in the menu (same command or name) are not suggested again, so the scan can be repeated.

## 30. Launcher styles, header buttons and Back
- **Manage, Settings, Task manager, Power** are round buttons in the top row of **every** console and launcher style (also Xbox 360, Xbox app, Steam, Rockstar, GOG, Epic, Ubisoft, EA, Battle.net). Up from the first row reaches them with the keyboard or controller, Left / Right choose, Enter / A opens. Except on Xbox One (centred) and PS4 (left), they sit at the right edge and the date / time comes before them.
- The launcher's name (STEAM, ROCKSTAR GAMES ...) is no longer written in front of the menu title.
- **Rockstar Games Launcher** has its own design: tall game posters, a big uppercase italic title with a yellow PLAY button, a yellow line under the header and a tilted yellow slab (Steam Big Picture keeps its wide capsules).
- **Backspace = Back** on every prompt (not while typing in a text box), on the profile page and in Add profile; the controller's B / Back did this already.

## 31. Many categories / apps, and distinct launcher designs
- **Nothing runs off the screen any more.** Sidebar launchers (Xbox app, Epic, GOG, EA) scroll their category list (the old 14-item limit is gone) and their app grid / row inside clipped boxes that follow the selection; tab launchers (Steam, Rockstar, Ubisoft, Battle.net) slide the tab strip; Xbox 360 shows a sliding window of blades. A headless test (`ConsoleOverflowTests`) opens every console and launcher style with 30 categories of 45 apps and walks far along them (screenshots with `CONSOLE_SHOTS`).
- **Similarity check** (grayscale layout and edge correlation of every launcher's screenshot): Battle.net ~ EA 88 %, Xbox app ~ Epic 85 %, Steam ~ Ubisoft 84 % were too close, so **Epic** now has a labelled sidebar + wide featured banner + portrait poster grid, **Battle.net** has tabs on top and one full-screen picture with the apps over its bottom edge, **Ubisoft Connect** has tabs on top and a scrolling wall of wide cards. All pairs are now below 65 %.

## 32. Xbox 360 dashboard (2012 look)
- The **Xbox 360** style now follows the 2012 dashboard: big light lower-case category names across the top (the chosen one bright, the others dim, sliding when there are many), and the open category as a mosaic of flat green tiles on a grey background - small tiles around a big featured one, nine to a page, sliding sideways - with a white frame on the chosen tile. D-pad / arrows move through the mosaic, Up from the top row returns to the names. The old blades layout is no longer used.

## 33. Bumpers, ProtonDB, SteamGridDB art and the item options menu
- **LB / RB (L1 / R1)** switch to the previous / next category in the console and launcher menus (Page Up / Down on the keyboard); in the other menus they act like the Switch key.
- **Game Settings** now downloads covers, small icons and logos from SteamGridDB (API key as before) and has a **ProtonDB** card: *Fetch ProtonDB ratings* asks protondb.com about every Steam game (library and menu) and remembers the answers (`protondb.json`); a checkbox shows / hides the label.
- Steam games show a small **ProtonDB · Platinum / Gold / ...** label on their tile in the console and launcher themes, Tiles and Classic. A logo, when one is set, replaces the name on a cover tile.
- **Start** (or **F2 / Menu key**) on an item of a console / launcher menu opens a tiny menu: *Open file location*, *Change name*, *Cover art*. *Cover art* opens a page with SteamGridDB covers, logos and icons for that game (search by name, thumbnails, keyboard / controller friendly); the logo row starts on **Use default (no logo)**, so a logo is only used when picked. Pictures are saved under the app data folder (`artwork/<item id>/`) and the item keeps using them.
- Not done yet: the Start menu and the ProtonDB label in Carousel, Dock, Spotlight and Radial menus.

## 34. Game information (RAWG, Steam) and automatic ProtonDB
- **Game Settings → Game information**: a RAWG key (free, rawg.io/apidocs), a Steam Web API key + your SteamID64, a checkbox and *Fetch game information*. RAWG gives release year, genres, developer, Metacritic, user rating and the average time to beat; the Steam Web API gives your time played and last played (the profile's game details must be public). Epic, GOG, Ubisoft, EA ... have no public API for this; HowLongToBeat has no public API or key (RAWG's average playtime stands in for it).
- The information shows on the menus: the PS5 headline (it follows the focused card), the caption under the cards of Steam / Rockstar / Ubisoft / Battle.net, the hero card of the sidebar launchers, and as a tooltip on tiles in the console, Tiles and Classic menus ("via RAWG.io" credits the source).
- ProtonDB ratings and game information are now **fetched in the background** a few seconds after start-up and after Save (only for games that lack them; Steam play time every 12 hours), so the labels appear without pressing a button. Everything is cached in the app data folder (`protondb.json`, `gameinfo.json`).

## 35. Item menu with the controller, "Load more", RAWG quota
- The item menu (Start / F2) and the Cover art page are tested with the controller (D-pad, A, B). The item menu has a fourth entry for apps and games, **Refresh game information**: it asks ProtonDB, RAWG and Steam again about that one game and shows the result in a notice.
- Every row of the Cover art page (covers, logos, icons) ends with a **Load more** button: it shows the next twelve pictures and asks SteamGridDB for the next page of 50 when they run out; it disappears when there is nothing more.
- **RAWG's 20 000 requests a month**: a game is asked about once and the answer is kept in `gameinfo.json` (also "RAWG does not know this game", which is not asked again for 30 days). Only *Refresh game information* asks again at once. The RAWG key can also be a git-ignored `rawg.key` next to the app, like `steamgriddb.key`.

## 36. Game badge, summary and art on every console / launcher style
- The **ProtonDB rating is now an icon on a coloured disc** (crown = Platinum, trophy = Gold, medal = Silver / Bronze, Linux penguin = Native, bug = Borked, clock = Pending) with the rating's name as tooltip - on tiles, cards, hero banners and the PS3 list, in all 13 console and launcher styles (a test opens every one).
- Every console and launcher style now shows **saved SteamGridDB pictures**: covers on tiles and cards (PS4 and PS3 too), the logo instead of the name, and the icon (or the cover when there is no icon) wherever an icon is drawn.
- **RAWG's short summary** (the first sentences of its description, cut at a sentence end) is shown on the PS5 headline, the sidebar / Store / full-picture hero cards and in tile tooltips, below the year / genres / ratings line. Games fetched before get their summary on the next background refresh (one request each).

## 37. Store (gg.deals)
- **Settings → Game Settings → Store (gg.deals)**: a gg.deals API key (free, gg.deals/api; also from a git-ignored `ggdeals.key`), the price region, a wishlist (Steam app ids or store links, one per line) and an option to include the Steam wishlist of the SteamID64 (public profile). A **Store** category can be switched on and moved in the Menu editor; it appears in every menu style.
- The Store lists the wishlist cheapest first: a **price tag** on each tile (console cards, launcher tiles, PS3 list), the best shop and keyshop price and the lowest price ever in the hero / headline / tooltip ("prices by gg.deals"), the Steam cover, and a link to the deal (Enter opens the gg.deals page in the browser). It always ends with a "More deals on gg.deals" link.
- Prices are asked in one request for up to 100 games, refreshed in the background when older than six hours (gg.deals allows about 100 requests an hour) and kept in `store.json`; covers come from Steam's image server (`store-art/`). gg.deals' by-title lookup is not available, so the Store works with Steam app ids.

## 38. Store lists
- The **Store** category now has a sub-category per list: **Your wishlist** (cheapest first), **Most popular** (Steam top sellers), **Best deals** (Steam specials, biggest discount first), **New releases** and **Historical low** (games at, or within 2 % of, their lowest price ever), plus a link to gg.deals. Each list can be switched off in Settings → Game Settings → Store.
- Each game has its Steam cover, a green price tag, a red discount tag, a gold LOW tag at the historical low, and a line with the Steam price before / after the discount, shop and keyshop prices, the lowest ever and the bundles it is in ("prices by gg.deals").
- The gg.deals API only offers prices and bundles per Steam app id (it has no popular / new / best-deal lists), so those lists come from Steam's public store lists (no key) and are priced through gg.deals: up to 200 games per refresh, two requests, refreshed in the background every six hours.

## 39. Built-in browser
- **Features & System → Browser**: choose where web pages open - **the built-in browser** (a real browser inside the app, using the computer's own web engine: WebView2 on Windows, WebKitGTK on Linux), **an app window of an installed browser** (Edge, Chrome, Brave, Vivaldi, Chromium or Firefox as an app / kiosk window with its own profile, optionally full screen) or **the system's default browser**. If the built-in engine cannot start, the page opens in an app window and a notice says why.
- The built-in browser (`BrowserWindow`) has tabs (new tabs from `target=_blank`), an address / search bar, back / forward / reload / stop / home, bookmarks (star, menu, editable list in Settings), history, zoom, find in page, print, developer tools, private windows (no history, cookies cleared on close), full screen and the usual shortcuts (Ctrl+T / W / L / R / D / F / H / P, Alt+arrows, F11, F12). With a controller: bumpers = tabs, B = back (closes the tab at the start), X = new tab, Y = address bar with the on-screen keyboard, D-pad up / down scroll, left / right = back / forward, left stick = cursor, right stick = scroll, A / triggers = click, Start = menu.
- **Menu editor**: *Add → Web page (browser)* and the new launch type **Open in the built-in browser**; a **Browser** category (home page, bookmarks, history) can be switched on. Web links of menu items (the Store, "Open a web address") open in the chosen browser unless the item names its own browser; `steam://`, `heroic://` ... links still go to their launchers.
- Not verified here: the real web engines (WebView2 / WebKitGTK) were not run, only the browser logic with a fake engine; downloads and page permissions are handled by the engine itself. On Bazzite WebKitGTK 4.0 may have to be installed, otherwise the app-window mode is used.

## 40. Store sites, one HTTP factory, browser look and controller
- The **Store** now has a **Stores and sites** sub-category (Settings → Game Settings → Store → "Stores and sites") with three groups of icons - *Game stores* (Steam, Epic, GOG, Ubisoft, EA, Battle.net, Xbox, Rockstar, Bethesda, Square Enix, Paradox, itch.io, Humble, Fanatical, Green Man Gaming, Gamesplanet, GamersGate, IndieGala, Instant Gaming, CDKeys, Voidu, WinGameStore, DLGamer, Prime Gaming, Nintendo eShop, PlayStation Store), *Deals and price trackers* (gg.deals, IsThereAnyDeal, CheapShark, SteamDB sales, AllKeyShop, DLCompare, DekuDeals, PSPrices, Epic free games, Humble Bundles, r/GameDeals) and *Game information* (ProtonDB, HowLongToBeat, PCGamingWiki, Metacritic, OpenCritic, RAWG, SteamDB, SteamGridDB, Steam Charts, Lutris, Are We Anti-Cheat Yet?). Each opens in the browser chosen in Features & System (built-in or app window). Each site's own icon is fetched in the background from the site (apple-touch-icon / PNG favicon); until then the group's icon shows.
- **Every HTTP request now comes from `IHttpClientFactory`** (`services.AddHttpClient()`, `HttpFactory`); no file builds its own `HttpClient` any more (a test checks the source).
- **Browser controller + keyboard**: the built-in browser and an app-window browser started by us are both driven by the controller (bumpers = tabs, B = back, D-pad scrolls / back-forward, L3 reload, R3 / Start full screen, Back closes, left stick = cursor, right stick = scroll, A / triggers = click, Y = the built-in keyboard, which types into the address bar or, through the system, into the page).
- **Browser look**: rounded tabs with an icon, round icon buttons with tooltips (back, forward, reload / stop, home, bookmarks, history, menu), an address pill with a lock / search icon, star and zoom badge, a loading bar, a floating find card, menus with icons and shortcuts, theme colours.

## 41. Browser inside the menu, badge column, store pictures
- With the built-in browser chosen, a web address picked in a **console or launcher menu opens as a page over that menu** (`BrowserView` inside the menu window), not as a second window; Esc / B / Back at the start returns to the menu. Menus that cannot host it (Radial, Classic ...) still use a `BrowserWindow`.
- The web view reported the page we asked for as a "new window", and that was cancelled, so pages did not load and every report opened another tab. Such requests now load in the same tab; only a real pop-up from a loaded page opens a tab (never the same address twice in a row, at most 20 tabs). The address is applied once the web view exists.
- A Store item's tags (LOW, -35 %, price) are one column in the bottom-right corner, so they no longer cover each other on small tiles.
- Store games use their own picture as the tile icon and their Steam logo, not a shop symbol.

- **macOS web view crash**: the package's macOS web view runs every page script through an injected helper that returns nothing and then dereferences that result in a native callback, so *any* script crashed the app (`NullReferenceException` in `MacCatalystWebViewCore`). The built-in browser now never runs scripts on macOS (`IWebEngine.SupportsScripts`): the title comes from `WKWebView.Title`, and zoom, find in page, print and scripted scrolling are unavailable there (a notice says so; the page, tabs, bookmarks and the rest work; the gamepad mouse scrolls). Windows (WebView2) runs scripts as before.

- **Safer error handling**: a UI-thread error never closes the app (it shows the error screen and keeps running); unobserved task errors are swallowed after logging; a fatal crash writes the report and **relaunches the app** (`--recovered`, at most 3 times in 2 minutes so a crash at startup cannot loop) and the next start shows what happened. When the crash came from the web engine, the built-in browser switches to an app window (safe mode; change it back in Features & System).
- **Store game information**: gg.deals only gives prices, so the description, genres, rating and release date of Store games come from RAWG (asked once per game, kept in `gameinfo.json`, up to 150 games per background refresh; also done by "Fetch prices"). Store tiles/details show it like library games (and ProtonDB ratings by Steam id).
- **Diagnostics → Saved files**: "Scan saved files" lists what the app keeps in its data folder by kind (logs, icon cache, game covers, site icons, art you picked, game information, ProtonDB, Store prices, browser data, recent list) with sizes, and a separate **Clear** button (with confirmation, controller friendly) for each; settings, profiles and sounds are listed but never cleared.

- **Read more (games) + API League**: one API League key (Settings → Game library → Game information, or `apileague.key` next to the app; git-ignored) powers Search Games, Retrieve Game and Find Similar Games. On any game (library, Steam, Store) **X / F3** opens a "Read more" page — release date, developer, genres, rating, time to play, description, where to buy and similar games (each opens in the chosen browser). The "Read more" hint appears in the hints bar of every console/launcher style only while a game is selected. Results are kept in `gamedetails.json` (7 tokens once per game).
- **Store → Similar games**: games like the ones on your wishlist (API League, a few wishlist games per background run, pictures downloaded, kept in `similar.json`); switch off with "Similar games" in the Store settings. Both files appear under Diagnostics → Saved files.
- Fix: in the PS3 (XMB) style the focused item is now the entry of the vertical list (Start/Options and Read more used to act on the category).

- **Store loading indicator**: while the Store loads (logos, Steam lists, prices, covers, similar games, game information) a small Windows-style busy ring (five chasing dots) with the current step ("Game information: 12/40") shows above the hints on every console/launcher menu; "Fetch prices" in Settings feeds it too.
- Store games are now read from RAWG **first** in each background run (before library games), and their facts (rating, Metacritic, developer, time to beat) are shown beside the price instead of being hidden by it.

- **Read more is a page at the bottom of the menu** (no dialog) in every console/launcher style: it rises over the lower half of the screen (beside the sidebar in launcher styles), shows a loading ring first, then the facts, the full description, where to buy and similar games; mouse wheel, Up/Down, D-pad and sticks scroll (reading the text first, then stepping over the links), Enter / A opens the selected link in the chosen browser, Esc / B / X / F3 closes it, and nothing behind it moves. Layout checked with screenshots of all 13 styles (the lower half is free in all of them).
- **Similar games** get a cover from SteamGridDB (else API League's picture) and facts from RAWG, both saved (`similar-{id}.*` in store-art, `gameinfo.json`); saved data is always used first and an API is asked only when something is missing (a few lookups per run).

- **Loading shows inside the cards** (the popup chip is gone): while information is fetched from the internet (store prices/lists/covers, ProtonDB, RAWG game information, store-site logos, similar games, "Refresh game information", Read more) the cards concerned show a dimmed veil with the Windows-style busy ring until it is done; Store folders spin while anything inside does. (`CardLoading` registry + `CardLoadingOverlay`, added to every tile style through `ProtonBadge.AddTo`.) Update check, error report and SDL download have no card, so they show none.
- **Store → Refresh**: Y / F5 with a "Refresh" hint, shown only while the focus is inside the Store; asks gg.deals, Steam, RAWG, SteamGridDB and API League again now (saved data still first).
- **Games**: tiles show the saved RAWG facts; Read more shows them at once in the sheet (with RAWG's description) and loads the rest (API League) under a loading ring, falling back to RAWG's text when API League has none.

- **Game facts on the screen**: the saved RAWG facts (year, genres, developer, Metacritic, rating, time to beat, description) of the focused game are now written on the screen in every console/launcher style (bottom right; top right in Xbox One) - before only PS5, PS3 and Steam showed them and the rest only in a tooltip. The Read more page has no key-hint footer, scrolls with the D-pad, bumpers (page) and both sticks (smooth), A opens a link, B/X/Start closes - this works even with the always-on gamepad mouse. Similar games load their covers (SteamGridDB) and facts (RAWG) with a ring beside the heading; the Store's "Similar games" also lists the games similar to every game whose Read more page was opened and to the games you own.
- **Prices in euro** (gg.deals region "eu", Steam shop of Germany) unless a region was chosen by hand; prices fetched in another currency are asked again.

## 20. Updater documentation
- [docs/UPDATER.md](docs/UPDATER.md) explains what the user sees, the check, asset choice, download, helper scripts, what is kept, security notes and troubleshooting.

## 15. Localization
- **Status**: Partially localized
- **How it works**:
  - `AppResources*.resx` (EN, NL, IT, FA) hold the strongly-typed texts and must contain identical keys (enforced by `LocalizationTests`).
  - `UiText*.resx` (key = the English text) is applied by `UiTranslator` when a window loads, translating tab headers, section titles, buttons, labels, tooltips and watermarks. Texts without a translation stay English; the Help pages are English only; Persian is not mirrored right-to-left.
