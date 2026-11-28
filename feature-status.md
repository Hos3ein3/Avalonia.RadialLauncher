# RadialLauncher — Feature Status & Documentation

_Last updated: 2026-11-28 | Target: `.NET 8.0` / `Avalonia 11.3.23` | Tests: **66 passed, 0 failed, 0 skipped**_

---

## 1. Core Launcher & Multi-OS `--show` Command
- **Status**: Implemented & Verified
- **How it works**:
  - `Program.cs` parses `--show` into `AppCommand.Show`. Primary instances invoke `AppCoordinator.HandleCommandAsync(AppCommand.Show)` → `ShowRadialMenu()`, and secondary instances forward `AppCommand.Show` over `SingleInstanceService` (named pipes on Windows/macOS, Unix domain sockets on Linux).
  - `ShowRadialMenu()` dispatches to the active menu style (`Radial`, `Windows8Tiles`, `Spotlight`, `DockBar`, or `Classic`) and brings the window to the foreground.

## 2. Menu Styles & UI Scaling
- **Status**: Implemented & Verified
- **How it works**:
  - Supports 5 menu styles: **Radial**, **Classic**, **DockBar**, **Spotlight**, and **Windows 8 Tiles**.
  - UI Scale (`UiScalePercent`) ranges from **50% to 250%**.
  - Live system **Date & Time** display (`ShowDateAndTime`, scalable via `ClockScalePercent`) across all menu windows (`MenuClockHelper.AttachClock`).

## 3. Menu Editor (Apps, Categories, Scripts, Shortcuts & Confirmation)
- **Status**: Implemented & Verified
- **Files**: `src/RadialLauncher.App/Views/ManageWindow.axaml`, `src/RadialLauncher.App/ViewModels/ManageViewModel.cs`, `src/RadialLauncher.App/Services/AppCoordinator.cs`
- **How it works**:
  - Full CRUD for **Apps**, **Categories**, **Scripts**, and **Keyboard Shortcuts**, with icon picker (OS, gaming, and script icons) and OS shortcut creation.
  - **Ask before launching** (`SelectedNode.RequireConfirmation`): Replaces the old `Enabled` toggle in the Menu Editor; when enabled on an app, script, or shortcut, `AppCoordinator.ShowLaunchConfirmationAsync` prompts the user before execution.
  - **Blurred Confirmation Dialogs**: Both `ShowLaunchConfirmationAsync` (`AppCoordinator.cs`) and `ShowConfirmAsync` (`ManageWindow.axaml.cs`) apply `AcrylicBlur` / `Blur` `TransparencyLevelHint` and translucent surface alpha scaled by `BlurStrengthPercent` when blur is supported.

## 4. Key Binding & Interactive SVG Controller Maps (`ControllerMapView`)
- **Status**: Implemented & Verified
- **Files**:
  - `src/RadialLauncher.App/Controls/ControllerMapView.axaml` & `.axaml.cs`
  - `src/RadialLauncher.App/ViewModels/ControllerMapViewModel.cs`
  - `src/RadialLauncher.App/Models/ControllerMapModels.cs`
  - `src/RadialLauncher.App/Services/ControllerMapCatalog.cs`
  - `src/RadialLauncher.App/Controls/ControllerMapperControl.axaml` & `.axaml.cs`
  - `src/RadialLauncher.App/Assets/ControllerMaps/controllers.json`
  - `src/RadialLauncher.Core/Models/ControllerMapping.cs`
- **How it works**:
  - Uses `Svg.Controls.Skia.Avalonia` (`11.3.9.5`) to render 11 real controller overlays with extracted single-contour solid hit regions in the exact `Viewbox` coordinate system:
    1. **PS5 DualSense** (Touchpad, Create, Options, PS, Mute, L1/R1/L2/R2, D-Pad, Face buttons, Sticks + 6 color themes)
    2. **PS4 DualShock 4** (Touchpad, Share, Options, PS, L1/R1/L2/R2, D-Pad, Face buttons, Sticks + 6 color themes)
    3. **Xbox Series X|S** (curved LB/RB, LT/RT, split 4-way D-Pad, View, Menu, Share, Xbox Guide, A/B/X/Y, Sticks + 6 color themes)
    4. **Xbox One** (curved LB/RB, LT/RT, split 4-way D-Pad, View, Menu, Xbox Guide, A/B/X/Y, Sticks + 4 color themes)
    5. **Xbox 360** (LB/RB, LT/RT, split 4-way D-Pad, Back, Start, Xbox Guide, A/B/X/Y, Sticks + Black/White themes)
    6. **Nintendo Switch Pro** (L/R, ZL/ZR, split 4-way D-Pad, Minus, Plus, Home, Capture, A/B/X/Y, Sticks)
    7. **Nintendo Switch Joy-Cons** (L/R, ZL/ZR, D-Pad, Minus, Plus, Home, Capture, A/B/X/Y, Sticks)
    8. **Steam Deck** (gray screen, L1/R1/L2/R2, trackpads, View, Menu, STEAM, Quick Access, D-Pad, A/B/X/Y, Sticks + Black & Alternative themes)
    9. **Steam Controller** (LB/RB, LT/RT, Left/Right Touchpads, Left Stick, Back, Forward, Steam, A/B/X/Y, plus visible `LG` / `RG` grip buttons + Black & White themes)
    10. **Arcade Stick** (8 action/shoulder buttons + Joystick)
    11. **Simple Gamepad** (clean Xbox-labeled layout without overlapping multi-platform text)
  - Supports full-interior hover (`:pointerover`), click selection (`.selected`), tooltips, theme/color switching, and per-controller profile saving.
  - **Mouse & Keyboard Mapping**: Customizable navigation keys (`NavUpKey`, `NavDownKey`, `NavLeftKey`, `NavRightKey`, `NavConfirmKey`, `NavBackKey`, `NavCloseKey`, `NavTabKey`) with capture buttons.

