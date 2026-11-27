# RadialLauncher

RadialLauncher is a cross-platform background desktop application built with **.NET 8** and **Avalonia UI 11**. It provides a fast, customizable launcher for applications, system actions, timers, and devices using a pointer (mouse, air mouse, trackpad, or remote), keyboard, or gamepad.

## Features

- **Multiple Menu Styles** (`Auto`, `Radial`, `Classic`, `Windows8Tiles`, `Spotlight`, `DockBar`):
  - **Radial UI**: Borderless, transparent, always-on-top concentric ring menu with a center hub (title, subtitle, countdown timer ring, `↓ Back` button), customizable ring capacity (6, 8, 10, 12 slices), hover-expand delay, optional dwell-to-click, and smooth two-finger trackpad scrubbing.
  - **Windows 8 Tiles**: Full-screen Start-style tile grid with configurable per-item tile sizes (`Auto`, `Small`, `Square`, `Wide`), animated open/close & page transitions, breadcrumbs, and search.
  - **Spotlight**: Compact floating search-and-launch palette with folder navigation and keyboard shortcuts.
  - **Dock Bar**: Bottom-center floating dock bar with folder navigation and quick-launch icons.
  - **Classic UI (Fallback)**: Standard decorated, resizable window with breadcrumbs and large (`>= 48 px`) buttons. Automatically used in `Auto` mode when transparency is unavailable.
- **Themes, Opacity & Blur**:
  - `Follow system`, `Light`, and `Dark` base modes plus built-in color themes.
  - **Menu opacity** (`30–100%`) controls the menu and its icons; **Background blur** (`0–100%`) controls the backdrop behind the menu (`0%` = 100% transparent background; `>0%` = blurred background on supported OSes).
- **Launch & Action Types**: `Executable`, `Flatpak`, `DesktopOrUrl`, `MediaAction`, `RunningApp`, `KeyboardShortcut`, `TimerAction` (Pomodoro/countdown with custom duration & audio chime), `FocusAction` (Presentation / Do Not Disturb toggle), `AudioDeviceAction`, and `DisplayAction`.
- **Manage & Settings window**:
  - **Menu Editor**: Tree view, drag-and-drop reordering, Installed Apps picker, inline validation, icon picker, Test Launch, Import/Export JSON, and live preview.
  - **Settings**: Menu style, Theme & Color Theme, Menu opacity, Background blur, UI scale, Target screen, Hotkey, Screen Corner Docks, Per-category sizing, Trackpad scrubbing, Gamepad navigation & rumble, and Start with system.
- **Single instance & Tray icon**: Named pipe (Windows/macOS) or Unix domain socket under `$XDG_RUNTIME_DIR/RadialLauncher/ipc.sock` (Linux).
- **Security & Storage**: Atomic JSON writes (`menu.json` v2 with v1 migration), user-only file permissions (`0600`/`0700` on Unix), corrupted config backup, and rolling daily logs.

---

## Build and Run from Source

### Prerequisites
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

### Build & Test
```bash
dotnet restore
dotnet build
dotnet test
```

### Run from Source
```bash
dotnet run --project src/RadialLauncher.App              # Background tray mode
dotnet run --project src/RadialLauncher.App -- --show    # Open menu
dotnet run --project src/RadialLauncher.App -- --manage  # Open Manage & Settings
dotnet run --project src/RadialLauncher.App -- --help-page # Open OS Help page
```

---

## How to Publish for All OSes (Windows, macOS, Bazzite, Ubuntu)

All release builds use `dotnet publish` against `src/RadialLauncher.App/RadialLauncher.App.csproj` with `--self-contained true` so end users do **not** need the .NET 8 Runtime installed.

### 1. Windows (`win-x64` / `win-arm64`)

#### Portable Single-File `.exe`
Run in PowerShell (from the repository root):
```powershell
dotnet publish src/RadialLauncher.App/RadialLauncher.App.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -o ./dist/win-x64

Rename-Item ./dist/win-x64/RadialLauncher.App.exe RadialLauncher.exe
```
*(For Windows on ARM, replace `win-x64` with `win-arm64`.)*

