using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.ViewModels;

public enum DiagnosticLevel { Ok, Info, Warning, Error }

/// <summary>One line of the Diagnostics page: what was checked, the result, and (when it fails) how to fix it.</summary>
public sealed class DiagnosticItem
{
    private static readonly IBrush OkBrush = new SolidColorBrush(Color.Parse("#2FBF71"));
    private static readonly IBrush InfoBrush = new SolidColorBrush(Color.Parse("#5B9BD5"));
    private static readonly IBrush WarnBrush = new SolidColorBrush(Color.Parse("#F5A524"));
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#E5484D"));

    public DiagnosticItem(DiagnosticLevel level, string title, string detail, string? fix = null)
    {
        Level = level;
        Title = title;
        Detail = detail;
        Fix = fix;
    }

    public DiagnosticLevel Level { get; }
    public string Title { get; }
    public string Detail { get; }
    public string? Fix { get; }
    public bool HasFix => !string.IsNullOrWhiteSpace(Fix);

    public string IconKey => Level switch
    {
        DiagnosticLevel.Ok => "ui:check",
        DiagnosticLevel.Warning => "ui:warning",
        DiagnosticLevel.Error => "ui:error",
        _ => "ui:info"
    };

    public IBrush IconBrush => Level switch
    {
        DiagnosticLevel.Ok => OkBrush,
        DiagnosticLevel.Warning => WarnBrush,
        DiagnosticLevel.Error => ErrorBrush,
        _ => InfoBrush
    };

    public Avalonia.Media.Geometry IconGeometry => RadialLauncher.App.Controls.BuiltInIcons.GetGeometry(IconKey);
}

public sealed record DiagnosticGroup(string Title, IReadOnlyList<DiagnosticItem> Items);

public partial class ManageViewModel
{
    public ObservableCollection<DiagnosticGroup> DiagnosticGroups { get; } = new();

    /// <summary>Where menus, settings, user profiles, game covers, icon cache and logs are stored.</summary>
    public string DataDirectory => _platform.GetAppDataDirectory();

    [ObservableProperty] private bool _isRunningDiagnostics;
    [ObservableProperty] private string _diagnosticsSummary = "Press “Run checks” to test this computer.";

    /// <summary>Set by the window: tries a real screenshot of the primary screen (the blur backdrop needs one).</summary>
    public Func<(bool Ok, string Detail)>? ScreenCaptureProbe { get; set; }

    [RelayCommand]
    private async Task RunDiagnosticsAsync()
    {
        if (IsRunningDiagnostics)
            return;

        IsRunningDiagnostics = true;
        DiagnosticsSummary = "Running checks…";
        try
        {
            var settings = BuildCurrentConfig().Settings; // read on the UI thread
            var groups = await Task.Run(() => BuildDiagnosticGroups(settings));
            DiagnosticGroups.Clear();
            foreach (var g in groups)
                DiagnosticGroups.Add(g);

            var all = groups.SelectMany(g => g.Items).ToList();
            var errors = all.Count(i => i.Level == DiagnosticLevel.Error);
            var warnings = all.Count(i => i.Level == DiagnosticLevel.Warning);
            DiagnosticsSummary = errors + warnings == 0
                ? $"All {all.Count} checks passed."
                : $"{errors} problem(s) and {warnings} warning(s) found in {all.Count} checks.";
        }
        catch (Exception ex)
        {
            DiagnosticsSummary = $"Diagnostics failed: {ex.Message}";
        }
        finally
        {
            IsRunningDiagnostics = false;
        }
    }

    /// <summary>Plain-text version of the page, for bug reports.</summary>
    public string BuildDiagnosticsReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"RadialLauncher diagnostics — {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine(DiagnosticsSummary);
        foreach (var g in DiagnosticGroups)
        {
            sb.AppendLine().AppendLine(g.Title);
            foreach (var i in g.Items)
            {
                sb.AppendLine($"  [{i.Level}] {i.Title}: {i.Detail}");
                if (i.HasFix)
                    sb.AppendLine($"        fix: {i.Fix}");
            }
        }