## 5. Real Controller Listener & Device-Aware Control Hints
- **Status**: Implemented & Verified
- **Files**:
  - `src/RadialLauncher.Core/Interfaces/Interfaces.cs`
  - `src/RadialLauncher.Infrastructure/Platform/GamepadInputService.cs`
  - `src/RadialLauncher.Infrastructure/Platform/BatteryStatusService.cs`
  - `src/RadialLauncher.App/Services/InputDeviceTracker.cs`
  - `src/RadialLauncher.App/Controls/InputHintsBar.axaml` & `.axaml.cs`
  - `src/RadialLauncher.App/Services/AppCoordinator.cs`
- **How it works**:
  - **Controller Listener**: `GamepadInputService` supports optional SDL2 `GameController` (macOS/Linux/Windows when `libSDL2` is present), XInput (Windows), and `/dev/input/js0` (Linux), emitting `StickMoved` and `ButtonPressed` across all standard buttons and triggers.
  - **Menu Control & Open**: `AppCoordinator.HandleGamepadButton` dispatches `OpenMenu` (gated by `OpenMenuWithController`), `CloseMenu`, `Confirm`, `Back`, `NavigateUp/Down/Left/Right`, and `NextPage/PreviousPage` using the active `ControllerProfile`. Configurable under **Key Binding** (`EnableGamepad`, `OpenMenuWithController`).
  - **Dynamic Bottom Hints Bar**: `InputHintsBar` switches live between **Keyboard & Mouse**, **Xbox**, and **PlayStation** button glyphs based on `InputDeviceTracker.CurrentDevice` across all 5 menu windows.

## 6. Feedback & Battery Indicator (Laptop + Multiple Controllers)
- **Status**: Implemented & Verified
- **Files**: `BatteryStatusService.cs`, `GamepadInputService.cs`, `InputHintsBar.axaml.cs`, `AppCoordinator.cs`
- **How it works**:
  - **Rumble & Lightbar Feedback**: Opening the menu triggers controller rumble (when `EnableGamepadRumble` is enabled) and sets the controller LED/lightbar color via `SDL_GameControllerSetLED` to the configured `AccentColorHex`.
  - **Battery Pill**: Reads laptop battery (`pmset` on macOS, `GetSystemPowerStatus` on Windows, `/sys/class/power_supply/BAT*` on Linux) and all connected controllers (SDL2 `SDL_JoystickCurrentPowerLevel`, XInput `XInputGetBatteryInformation` slots `0..3`, or Linux `/sys/class/power_supply/*`), displaying them in the bottom `BatteryPill`.

## 7. Trigger Setup Wizard
- **Status**: Implemented & Verified
- **Files**: `src/RadialLauncher.App/Views/TriggerWizardWindow.axaml` & `.axaml.cs`, `ManageWindow.axaml`, `HelpWindow.axaml`
- **How it works**:
  - Toggleable via `EnableTriggerWizard` in **Key Binding** and launchable from both **Key Binding** and **Help**.
  - Captures keyboard keys or mouse buttons (`"Press the trigger button now"`) and generates ready-to-copy/save configs for **AutoHotkey v2 / AutoHotInterception** (Windows, with `RButton` warning), **Input Remapper + KDE** (Bazzite/Linux), and **Karabiner-Elements** (macOS).

## 8. Help Window, Rendered Guides & Dual-Boot Scripts
- **Status**: Implemented & Verified
- **Files**: `src/RadialLauncher.App/Views/HelpWindow.axaml` & `.axaml.cs`, `src/RadialLauncher.App/Helpers/MarkdownRenderer.cs`, `src/RadialLauncher.App/Resources/HelpResources.resx`
- **How it works**:
  - **Remapping & Overview** tab: OS-specific instructions for Windows, Linux/Bazzite, and macOS.
  - **Setup Guide** tab: Renders `Windows_Guide.md`, `Bazzite_Guide.md`, and `macOS_Guide.md` from `Assets/Guide/` using `MarkdownRenderer.Render(...)`, auto-selecting the current OS.
  - **Dual-Boot Scripts** tab: Renders `reboot-to-windows.sh` (`efibootmgr`) and `reboot-to-bazzite.ps1` (`bcdedit`) with BitLocker/Fast Boot and localization warnings.

## 9. Personal Media (`Assets/myMedia`) & Localization (`.resx`)
- **Status**: Implemented & Verified
- **Files**: `.gitignore`, `src/RadialLauncher.App/Services/SplashAssetsService.cs`, `src/RadialLauncher.App/Resources/AppResources.*.resx`, `src/RadialLauncher.App/Resources/AppStrings.cs`
- **How it works**:
  - `.gitignore` excludes `src/RadialLauncher.App/Assets/myMedia/` (and `MyMedia/` / `MyMeida/`) while keeping `ControllerMaps/`, `Controllers/`, `Guide/`, and `tray-icon.png` tracked.
  - `SplashAssetsService` reads and manages images/sounds from `Assets/myMedia/` for the startup splash screen, Splash Assets add/remove manager, and per-profile activation image/sound dropdowns.
  - Localized strings are maintained in `AppResources.resx` (English), `AppResources.fa.resx` (Persian), `AppResources.it.resx` (Italian), and `AppResources.nl.resx` (Dutch).
  - Third-party notices are documented in `THIRD-PARTY-NOTICES.md`.
