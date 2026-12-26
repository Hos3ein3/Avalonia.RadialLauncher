using System.Diagnostics;

namespace RadialLauncher.App.Services.Browser;

public sealed record BrowserCommand(string Name, string FileName, IReadOnlyList<string> Arguments);

/// <summary>
/// "App window" mode: an installed Chromium browser (Edge, Chrome, Brave, Vivaldi, Chromium) opens the page as an app (no tabs or address bar)
/// with its own profile, optionally full screen; Firefox is the fallback (kiosk for full screen). Only reads where browsers usually are.
/// </summary>
public static class AppWindowBrowser
{
    public enum Os { Windows, Linux, Mac }

    public static Os CurrentOs => OperatingSystem.IsWindows() ? Os.Windows : OperatingSystem.IsMacOS() ? Os.Mac : Os.Linux;

    private sealed record Candidate(string Name, string[] Paths, string[] OnPath, string? Flatpak, bool Firefox = false);

    private static IEnumerable<Candidate> Candidates(Os os, Func<string, string?> env) => os switch
    {
        Os.Windows =>
        [
            new("Microsoft Edge", [Path.Combine(env("ProgramFiles(x86)") ?? @"C:\Program Files (x86)", @"Microsoft\Edge\Application\msedge.exe"), Path.Combine(env("ProgramFiles") ?? @"C:\Program Files", @"Microsoft\Edge\Application\msedge.exe")], [], null),
            new("Google Chrome", [Path.Combine(env("ProgramFiles") ?? @"C:\Program Files", @"Google\Chrome\Application\chrome.exe"), Path.Combine(env("ProgramFiles(x86)") ?? @"C:\Program Files (x86)", @"Google\Chrome\Application\chrome.exe"), Path.Combine(env("LocalAppData") ?? string.Empty, @"Google\Chrome\Application\chrome.exe")], [], null),
            new("Brave", [Path.Combine(env("ProgramFiles") ?? @"C:\Program Files", @"BraveSoftware\Brave-Browser\Application\brave.exe")], [], null),
            new("Vivaldi", [Path.Combine(env("LocalAppData") ?? string.Empty, @"Vivaldi\Application\vivaldi.exe")], [], null),
            new("Firefox", [Path.Combine(env("ProgramFiles") ?? @"C:\Program Files", @"Mozilla Firefox\firefox.exe")], [], null, Firefox: true)
        ],
        Os.Mac =>
        [
            new("Google Chrome", ["/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"], [], null),
            new("Microsoft Edge", ["/Applications/Microsoft Edge.app/Contents/MacOS/Microsoft Edge"], [], null),
            new("Brave", ["/Applications/Brave Browser.app/Contents/MacOS/Brave Browser"], [], null),
            new("Chromium", ["/Applications/Chromium.app/Contents/MacOS/Chromium"], [], null),
            new("Firefox", ["/Applications/Firefox.app/Contents/MacOS/firefox"], [], null, Firefox: true)
        ],
        _ =>
        [
            new("Google Chrome", [], ["google-chrome", "google-chrome-stable"], "com.google.Chrome"),
            new("Chromium", [], ["chromium", "chromium-browser"], "org.chromium.Chromium"),
            new("Brave", [], ["brave-browser", "brave"], "com.brave.Browser"),
            new("Microsoft Edge", [], ["microsoft-edge", "microsoft-edge-stable"], "com.microsoft.Edge"),
            new("Vivaldi", [], ["vivaldi", "vivaldi-stable"], null),
            new("Firefox", [], ["firefox"], "org.mozilla.firefox", Firefox: true)
        ]
    };

    /// <summary>The command that opens <paramref name="url"/> as an app window, or null when no supported browser is installed.</summary>
    public static BrowserCommand? Find(Os os, string url, bool fullscreen, string profileDir, Func<string, bool> fileExists, Func<string, string?> onPath, Func<string, bool> flatpakInstalled, Func<string, string?>? env = null)
    {
        foreach (var c in Candidates(os, env ?? Environment.GetEnvironmentVariable))
        {
            string? exe = c.Paths.FirstOrDefault(fileExists) ?? c.OnPath.Select(onPath).FirstOrDefault(p => p is not null);
            var viaFlatpak = exe is null && c.Flatpak is not null && onPath("flatpak") is not null && flatpakInstalled(c.Flatpak);
            if (exe is null && !viaFlatpak)
                continue;

            var args = new List<string>();
            if (viaFlatpak)
            {
                args.Add("run");
                args.Add(c.Flatpak!);
            }

            if (c.Firefox)
            {
                if (fullscreen) args.Add("--kiosk");
                else args.Add("--new-window");
                args.Add(url);
            }
            else
            {
                args.Add("--app=" + url);
                if (!viaFlatpak && !string.IsNullOrWhiteSpace(profileDir)) args.Add("--user-data-dir=" + profileDir);
                args.Add("--no-first-run");
                args.Add("--no-default-browser-check");
                if (fullscreen) args.Add("--start-fullscreen");
            }

            return new BrowserCommand(c.Name, viaFlatpak ? onPath("flatpak")! : exe!, args);
        }

        return null;
    }

    public static string? OnPathReal(string name)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            try
            {
                var full = Path.Combine(dir, name);
                if (File.Exists(full)) return full;
            }
            catch { }
        return null;
    }

    public static bool FlatpakInstalledReal(string id)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Directory.Exists("/var/lib/flatpak/app/" + id) || Directory.Exists(Path.Combine(home, ".local/share/flatpak/app", id));
    }

    public static bool Start(BrowserCommand command)
    {
        try
        {
            var psi = new ProcessStartInfo(command.FileName) { UseShellExecute = false };
            foreach (var a in command.Arguments)
                psi.ArgumentList.Add(a);
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