#### Optional: Windows Installer (`RadialLauncher-Setup.exe`)
1. Install [Inno Setup](https://jrsoftware.org/isinfo.php).
2. Create `installer.iss`:
   ```ini
   [Setup]
   AppName=RadialLauncher
   AppVersion=1.0.0
   DefaultDirName={autopf}\RadialLauncher
   DefaultGroupName=RadialLauncher
   OutputDir=.\dist
   OutputBaseFilename=RadialLauncher-Setup
   Compression=lzma2
   SolidCompression=yes

   [Files]
   Source: ".\dist\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

   [Icons]
   Name: "{group}\RadialLauncher"; Filename: "{app}\RadialLauncher.exe"
   Name: "{group}\RadialLauncher (Show Menu)"; Filename: "{app}\RadialLauncher.exe"; Parameters: "--show"
   Name: "{group}\Manage RadialLauncher"; Filename: "{app}\RadialLauncher.exe"; Parameters: "--manage"
   ```
3. Compile with:
   ```powershell
   iscc installer.iss
   ```

---

### 2. macOS (`osx-arm64` Apple Silicon / `osx-x64` Intel)

1. Publish the self-contained macOS binary (`osx-arm64` for Apple Silicon, or `osx-x64` for Intel):
   ```bash
   RID=osx-arm64   # or osx-x64
   dotnet publish src/RadialLauncher.App/RadialLauncher.App.csproj \
     -c Release -r "$RID" --self-contained true \
     -o "./dist/$RID"
   ```
2. Package into a `.app` bundle (`LSUIElement=true` runs it as a menu-bar/tray app without a Dock icon):
   ```bash
   APP_DIR="./dist/RadialLauncher.app"
   rm -rf "$APP_DIR"
   mkdir -p "$APP_DIR/Contents/MacOS" "$APP_DIR/Contents/Resources"
   cp -R "./dist/$RID/"* "$APP_DIR/Contents/MacOS/"
   chmod +x "$APP_DIR/Contents/MacOS/RadialLauncher.App"

   cat << 'EOF' > "$APP_DIR/Contents/Info.plist"
   <?xml version="1.0" encoding="UTF-8"?>
   <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
   <plist version="1.0">
   <dict>
     <key>CFBundleName</key>
     <string>RadialLauncher</string>
     <key>CFBundleDisplayName</key>
     <string>RadialLauncher</string>
     <key>CFBundleIdentifier</key>
     <string>com.radiallauncher.app</string>
     <key>CFBundleVersion</key>
     <string>1.0.0</string>
     <key>CFBundleShortVersionString</key>
     <string>1.0.0</string>
     <key>CFBundleExecutable</key>
     <string>RadialLauncher.App</string>
     <key>CFBundlePackageType</key>
     <string>APPL</string>
     <key>LSUIElement</key>
     <true/>
     <key>NSHighResolutionCapable</key>
     <true/>
   </dict>
   </plist>
   EOF
   ```
3. Sign and create a `.dmg` disk image:
   ```bash
   codesign --force --deep --sign - "$APP_DIR"
   hdiutil create -volname "RadialLauncher" -srcfolder "$APP_DIR" -ov -format UDZO "./dist/RadialLauncher-$RID.dmg"
   ```
   *(For public distribution outside your own Mac, sign with a Developer ID Application certificate and notarize with `xcrun notarytool`.)*

---

### 3. Bazzite (Immutable Fedora / KDE Plasma)

Because Bazzite has an immutable `/` filesystem and Flatpak sandboxes block launching arbitrary host apps without extra portal permissions, publish a **user-local self-contained binary** and install it under `~/.local`:

1. Publish for `linux-x64`:
   ```bash
   dotnet publish src/RadialLauncher.App/RadialLauncher.App.csproj \
     -c Release -r linux-x64 --self-contained true \
     -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
     -o ./dist/bazzite-x64
   mv ./dist/bazzite-x64/RadialLauncher.App ./dist/bazzite-x64/RadialLauncher
   chmod +x ./dist/bazzite-x64/RadialLauncher
   ```
2. Install to `~/.local/bin` and register a KDE desktop entry:
   ```bash
   mkdir -p ~/.local/bin ~/.local/share/applications
   cp ./dist/bazzite-x64/RadialLauncher ~/.local/bin/RadialLauncher
   cat << 'EOF' > ~/.local/share/applications/radiallauncher.desktop
   [Desktop Entry]
   Type=Application
   Name=RadialLauncher
   Comment=Radial application launcher
   Exec=%h/.local/bin/RadialLauncher
   Terminal=false
   Categories=Utility;
   EOF
   ```
3. *(Optional)* Bind a KDE Plasma shortcut (`System Settings > Keyboard > Shortcuts > Add New > Command`) to `~/.local/bin/RadialLauncher --show`.
4. *(Optional)* Package a portable tarball for distribution:
   ```bash
   tar -czf ./dist/RadialLauncher-bazzite-x64.tar.gz -C ./dist/bazzite-x64 .
   ```

---

### 4. Ubuntu (`linux-x64` / `linux-arm64`)

#### Option A: Portable Single-File Binary & Tarball
```bash
dotnet publish src/RadialLauncher.App/RadialLauncher.App.csproj \
  -c Release -r linux-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -o ./dist/ubuntu-x64
mv ./dist/ubuntu-x64/RadialLauncher.App ./dist/ubuntu-x64/RadialLauncher
chmod +x ./dist/ubuntu-x64/RadialLauncher
tar -czf ./dist/RadialLauncher-ubuntu-x64.tar.gz -C ./dist/ubuntu-x64 .
```

#### Option B: `.deb` Package (Ubuntu / Debian)
1. After publishing `./dist/ubuntu-x64/RadialLauncher` above, assemble the `.deb` staging tree:
   ```bash
   PKG_DIR="./dist/radiallauncher_1.0.0_amd64"
   rm -rf "$PKG_DIR"
   mkdir -p "$PKG_DIR/DEBIAN" \
            "$PKG_DIR/usr/local/bin" \
            "$PKG_DIR/usr/share/applications"

   cp ./dist/ubuntu-x64/RadialLauncher "$PKG_DIR/usr/local/bin/RadialLauncher"
   chmod 0755 "$PKG_DIR/usr/local/bin/RadialLauncher"

   cat << 'EOF' > "$PKG_DIR/usr/share/applications/radiallauncher.desktop"
   [Desktop Entry]
   Type=Application
   Name=RadialLauncher
   Comment=Cross-platform radial & tile application launcher
   Exec=/usr/local/bin/RadialLauncher
   Terminal=false
   Categories=Utility;
   EOF

   cat << 'EOF' > "$PKG_DIR/DEBIAN/control"
   Package: radiallauncher
   Version: 1.0.0
   Section: utils
   Priority: optional
   Architecture: amd64
   Depends: libx11-6, libice6, libsm6, libfontconfig1
   Maintainer: RadialLauncher
   Description: Cross-platform radial and tile application launcher
   EOF

   dpkg-deb --build "$PKG_DIR" ./dist/radiallauncher_1.0.0_amd64.deb
   ```
2. Install on Ubuntu:
   ```bash
   sudo apt install ./dist/radiallauncher_1.0.0_amd64.deb
   ```
   *(On Ubuntu GNOME, install the "AppIndicator and KStatusNotifierItem Support" extension if tray icons are not shown by default, or bind a custom shortcut in `Settings > Keyboard > Custom Shortcuts` to `/usr/local/bin/RadialLauncher --show`.)*

---

## Known Limits (Wayland & Desktop Environments)

- **Wayland global hotkeys & window positioning**: Wayland compositors do not allow background apps to register global hotkeys or set global window coordinates. Bind a KDE shortcut (`System Settings > Keyboard > Shortcuts > Add New > Command`) to `RadialLauncher --show`; on Linux the radial menu centres on screen.
- **Wayland transparency & focus**: Some compositors may refuse window activation or transparency. `RadialMenuWindow` retries activation and keeps an idle-timeout fallback if focus is withheld, and `Auto` mode falls back to **Classic UI** when transparency is unavailable.
- **Background blur**: Supported on Windows and macOS (`AcrylicBlur`); disabled on Linux where Avalonia 11 does not expose a universal Wayland compositor blur protocol.
- **Sandboxed Flatpak builds**: A Flatpak-packaged RadialLauncher cannot launch arbitrary host applications without extra Flatpak permissions (`talk-name=org.freedesktop.Flatpak` / host spawn). Use the self-contained Linux publish above.
- **Linux tray icons**: Requires `StatusNotifierItem` support (included in KDE Plasma).

---

## Assumptions & Real-Device Testing Checklist

- **Tested in this workspace (macOS arm64)**: Build, 65/65 xUnit tests, primary launch with `--show`, and secondary-instance IPC (`--show`, exit code `0`).
- **Needs testing on real target devices**:
  1. **Linux (Bazzite / KDE Plasma Wayland & XWayland)**: Verify transparent borderless `RadialMenuWindow` focus/activation, `Auto` -> `Classic` fallback behavior, `StatusNotifierItem` tray icon, and `input-remapper` + KDE Plasma 6 `Shortcuts > Add New > Command`.
  2. **Windows**: Verify `AcrylicBlur`, Start Menu app discovery, `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\RadialLauncher.cmd` autostart, and AutoHotkey/PowerToys remote key mapping.
  3. **Multi-monitor & HiDPI**: Verify menu placement and scaling at **100%**, **150%**, and **200%** DPI on all target OSes.
  4. **Air mouse ergonomics**: Verify 48 px+ hit targets, 12 px center dead zone, hover-expand delay (100–400 ms), and dwell-to-click with a physical air mouse.
