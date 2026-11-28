# RadialLauncher — Feature Status & Documentation

_Last updated: 2026-11-28 (session 2) | Target: `.NET 8.0` / `Avalonia 11.3.23` | Tests: **70 passed, 0 failed, 0 skipped**_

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
  - `ShowRadialMenu()` dispatches to the active menu style (`Radial`, `Windows8Tiles`, `Spotlight`, `DockBar`, or `Classic`) and brings the window to the foreground.

## 2. Menu Styles, UI Scaling & Fonts per Language
- **Status**: Implemented & Verified
- **How it works**:
  - 5 menu styles: **Radial**, **Classic**, **DockBar**, **Spotlight**, and **Windows 8 Tiles**.
  - **UI Scale**: 50%–250% (`UiScalePercent`), plus **Font Scale**: 80%–200% (`FontScalePercent`).
  - **Fonts per Language**: Separate **English / Latin Font** (`EnglishFontFamily`) and **Persian Font** (`PersianFontFamily`) pickers in Settings → **Appearance & Fonts**, applied dynamically to `AppFontFamily`.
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
  - Settings are split into 11 dedicated tabs: **Appearance & Fonts**, **Menu Display**, **Features & System**, **Media**, **Smart Profiles**, **Permissions**, **Gamepad & Mouse**, **Accessibility**, **Updates & Diagnostics**, **Developer**.
  - **Features & System Tab** includes two new live toggles:
    - **Show in Taskbar** (`ShowInTaskbar`, default `true`): on macOS uses `NSApplication setActivationPolicy:` via ObjC P/Invoke to add/remove from Dock; on Windows/Linux toggles `Window.ShowInTaskbar`.
    - **Show in Status Bar** (`ShowInStatusBar`, default `true`): toggles the system tray / menu-bar icon via `TrayIconService.SetVisible(app, bool)`.
  - Both settings persist to `AppSettings` and are applied on startup and whenever Config is saved (`AppCoordinator.ApplyShellVisibility`).

## 8. Media Manager (`Assets/myMedia`)
- **Status**: Implemented & Verified
- **Files**: `src/RadialLauncher.App/Services/SplashAssetsService.cs`, `src/RadialLauncher.App/Views/ManageWindow.axaml.cs`, `src/RadialLauncher.App/RadialLauncher.App.csproj`
- **How it works**:
  - **Settings → Media Tab**: Dedicated media management panel with **Add Image**, **Add Sound**, and **Open Folder** buttons.
  - All media is stored under `Assets/myMedia/` (walks up 7 parent directories to find the workspace root). File pickers use broad format support — images: `.png .jpg .jpeg .gif .webp .bmp .tiff .tif .svg .ico .avif .heic`; audio: `.mp3 .wav .ogg .flac .aac .m4a .opus .wma .aiff .aif`.
  - **Open Folder** opens `Assets/myMedia` in the OS file manager (Finder on macOS, Explorer on Windows, `xdg-open` on Linux).
  - **Publishing**: `RadialLauncher.App.csproj` includes `<Content Include="Assets\**">` with `CopyToOutputDirectory=PreserveNewest` and `CopyToPublishDirectory=PreserveNewest` so all assets (images, sounds, controller maps, fonts, localization files) are bundled in every `dotnet publish` output.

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
