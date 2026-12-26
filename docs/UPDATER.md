# The RadialLauncher updater

RadialLauncher updates itself from **GitHub Releases**. This page explains what the user sees, what happens behind the scenes, how a release is published, and what to check when something goes wrong.

- [What the user sees](#what-the-user-sees)
- [Settings](#settings)
- [How it works, step by step](#how-it-works-step-by-step)
- [How a release is published](#how-a-release-is-published)
- [Versions and which file is downloaded](#versions-and-which-file-is-downloaded)
- [What an update replaces (and what it never touches)](#what-an-update-replaces-and-what-it-never-touches)
- [Install on each operating system](#install-on-each-operating-system)
- [After the update](#after-the-update)
- [Sample code: build your own updater](#sample-code-build-your-own-updater-c-and-avalonia)
- [Security notes](#security-notes)
- [Troubleshooting](#troubleshooting)
- [For forks and testing](#for-forks-and-testing)

---

## What the user sees

1. When RadialLauncher starts (if *Check on startup* is on) it quietly asks GitHub whether a newer release exists. Nothing is shown when you are up to date.
2. If there is a newer version, a prompt appears, styled like the rest of the launcher:
   - the new version number, the version you have, and the first lines of the release notes
   - **Update now** (the focused button), **Not now**
   - a check box *Install updates automatically from now on*
3. **Update now** downloads the update (a progress bar is shown), unpacks it, and RadialLauncher **restarts itself** on the new version.
4. If you ticked *automatically*, later updates skip the question: the prompt only shows progress while it downloads and restarts.
5. After the restart, **Settings opens once** and a toast says *"RadialLauncher was updated to x.y.z"*.

The prompt works with a controller like every other dialog (D-pad to choose, **A** to press, **B** for *Not now*).

You can also update by hand at any time: **Settings → Updates & Diagnostics → Check now**.

---

## Settings

Settings → **Updates & Diagnostics**:

| Setting | Default | Meaning |
|---|---|---|
| Check GitHub Releases on startup | on | Look for a new version each time the app starts. Only the version check is sent; no personal data. |
| Install updates automatically | off | Download, replace the files and restart without asking. Needs *Check on startup*. |
| Update URL | `https://api.github.com/repos/Hos3ein3/Avalonia.RadialLauncher/releases/latest` | Where the latest release is read from. |
| Check now | | Runs the same check immediately and shows the result. |

---

## How it works, step by step

```
start ──► UpdateCheckService ──► GitHub API: releases/latest
                                      │  tag_name, body (notes), assets[]
                                      ▼
                         compare tag with the running version
                                      │ newer?
                       no ◄───────────┴───────────► yes
                  (nothing shown)                    │
                                      pick the .zip for this OS / CPU
                                                     │
                                         prompt (or automatic)
                                                     │ Update now
                                                     ▼
                              UpdateInstaller: download → unpack → helper script
                                                     │
                                      app quits, helper copies files, app restarts
                                                     │
                              just-updated marker ──► Settings opens once
```

### 1. The check (`UpdateCheckService`)

- Sends one HTTPS `GET` to the Update URL with a 6 second timeout. Failures (offline, rate limit, GitHub down) are silent on startup and shown as a message when you press *Check now*.
- Reads `tag_name` (for example `v1.1.1`), `html_url`, the release notes (`body`) and the list of `assets`.
- Strips a leading `v` from the tag and compares it with the running version as `major.minor.patch`. Only a **higher** version counts as an update; the same or an older one does not.
- Draft releases and pre-releases are ignored by GitHub's `releases/latest` endpoint, so they are never offered.

### 2. Choosing the file

Among the release assets only `.zip` files are considered. The file for your system is picked by its name:

| OS | The name must contain |
|---|---|
| Windows | `win` |
| Linux | `linux` |
| macOS | `osx`, `mac` or `darwin` |

If several match, the CPU decides: `arm` in the name for ARM processors, otherwise `x64`. If the release has just one zip and nothing matches, that one is used. If no zip fits, the prompt offers **Open release page** instead of *Update now* so the user can download manually.

The release workflow names its files `RadialLauncher-win-x64.zip`, `RadialLauncher-linux-x64.zip` and `RadialLauncher-osx-arm64.zip`.

### 3. Downloading and unpacking (`UpdateInstaller`)

- The zip is streamed to a temporary folder (`RadialLauncher-update-xxxxxxxx` inside the system temp folder) with a progress report; the timeout is 20 minutes.
- It is extracted to `new/`. If the zip wraps everything in a single folder, that folder is unwrapped automatically.

### 4. Replacing the files

A running program cannot overwrite itself, so the installer writes a tiny helper script and starts it before the app quits:

- **Windows** (`apply-update.bat`): waits until the app's process id has ended (`tasklist` loop), copies the new files over the install folder with `xcopy /E /Y /I /Q`, then starts the app again.
- **Linux and macOS** (`apply-update.sh`): waits with `kill -0 <pid>`, copies with `cp -R`, makes the executable runnable (`chmod +x`), and starts it again with `nohup`.

Right before quitting, the app writes a small marker file (`just-updated.txt` in its data folder) with the new version number.

---

## How a release is published

Publishing is automatic. The version lives in one line of `src/RadialLauncher.App/RadialLauncher.App.csproj`:

```xml
<Version>1.1.1</Version>
```

1. Raise the number (or run `scripts/bump-version.sh 1.1.1`).
2. Commit and push to `main` (or run the script with `push`).
3. The GitHub Actions workflow `.github/workflows/release.yml`:
   - reads the version and checks whether the tag `v<version>` already exists
   - if not, runs `dotnet publish` for `win-x64`, `linux-x64` and `osx-arm64` (self-contained, so users need no .NET install), zips each one, and creates the release `v<version>` with generated notes
   - if the tag exists, it does nothing, so a push **without** a higher version publishes nothing

Watch the run in the repository's **Actions** tab. Once the release shows on the **Releases** page, running apps find it on their next check.

Manual publishing (zip it yourself and attach it to a release) is described in [UPDATING.md](UPDATING.md).

---

## Versions and which file is downloaded

- Use three numbers: `major.minor.patch` (`1.1.1`). Raise **patch** for fixes, **minor** for new features, **major** for breaking changes.
- The tag is `v` plus the same number. The running app reads its own version from the build, so the csproj `<Version>` and the release tag must match.
- Pre-releases and drafts are not offered.

---

## What an update replaces (and what it never touches)

| Replaced | Kept |
|---|---|
| The program files in the install folder | `menu.json` (your menus and settings) |
| Built-in assets that ship with the app | Uploaded media (`Assets/myMedia`, stored in your data folder) |
| | The encrypted credentials vault |
| | Logs and diagnostics |

Your data lives in the user data folder (`%APPDATA%\RadialLauncher` on Windows, `~/Library/Application Support/RadialLauncher` on macOS, `~/.local/share/RadialLauncher` on Linux), not in the install folder.

Because files are **copied over** the old ones, a file you added to the install folder by hand is left alone, and a file the new version no longer ships stays behind. Keep your own media in the media manager (Settings → Media), not in the install folder.

---

## Install on each operating system

| OS | Notes |
|---|---|
| **Windows** | The install folder must be writable by you (for example `%LOCALAPPDATA%\RadialLauncher` or a folder under your user). In `C:\Program Files` run the app once as administrator to update, or move it. Windows SmartScreen may ask about the new exe because it is not code-signed. |
| **Linux** | Works for a folder you own (`~/.local/share/RadialLauncher`, `~/Applications`). The helper needs `/bin/sh`, which every distribution has. On immutable systems such as Bazzite, keep the app in your home folder. |
| **macOS** | Works for a folder you own. The unsigned binary may need *right-click → Open* the first time; the updater does not remove the quarantine flag. |

---

## After the update

- The app restarts by itself within a second or two.
- **Settings opens once** so you can see the new version's options, and a toast confirms the version. The marker file is deleted straight away, so this happens only once per update.
- If the app does not come back, see [Troubleshooting](#troubleshooting).

---

## Sample code: build your own updater (C# and Avalonia)

A small, self-contained version of the same idea, for any Avalonia 11 / .NET 8 app that publishes zips on GitHub Releases. It compiles as is (only `Avalonia` is needed). Replace `<owner>/<repo>` with your repository and name your release zips `MyApp-win-x64.zip`, `MyApp-linux-x64.zip`, `MyApp-osx-arm64.zip`.

The app's version comes from the project file, and the release tag must match it:

```xml
<PropertyGroup>
  <Version>1.2.3</Version>          <!-- release tag: v1.2.3 -->
</PropertyGroup>
```

### 1. `UpdateChecker.cs` — is there a newer release?

```csharp
// 1) Check GitHub for a newer release ---------------------------------------------------------------
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

public sealed record UpdateInfo(Version Latest, string Notes, string? DownloadUrl, string ReleasePage);

public static class UpdateChecker
{
    // https://api.github.com/repos/<owner>/<repo>/releases/latest  (drafts and pre-releases are never returned)
    public static async Task<UpdateInfo?> CheckAsync(string latestReleaseUrl, CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("MyApp-Updater/1.0");   // GitHub rejects requests without a user agent

        using var response = await http.GetAsync(latestReleaseUrl, ct);
        if (!response.IsSuccessStatusCode)
            return null;                                                       // offline, rate limit (403), no release yet (404)

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;

        var tag = root.GetProperty("tag_name").GetString() ?? "";              // "v1.2.3"
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest))
            return null;

        var current = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0);
        if (latest <= new Version(current.Major, current.Minor, Math.Max(0, current.Build)))
            return null;                                                       // up to date

        var zips = root.GetProperty("assets").EnumerateArray()
            .Select(a => (Name: a.GetProperty("name").GetString() ?? "", Url: a.GetProperty("browser_download_url").GetString()))
            .Where(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return new UpdateInfo(
            latest,
            root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "",
            PickZipForThisSystem(zips)?.Url,
            root.GetProperty("html_url").GetString() ?? "");
    }

    // The zip for this OS and CPU is chosen by its file name: RadialLauncher-win-x64.zip, -linux-x64.zip, -osx-arm64.zip
    public static (string Name, string? Url)? PickZipForThisSystem(IReadOnlyList<(string Name, string? Url)> zips)
    {
        var os = OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        var cpu = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm" : "x64";
        var forOs = zips.Where(z => z.Name.Contains(os, StringComparison.OrdinalIgnoreCase)).ToList();
        return forOs.FirstOrDefault(z => z.Name.Contains(cpu, StringComparison.OrdinalIgnoreCase)) is { } hit
            ? hit
            : forOs.Cast<(string, string?)?>().FirstOrDefault();
    }
}
```

### 2. `UpdateInstaller.cs` — download, unpack, replace the files after the app quits

```csharp
using System.Diagnostics;
using System.IO.Compression;

// 2) Download, unpack and start a helper that replaces the files after the app has quit -------------
public static class UpdateInstaller
{
    public static async Task PrepareAsync(string zipUrl, IProgress<double>? progress, CancellationToken ct = default)
    {
        var work = Path.Combine(Path.GetTempPath(), "myapp-update-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(work);
        var zipPath = Path.Combine(work, "update.zip");

        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(20) })
        using (var response = await http.GetAsync(zipUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? 0;
            await using var source = await response.Content.ReadAsStreamAsync(ct);
            await using var target = File.Create(zipPath);
            var buffer = new byte[81920];
            long done = 0;
            int n;
            while ((n = await source.ReadAsync(buffer, ct)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, n), ct);
                done += n;
                if (total > 0) progress?.Report(done / (double)total);
            }
        }

        var extracted = Path.Combine(work, "new");
        ZipFile.ExtractToDirectory(zipPath, extracted);
        var payload = Directory.GetFiles(extracted).Length == 0 && Directory.GetDirectories(extracted).Length == 1
            ? Directory.GetDirectories(extracted)[0]               // the zip wrapped everything in one folder
            : extracted;

        var installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var exe = Environment.ProcessPath!;
        var pid = Environment.ProcessId;

        // A running program cannot overwrite itself: a tiny script waits for this process to exit, copies the files, starts the app again.
        if (OperatingSystem.IsWindows())
        {
            var bat = Path.Combine(work, "apply-update.bat");
            File.WriteAllText(bat, string.Join("\r\n",
                "@echo off",
                ":wait",
                $"tasklist /FI \"PID eq {pid}\" 2>NUL | find \"{pid}\" >NUL",
                "if not errorlevel 1 (timeout /t 1 /nobreak >NUL & goto wait)",
                $"xcopy \"{payload}\\*\" \"{installDir}\\\" /E /Y /I /Q >NUL",
                $"start \"\" \"{exe}\""));
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{bat}\"") { CreateNoWindow = true, UseShellExecute = false });
        }
        else
        {
            var sh = Path.Combine(work, "apply-update.sh");
            File.WriteAllText(sh, string.Join("\n",
                "#!/bin/sh",
                $"while kill -0 {pid} 2>/dev/null; do sleep 1; done",
                $"cp -R \"{payload}/.\" \"{installDir}/\"",
                $"chmod +x \"{exe}\" 2>/dev/null",
                $"nohup \"{exe}\" >/dev/null 2>&1 &"));
            Process.Start(new ProcessStartInfo("/bin/sh", $"\"{sh}\"") { UseShellExecute = false });
        }
        // The caller must now quit the application so the helper can replace the files.
    }
}
```

### 3. `UpdatePrompt.cs` — an Avalonia prompt with a progress bar

```csharp
// 3) An Avalonia prompt that ties it together ------------------------------------------------------
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Threading;

public static class UpdatePrompt
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/<owner>/<repo>/releases/latest";

    /// <summary>Call once after the main window is shown (for example from App.OnFrameworkInitializationCompleted).</summary>
    public static async Task CheckOnStartupAsync()
    {
        var update = await Task.Run(() => UpdateChecker.CheckAsync(LatestReleaseUrl));    // network work off the UI thread
        if (update is null)
            return;
        await Dispatcher.UIThread.InvokeAsync(() => Show(update));
    }

    private static void Show(UpdateInfo update)
    {
        var progress = new ProgressBar { Minimum = 0, Maximum = 1, IsVisible = false };
        var status = new TextBlock { IsVisible = false, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var install = new Button { Content = update.DownloadUrl is null ? "Open release page" : "Update now", MinHeight = 44 };
        var later = new Button { Content = "Not now", MinHeight = 44 };

        var window = new Window
        {
            Title = "Update available",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = $"Version {update.Latest} is available", FontSize = 18, FontWeight = Avalonia.Media.FontWeight.SemiBold },
                    new TextBlock { Text = update.Notes.Length > 400 ? update.Notes[..400] + "…" : update.Notes, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Opacity = 0.75 },
                    progress,
                    status,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { install, later } }
                }
            }
        };

        later.Click += (_, _) => window.Close();
        install.Click += async (_, _) =>
        {
            if (update.DownloadUrl is null)
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(update.ReleasePage) { UseShellExecute = true });
                window.Close();
                return;
            }

            install.IsEnabled = false;
            progress.IsVisible = status.IsVisible = true;
            status.Text = "Downloading the update…";
            try
            {
                await UpdateInstaller.PrepareAsync(update.DownloadUrl, new Progress<double>(p => progress.Value = p));
                status.Text = "Installing… the app restarts in a moment.";
                await Task.Delay(800);
                // quit so the helper script can replace the files and start the new version
                (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
            }
            catch (Exception ex)
            {
                status.Text = "Update failed: " + ex.Message;
                install.Content = "Try again";
                install.IsEnabled = true;
            }
        };

        window.Show();
    }
}
```

### 4. Hook it up

```csharp
public override void OnFrameworkInitializationCompleted()
{
    if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
    {
        desktop.MainWindow = new MainWindow();
        desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        _ = UpdatePrompt.CheckOnStartupAsync();          // fire and forget; failures are silent
    }
    base.OnFrameworkInitializationCompleted();
}
```

### Notes on the sample

- **Version rule:** only a *higher* `major.minor.patch` counts. Pre-releases and drafts are never returned by `releases/latest`.
- **Rate limit:** the unauthenticated GitHub API allows a limited number of calls per hour for one IP address; checking once per start is fine.
- **Nothing is verified:** the sample, like RadialLauncher, trusts the repository. For stronger protection publish a SHA-256 file next to each zip and compare it before extracting, or sign the zips.
- **Windows install folders:** the folder must be writable by the user, otherwise `xcopy` fails silently. Install per user (`%LOCALAPPDATA%`) or ask for elevation.
- **Keep user data out of the install folder:** the update copies over the install folder, so store settings under `Environment.SpecialFolder.ApplicationData`.
- **Testing:** publish a release with a higher version number, point `LatestReleaseUrl` at it and start the app.

---

## Security notes

- The check and the download use HTTPS and come from your GitHub repository. Pre-releases and drafts are never served.
- The updater does **not** verify a checksum or a signature of the zip. Trust therefore rests on the GitHub account and repository in the Update URL. Protect that account with two-factor authentication.
- Anyone who can edit the **Update URL** setting can point the app at a different release feed. That setting lives in the user's own `menu.json`.
- The updater sends a `RadialLauncher-Updater` user agent and nothing else about the user: no name, machine id, or settings.

---

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| *"No release is published on GitHub yet (or the repository is private)"* | The repository must be public and have at least one non-draft, non-pre-release release. |
| *"HTTP 403"* when checking | GitHub allows only a limited number of unauthenticated API calls per hour for one IP address. Wait and try again; startup checks are rare so normal use is fine. |
| Prompt offers only **Open release page** | No `.zip` in the release matches the user's OS. Check the file names in [Choosing the file](#2-choosing-the-file). |
| *"Update failed: …"* in the prompt | Download or unpack failed (no network, antivirus, disk full). **Try again** repeats the download. |
| The app closed but did not restart (Windows) | The install folder is not writable. Move the app to a folder you own, or run it as administrator once. |
| The old version keeps coming back | The files could not be copied (read-only folder or a locked file). Close other copies of the app and try again. |
| Nothing happens on a push | The version in the csproj is not higher than the last release, so the workflow skipped publishing. |
| The same version is offered again after updating | The release tag and the csproj `<Version>` differ. They must be identical. |

Temporary files are in the system temp folder under `RadialLauncher-update-*`; they can be deleted at any time. Errors are written to the log (Settings → Updates & Diagnostics → *Open log folder*).

---

## For forks and testing

- **Fork:** change `DefaultUpdateCheckUrl` in `src/RadialLauncher.Core/Models/AppSettings.cs` to `https://api.github.com/repos/<you>/<repo>/releases/latest`, and the repository links in the README. Users can also change the URL in Settings.
- **Test an update without a real release:** publish a release with a higher version number from a branch or fork, point *Update URL* at it, and press *Check now*.
- **Skip checks:** untick *Check GitHub Releases on startup*. *Check now* still works.
- **Code:** `UpdateCheckService` (check, version compare, asset choice), `UpdateInstaller` (download, unpack, helper script), `AppCoordinator.PromptInstallUpdateAsync` (the prompt and automatic mode), `AppCoordinator.ShowSettingsAfterUpdateIfNeeded` (open Settings once).
