# Publishing a new version of RadialLauncher on GitHub

> How the in-app updater finds and installs a release: see [UPDATER.md](UPDATER.md).

## How to bump the version (the short version)
The app's version lives in one line of `src/RadialLauncher.App/RadialLauncher.App.csproj`:

```xml
<Version>1.0.8</Version>
```

1. Change it to a **higher** number (`1.0.9`, or `1.1.0` for bigger changes, `2.0.0` for breaking ones). Format: `major.minor.patch`.
2. `git add -A`, `git commit -m "v1.0.9"`, `git push`.
3. GitHub Actions builds and publishes release `v1.0.9`; apps with an older version are offered the update.

Or let the script do steps 1-2: `scripts/bump-version.sh 1.0.9 push`.
A push **without** a higher version publishes nothing (the release for that version already exists).

## Automatic (recommended)
`.github/workflows/release.yml` builds the three zips and creates the release for you:

1. Raise `<Version>` in `src/RadialLauncher.App/RadialLauncher.App.csproj` (for example `1.0.1`).
2. `git commit` and `git push` to `main`.
3. GitHub Actions publishes win / linux / osx zips and creates release `v1.0.1`. (It does nothing when the tag for that version already exists, so pushing without bumping the version does not release.)

Check progress in the repository's **Actions** tab. Once the release is there, any older app finds it through Settings → Updates.
The manual steps below do the same thing by hand.

RadialLauncher checks `https://api.github.com/repos/Hos3ein3/Avalonia.RadialLauncher/releases/latest`
(Settings → Updates → *Update URL*). When the latest release has a **higher version** than the running app, the user is asked
*"Download & install?"*. If they accept, the app downloads the release `.zip` for their OS, replaces its own files and restarts.

## 1. Bump the version
Edit `src/RadialLauncher.App/RadialLauncher.App.csproj`:

```xml
<Version>1.1.0</Version>
```

The version must be `major.minor.patch`. The tag you create in step 4 must be the same number (`v1.1.0`).

## 2. Publish one zip per operating system
From the repository root:

```bash
dotnet publish src/RadialLauncher.App -c Release -r win-x64   --self-contained -o publish/win-x64
dotnet publish src/RadialLauncher.App -c Release -r linux-x64 --self-contained -o publish/linux-x64
dotnet publish src/RadialLauncher.App -c Release -r osx-arm64 --self-contained -o publish/osx-arm64
```

## 3. Zip each folder – the file name matters
The updater picks the asset by OS keyword in the file name, so use:

| OS      | File name                          |
|---------|------------------------------------|
| Windows | `RadialLauncher-win-x64.zip`       |
| Linux   | `RadialLauncher-linux-x64.zip`     |
| macOS   | `RadialLauncher-osx-arm64.zip`     |

```bash
cd publish/win-x64   && zip -r ../RadialLauncher-win-x64.zip .   && cd ../..
cd publish/linux-x64 && zip -r ../RadialLauncher-linux-x64.zip . && cd ../..
cd publish/osx-arm64 && zip -r ../RadialLauncher-osx-arm64.zip . && cd ../..
```

Put the app files at the top level of the zip (a single wrapper folder is also accepted).

## 4. Create the GitHub release
1. GitHub → your repository → **Releases** → **Draft a new release**.
2. **Choose a tag** → type `v1.1.0` → *Create new tag on publish*.
3. Title: `RadialLauncher 1.1.0`. In the description write what changed (the first 500 characters are shown to the user).
4. Drag the three `.zip` files into **Attach binaries**.
5. Leave *pre-release* unticked (pre-releases are ignored by `/releases/latest`) and click **Publish release**.

Or with the GitHub CLI:

```bash
gh release create v1.1.0 publish/RadialLauncher-*.zip --title "RadialLauncher 1.1.0" --notes "What's new…"
```

## 5. What the user sees
* On startup (if *Check on startup* is on) or via **Settings → Updates → Check now**, a dialog offers **Download & install**.
* The app downloads the zip, unpacks it into a temp folder, starts a small helper script, and quits.
  The script waits for the app to close, copies the new files over the install folder and starts the app again.
* Their settings (`menu.json`, game art, uploaded media in `Assets/myMedia`, the credentials vault) live in the data folder, not the install folder, so they are kept.
* After an update the app opens **Settings** once, so the user can see what is new.

## Troubleshooting
* *"Update available" but only "Open release page"* – no `.zip` asset matched the user's OS; check the file names above.
* *Nothing is found* – the repository must be public, and the release must not be a draft or pre-release.
* *Windows install folder not writable* (e.g. `C:\Program Files`) – install the app in a user-writable folder, or run it as administrator once to update.