        return sb.ToString();
    }

    private IReadOnlyList<DiagnosticGroup> BuildDiagnosticGroups(AppSettings s)
    {
        var groups = new List<DiagnosticGroup>();

        // ── System ──
        var system = new List<DiagnosticItem>
        {
            new(DiagnosticLevel.Info, "App", $"RadialLauncher {Assembly.GetEntryAssembly()?.GetName().Version} on .NET {Environment.Version}"),
            new(DiagnosticLevel.Info, "Operating system", $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})")
        };
        if (_platform.IsLinux)
        {
            var session = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? "unknown";
            var desktop = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? "unknown";
            system.Add(new(DiagnosticLevel.Info, "Desktop session", $"{desktop}, {session}"));
            system.Add(_platform.IsRunningInFlatpak
                ? new(DiagnosticLevel.Warning, "Sandbox", "Running inside a Flatpak sandbox.", "Use the self-contained Linux build: a sandbox cannot launch host apps or take screenshots.")
                : new(DiagnosticLevel.Ok, "Sandbox", "Not sandboxed."));
        }
        groups.Add(new DiagnosticGroup("System", system));

        // ── Display ──
        var display = new List<DiagnosticItem>
        {
            _capabilities.IsTransparencySupported()
                ? new(DiagnosticLevel.Ok, "Transparent windows", "Supported.")
                : new(DiagnosticLevel.Error, "Transparent windows", "Not supported on this desktop; menus fall back to Classic.", "Use a compositing desktop session (not software rendering).")
        };

        if (s.BlurStrengthPercent <= 0)
        {
            display.Add(new(DiagnosticLevel.Info, "Background blur", "Off (0%)."));
        }
        else if (!_capabilities.IsBlurSupported())
        {
            display.Add(new(DiagnosticLevel.Warning, "Background blur", $"Set to {s.BlurStrengthPercent}% but not available here.",
                _platform.IsLinux ? "Install a screenshot tool: spectacle (KDE), gnome-screenshot, grim or imagemagick." : null));
        }
        else if (ScreenCaptureProbe is { } probe)
        {
            var (ok, detail) = probe();
            display.Add(ok
                ? new(DiagnosticLevel.Ok, "Background blur", $"On ({s.BlurStrengthPercent}%): screenshot works. {detail}")
                : new(DiagnosticLevel.Error, "Background blur", $"On ({s.BlurStrengthPercent}%) but the screenshot failed: {detail}",
                    _platform.IsMacOS ? "System Settings → Privacy & Security → Screen Recording: allow the app (or the terminal / IDE that starts it), then restart it." : null));
        }

        display.Add(OperatingSystem.IsMacOS()
            ? new(DiagnosticLevel.Info, "Hide taskbar while menu is open", "Not available on macOS (menu bar and Dock stay).")
            : new(s.HideTaskbarWhileMenuOpen ? DiagnosticLevel.Ok : DiagnosticLevel.Info, "Hide taskbar while menu is open",
                s.HideTaskbarWhileMenuOpen ? "On: full-screen menus cover the taskbar / panel." : "Off."));
        groups.Add(new DiagnosticGroup("Display", display));

        // ── Controllers ──
        var input = new List<DiagnosticItem>();
        if (!s.EnableGamepad)
        {
            input.Add(new(DiagnosticLevel.Info, "Controller listener", "Disabled in Input & Controls."));
        }
        else
        {
            var backend = _gamepadService?.ActiveBackendName ?? "none";
            input.Add(new(DiagnosticLevel.Ok, "Controller listener", $"Enabled, backend: {backend}."));
            var pads = _gamepadService?.GetConnectedControllers() ?? [];
            input.Add(pads.Count > 0
                ? new(DiagnosticLevel.Ok, "Connected controllers",
                    string.Join("; ", pads.Select(p => p.BatteryPercent is { } b ? $"{p.Name} ({b}%)" : p.Name)))
                : new(DiagnosticLevel.Warning, "Connected controllers", "None detected.", "Connect or wake a controller. On Windows/Linux install SDL2 for full support."));
            if (_sdl2 is not null)
            {
                input.Add(_sdl2.IsInstalled()
                    ? new(DiagnosticLevel.Ok, "SDL2", "Installed.")
                    : new(_platform.IsMacOS ? DiagnosticLevel.Error : DiagnosticLevel.Info, "SDL2", "Not installed.", "Input & Controls → Controller support → install SDL2."));
            }
        }

        var chord = string.IsNullOrWhiteSpace(s.ControllerMenuChord) ? "none" : s.ControllerMenuChord;
        input.Add(new(DiagnosticLevel.Info, "Open-menu chord", s.OpenMenuWithController ? $"{chord}" : "Disabled."));
        groups.Add(new DiagnosticGroup("Controllers", input));

        // ── Permissions ──
        if (_permissions is not null)
        {
            var perms = new List<DiagnosticItem>();
            foreach (var p in _permissions.CheckAll())
            {
                perms.Add(p.Status switch
                {
                    PermissionState.Granted => new DiagnosticItem(DiagnosticLevel.Ok, p.Title, p.Reason),
                    PermissionState.Missing => new DiagnosticItem(DiagnosticLevel.Warning, p.Title, p.Reason, p.FixInstructions),
                    _ => new DiagnosticItem(DiagnosticLevel.Info, p.Title, p.Reason)
                });
            }
            if (perms.Count > 0)
                groups.Add(new DiagnosticGroup("Permissions", perms));
        }

        // ── Startup ──
        var startup = new List<DiagnosticItem>();
        var autostartOn = _autostart.IsEnabled();
        startup.Add(s.StartWithSystem == autostartOn
            ? new(autostartOn ? DiagnosticLevel.Ok : DiagnosticLevel.Info, "Start with system", autostartOn ? "Enabled and registered with the OS." : "Disabled.")
            : new(DiagnosticLevel.Warning, "Start with system", s.StartWithSystem ? "Turned on but the OS entry is missing." : "Turned off but an OS entry still exists.", "Press Save to apply the setting again."));
        startup.Add(new(DiagnosticLevel.Info, "Run in background", s.RunInBackground ? "On: stays in the tray / menu bar." : "Off: exits when the last window closes."));
        startup.Add(TrayIconService.Current is not null
            ? new(DiagnosticLevel.Ok, "Tray icon", "Active.")
            : new(DiagnosticLevel.Warning, "Tray icon", "Not available on this desktop.", "On GNOME install the AppIndicator extension. Without a tray the Manage window opens at launch."));
        groups.Add(new DiagnosticGroup("Startup", startup));

        // ── Files & assets ──
        var files = new List<DiagnosticItem>();
        files.Add(new(DiagnosticLevel.Info, "Settings & profiles folder",
            $"{_platform.GetAppDataDirectory()} — holds your menus, settings, user profiles (users/), game covers and icon cache. It is kept when you delete or update the app; delete this folder (while the app is closed) to start from scratch."));
        var configPath = _platform.GetConfigFilePath();
        files.Add(File.Exists(configPath)
            ? new(DiagnosticLevel.Ok, "Menu file", $"{configPath} ({new FileInfo(configPath).Length / 1024} KB)")
            : new(DiagnosticLevel.Warning, "Menu file", $"Not saved yet: {configPath}", "Press Save once to create it."));

        var packRoot = Path.Combine(AppContext.BaseDirectory, "Assets", "Controllers", "Gamepad-Prompt-Asset-Pack");
        var promptCount = Directory.Exists(packRoot) ? Directory.EnumerateFiles(packRoot, "*.svg", SearchOption.AllDirectories).Count() : 0;
        files.Add(promptCount > 0
            ? new(DiagnosticLevel.Ok, "Controller button pictures", $"{promptCount} icons found.")
            : new(DiagnosticLevel.Warning, "Controller button pictures", "Icon pack not found; hints fall back to text.", "Make sure Assets/Controllers/Gamepad-Prompt-Asset-Pack is copied next to the app."));

        var iconCache = Path.Combine(_platform.GetAppDataDirectory(), "icon-cache");
        files.Add(new(DiagnosticLevel.Info, "App icon cache", Directory.Exists(iconCache) ? $"{Directory.EnumerateFiles(iconCache).Count()} cached icons." : "Empty."));
        files.Add(new(DiagnosticLevel.Info, "Log folder", _platform.GetLogsDirectory()));
        if (_crashLog?.HasPendingCrashReport == true)
            files.Add(new(DiagnosticLevel.Warning, "Last session", "The app closed unexpectedly last time.", "Updates & Diagnostics → Export diagnostics (zip)."));
        groups.Add(new DiagnosticGroup("Files & assets", files));

        // ── Launching ──
        if (_platform.IsLinux)
        {
            var launch = new List<DiagnosticItem>();
            foreach (var (tool, purpose) in new[] { ("xdg-open", "open web links and files"), ("gio", "launch .desktop apps"), ("flatpak", "launch Flatpak apps"), ("distrobox", "Distrobox apps (use Shell Command)") })
            {
                var found = ScreenCapture.FindOnPath(tool) is not null;
                launch.Add(new(found ? DiagnosticLevel.Ok : DiagnosticLevel.Info, tool, found ? $"Found ({purpose})." : $"Not found ({purpose})."));
            }
            groups.Add(new DiagnosticGroup("Launching", launch));
        }

        return groups;
    }
}
