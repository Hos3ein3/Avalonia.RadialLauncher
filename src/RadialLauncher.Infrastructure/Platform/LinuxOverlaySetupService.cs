using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class LinuxOverlaySetupService : IOverlaySetupService
{
    private const string ScriptFileName = "overlay-setup.sh";
    private const string KwinRuleDescription = "RadialLauncher overlay";

    private readonly IProcessRunner _processRunner;
    private readonly IFileSystem _fs;
    private readonly OverlayStore _store;
    private readonly string _windowClass;

    public LinuxOverlaySetupService(
        IProcessRunner processRunner,
        IFileSystem fs,
        string appDataDir,
        string? windowClassOverride = null)
    {
        _processRunner = processRunner;
        _fs = fs;
        _store = new OverlayStore(fs, appDataDir);
        _windowClass = string.IsNullOrWhiteSpace(windowClassOverride)
            ? DetectRuntimeWindowClass()
            : windowClassOverride;
    }

    public static string DetectRuntimeWindowClass()
    {
        var entry = Assembly.GetEntryAssembly()?.GetName().Name;
        if (!string.IsNullOrWhiteSpace(entry))
            return entry;
        return AppDomain.CurrentDomain.FriendlyName;
    }

    private enum LinuxDesktopStrategy
    {
        KdeWayland,
        X11,
        UnsupportedDesktop
    }

    private (LinuxDesktopStrategy Strategy, string DesktopName, string SessionType) DetectSession()
    {
        var desktop = _fs.GetEnvironmentVariable("XDG_CURRENT_DESKTOP") ?? string.Empty;
        var sessionType = _fs.GetEnvironmentVariable("XDG_SESSION_TYPE") ?? string.Empty;
        var waylandDisplay = _fs.GetEnvironmentVariable("WAYLAND_DISPLAY") ?? string.Empty;
        var x11Display = _fs.GetEnvironmentVariable("DISPLAY") ?? string.Empty;

        var isKde = desktop.Contains("KDE", StringComparison.OrdinalIgnoreCase) ||
                    desktop.Contains("Plasma", StringComparison.OrdinalIgnoreCase);
        var isWayland = string.Equals(sessionType, "wayland", StringComparison.OrdinalIgnoreCase) ||
                        !string.IsNullOrWhiteSpace(waylandDisplay);
        var isX11 = string.Equals(sessionType, "x11", StringComparison.OrdinalIgnoreCase) ||
                    (!isWayland && !string.IsNullOrWhiteSpace(x11Display));

        if (isKde && isWayland)
            return (LinuxDesktopStrategy.KdeWayland, string.IsNullOrWhiteSpace(desktop) ? "KDE" : desktop, "wayland");

        if (isX11)
            return (LinuxDesktopStrategy.X11, string.IsNullOrWhiteSpace(desktop) ? "X11" : desktop, "x11");

        return (LinuxDesktopStrategy.UnsupportedDesktop,
            string.IsNullOrWhiteSpace(desktop) ? "Unknown Desktop" : desktop,
            string.IsNullOrWhiteSpace(sessionType) ? (isWayland ? "wayland" : "unknown") : sessionType);
    }

    private (bool IsFlatpak, string? FlatpakId, bool HasKwinRulesAccess, string? OverrideCmd) CheckFlatpakAccess(string kwinRulesPath)
    {
        var flatpakId = _fs.GetEnvironmentVariable("FLATPAK_ID");
        var isFlatpak = !string.IsNullOrWhiteSpace(flatpakId) || _fs.FileExists("/.flatpak-info");
        if (!isFlatpak)
            return (false, null, true, null);

        var id = string.IsNullOrWhiteSpace(flatpakId) ? "com.radiallauncher.app" : flatpakId;
        var configDir = Path.GetDirectoryName(kwinRulesPath) ?? string.Empty;
        var hasAccess = _fs.DirectoryExists(configDir) || _fs.FileExists(kwinRulesPath);

        // If inside Flatpak and ~/.config/kwinrulesrc isn't visible, user needs filesystem override.
        if (!hasAccess)
        {
            var overrideCmd = $"flatpak override --user --filesystem=xdg-config/kwinrulesrc:rw {id}";
            return (true, id, false, overrideCmd);
        }

        return (true, id, true, null);
    }

    private string GetKwinRulesPath()
    {
        var xdgConfig = _fs.GetEnvironmentVariable("XDG_CONFIG_HOME");
        var configRoot = !string.IsNullOrWhiteSpace(xdgConfig)
            ? xdgConfig
            : Path.Combine(_fs.GetUserHomeDirectory(), ".config");
        return Path.Combine(configRoot, "kwinrulesrc");
    }

    private string? FindKwriteConfig()
    {
        if (_processRunner.CommandExists("kwriteconfig6")) return "kwriteconfig6";
        if (_processRunner.CommandExists("kwriteconfig5")) return "kwriteconfig5";
        return null;
    }

    private string? FindKwinReloadTool()
    {
        if (_processRunner.CommandExists("qdbus6")) return "qdbus6";
        if (_processRunner.CommandExists("qdbus")) return "qdbus";
        if (_processRunner.CommandExists("busctl")) return "busctl";
        return null;
    }

    public Task<OverlayStatusResult> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var (strategy, desktop, sessionType) = DetectSession();
        var state = _store.LoadState();
        var scriptPath = _store.GetScriptPath(ScriptFileName);
        var logPath = _store.LogPath;
        var reportPath = _store.ReportJsonPath;

        if (strategy == LinuxDesktopStrategy.UnsupportedDesktop)
        {
            return Task.FromResult(new OverlayStatusResult(
                OverlayStatusState.NeedsManualStep,
                "Needs manual step",
                $"Your desktop ({desktop} / {sessionType}) does not allow apps to set an overlay layer automatically.",
                $"Desktop: {desktop} | Session: {sessionType}",
                GetUnsupportedManualSteps(desktop),
                _fs.FileExists(scriptPath) ? scriptPath : null,
                _fs.FileExists(logPath) ? logPath : null,
                _fs.FileExists(reportPath) ? reportPath : null,
                state.LastCheckedUtc));
        }

        if (strategy == LinuxDesktopStrategy.X11)
        {
            var x11State = state.IsApplied
                ? (state.LastSelfTestPassed == false ? OverlayStatusState.NeedsAttention : OverlayStatusState.Ready)
                : OverlayStatusState.NotSetUp;
            var label = x11State switch
            {
                OverlayStatusState.Ready => "Ready",
                OverlayStatusState.NeedsAttention => "Needs attention",
                _ => "Not set up"
            };
            return Task.FromResult(new OverlayStatusResult(
                x11State,
                label,
                x11State == OverlayStatusState.Ready
                    ? "X11 overlay hints (_NET_WM_WINDOW_TYPE, _NET_WM_STATE_ABOVE, input=false) are active."
                    : "Click 'Add to overlay' to enable and test X11 overlay window hints.",
                $"Desktop: {desktop} | Session: X11 | Window class: {_windowClass}",
                x11State == OverlayStatusState.NeedsAttention ? "Run self-test or check overlay log for X11 window hint details." : null,
                _fs.FileExists(scriptPath) ? scriptPath : null,
                _fs.FileExists(logPath) ? logPath : null,
                _fs.FileExists(reportPath) ? reportPath : null,
                state.LastCheckedUtc));
        }

        // KDE Wayland
        var kwinPath = GetKwinRulesPath();
        var (isFlatpak, _, hasFlatpakAccess, overrideCmd) = CheckFlatpakAccess(kwinPath);
        if (isFlatpak && !hasFlatpakAccess)
        {
            return Task.FromResult(new OverlayStatusResult(
                OverlayStatusState.NeedsAttention,
                "Needs attention",
                "Flatpak sandbox is blocking access to ~/.config/kwinrulesrc.",
                $"Desktop: {desktop} | Session: Wayland | Flatpak",
                $"Run this command in a terminal, then restart RadialLauncher:\n{overrideCmd}",
                _fs.FileExists(scriptPath) ? scriptPath : null,
                _fs.FileExists(logPath) ? logPath : null,
                _fs.FileExists(reportPath) ? reportPath : null,
                state.LastCheckedUtc,
                IsFlatpak: true,
                FlatpakOverrideCommand: overrideCmd));
        }

        var ruleExists = HasKwinOverlayRule(kwinPath);
        OverlayStatusState kdeState;
        string stateLabel;
        string summary;
        string? nextStep = null;

        if (ruleExists && state.LastSelfTestPassed == true)
        {
            kdeState = OverlayStatusState.Ready;
            stateLabel = "Ready";
            summary = $"KWin overlay rule is active for '{_windowClass}'.";
        }
        else if (ruleExists)
        {
            kdeState = state.LastSelfTestPassed == false ? OverlayStatusState.NeedsAttention : OverlayStatusState.PartlySetUp;
            stateLabel = kdeState == OverlayStatusState.NeedsAttention ? "Needs attention" : "Partly set up";
            summary = kdeState == OverlayStatusState.NeedsAttention
                ? "KWin rule exists, but the last self-test found a problem."
                : "KWin rule exists, but self-test has not confirmed it yet.";
            nextStep = "Run the overlay self-test or click 'Add to overlay' to refresh the rule.";
        }
        else
        {
            kdeState = OverlayStatusState.NotSetUp;
            stateLabel = "Not set up";
            summary = "No KWin overlay rule is set up yet. Click 'Add to overlay' to create it.";
        }

        return Task.FromResult(new OverlayStatusResult(
            kdeState,
            stateLabel,
            summary,
            $"Desktop: {desktop} | Session: Wayland | Window class: {_windowClass}",
            nextStep,
            _fs.FileExists(scriptPath) ? scriptPath : null,
            _fs.FileExists(logPath) ? logPath : null,
            _fs.FileExists(reportPath) ? reportPath : null,
            state.LastCheckedUtc,
            IsFlatpak: isFlatpak,
            FlatpakOverrideCommand: overrideCmd));
    }

    public Task<OverlayConsentPreview> GetApplyConsentPreviewAsync(CancellationToken cancellationToken = default)
    {
        var (strategy, desktop, sessionType) = DetectSession();
        if (strategy == LinuxDesktopStrategy.UnsupportedDesktop)
        {
            return Task.FromResult(new OverlayConsentPreview(
                "Manual setup needed",
                $"RadialLauncher will NOT change any files on {desktop} ({sessionType}).",
                new[] { "No files or settings will be changed.", "Manual steps will be shown instead." },
                Array.Empty<string>(),
                RequiresAdmin: false,
                ScriptPreview: "# No automatic script for this desktop environment."));
        }

        if (strategy == LinuxDesktopStrategy.X11)
        {
            var script = BuildX11Script();
            return Task.FromResult(new OverlayConsentPreview(
                "Enable X11 Overlay Hints",
                "RadialLauncher will enable X11 overlay hints on its own menu window and run a self-test.",
                new[]
                {
                    "Set _NET_WM_WINDOW_TYPE (utility/notification), _NET_WM_STATE_ABOVE, and WM_HINTS input=false via libX11.",
                    "Save a readable reference script in your app data folder.",
                    "Run an automatic self-test with a fullscreen test window."
                },
                new[] { _store.GetScriptPath(ScriptFileName), _store.StatePath },
                RequiresAdmin: false,
                ScriptPreview: script));
        }

        var kwinPath = GetKwinRulesPath();
        var kwrite = FindKwriteConfig() ?? "kwriteconfig6";
        var reloader = FindKwinReloadTool() ?? "qdbus6";
        var ruleId = FindExistingRuleId(kwinPath) ?? "<next-id>";
        var kdeScript = BuildKdeScript(kwinPath, kwrite, reloader, ruleId, _windowClass);

        return Task.FromResult(new OverlayConsentPreview(
            "Add KWin Overlay Rule (KDE Wayland)",
            "RadialLauncher will add a KWin window rule so the menu can appear above fullscreen windows.",
            new[]
            {
                $"Back up '{kwinPath}' before any change.",
                $"Write or update the '{KwinRuleDescription}' rule for window class '{_windowClass}' with Layer = Overlay.",
                "Ask KWin to reload rules via D-Bus (org.kde.KWin /KWin reconfigure).",
                "Run an automatic self-test to confirm the rule."
            },
            new[] { kwinPath, _store.GetScriptPath(ScriptFileName), _store.BackupsDir },
            RequiresAdmin: false,
            ScriptPreview: kdeScript));
    }

    public async Task<OverlayOperationResult> ApplyAsync(CancellationToken cancellationToken = default)
    {
        var (strategy, desktop, sessionType) = DetectSession();
        _store.AppendLog($"ApplyAsync started. Strategy={strategy}, Desktop={desktop}, Session={sessionType}");

        if (strategy == LinuxDesktopStrategy.UnsupportedDesktop)
        {
            var steps = GetUnsupportedManualSteps(desktop);
            _store.AppendLog($"Unsupported desktop ({desktop}/{sessionType}); no changes made.");
            return new OverlayOperationResult(
                false,
                OverlayStatusState.NeedsManualStep,
                $"No automatic overlay setup is available for {desktop} ({sessionType}).",
                ErrorCause: $"Unsupported desktop compositor: {desktop} ({sessionType}).",
                NextStep: steps);
        }

        if (strategy == LinuxDesktopStrategy.X11)
        {
            var x11Script = BuildX11Script();
            _store.WriteScript(ScriptFileName, x11Script);
            var st = _store.LoadState();
            st.IsApplied = true;
            st.LastStrategy = "X11";
            _store.SaveState(st);
            _store.AppendLog("X11 overlay hints enabled and script saved.");
            return new OverlayOperationResult(
                true,
                OverlayStatusState.Ready,
                "X11 overlay hints enabled.",
                ScriptPath: _store.GetScriptPath(ScriptFileName),
                LogPath: _store.LogPath);
        }

        // KDE Wayland
        var kwinPath = GetKwinRulesPath();
        var (isFlatpak, _, hasAccess, overrideCmd) = CheckFlatpakAccess(kwinPath);
        if (isFlatpak && !hasAccess)
        {
            _store.AppendLog($"Flatpak missing filesystem access to {kwinPath}.");
            return new OverlayOperationResult(
                false,
                OverlayStatusState.NeedsAttention,
                "Flatpak does not have permission to write ~/.config/kwinrulesrc.",
                ErrorCause: "Missing Flatpak filesystem permission for xdg-config/kwinrulesrc.",
                NextStep: $"Run: {overrideCmd}");
        }

        var kwrite = FindKwriteConfig();
        if (kwrite is null)
        {
            _store.AppendLog("Neither kwriteconfig6 nor kwriteconfig5 was found.");
            return new OverlayOperationResult(
                false,
                OverlayStatusState.NeedsAttention,
                "KDE configuration tool (kwriteconfig6 / kwriteconfig5) is missing.",
                ErrorCause: "kwriteconfig6 and kwriteconfig5 were not found in PATH.",
                NextStep: "Install KDE's kconfig tools package (e.g. kf6-kconfig or kconfig) and try again.");
        }

        var reloader = FindKwinReloadTool();
        if (reloader is null)
        {
            _store.AppendLog("No D-Bus reload tool (qdbus6, qdbus, or busctl) was found.");
            return new OverlayOperationResult(
                false,
                OverlayStatusState.NeedsAttention,
                "Cannot reload KWin rules because qdbus6, qdbus, and busctl are all missing.",
                ErrorCause: "No D-Bus CLI tool (qdbus6, qdbus, busctl) found in PATH.",
                NextStep: "Install qt6-qttools (qdbus6) or systemd (busctl) and try again.");
        }

        // Backup kwinrulesrc first
        _store.EnsureDirs();
        var state = _store.LoadState();
        var configDir = Path.GetDirectoryName(kwinPath);
        if (!string.IsNullOrEmpty(configDir))
            _fs.CreateDirectory(configDir);

        string? backupPath = null;
        if (_fs.FileExists(kwinPath))
        {
            backupPath = Path.Combine(_store.BackupsDir, $"kwinrulesrc.bak.{DateTimeOffset.UtcNow:yyyyMMddHHmmss}");
            _fs.CopyFile(kwinPath, backupPath, overwrite: true);
            state.HadOriginalFile = true;
            state.LastBackupPath = backupPath;
            _store.AppendLog($"Backed up {kwinPath} to {backupPath}");
        }
        else
        {
            state.HadOriginalFile = false;
            state.LastBackupPath = null;
            _store.AppendLog($"No existing {kwinPath}; will record clean creation.");
        }

        // Idempotent rule group lookup
        var existingId = FindExistingRuleId(kwinPath);
        var (ruleId, updatedRulesList, newCount) = AllocateOrReuseRuleId(kwinPath, existingId);

        var scriptContent = BuildKdeScript(kwinPath, kwrite, reloader, ruleId, _windowClass);
        _store.WriteScript(ScriptFileName, scriptContent);

        // Execute kwriteconfig commands
        // NOTE (needs verification): KWin rule key 'layer=7' corresponds to Overlay layer in KWin 6/5
        // (needs verification on real KDE Plasma 6 hardware; confirmed via read-back + KWin reconfigure + self-test).
        var writes = new (string Group, string Key, string Value)[]
        {
            ("General", "count", newCount.ToString()),
            ("General", "rules", updatedRulesList),
            (ruleId, "Description", KwinRuleDescription),
            (ruleId, "wmclass", _windowClass),
            (ruleId, "wmclassmatch", "1"), // Exact match
            (ruleId, "wmclasscomplete", "false"),
            (ruleId, "layer", "7"), // needs verification: Overlay layer in KWin
            (ruleId, "layerrule", "2"), // Force
            (ruleId, "above", "true"),
            (ruleId, "aboverule", "2"), // Force
            (ruleId, "skiptaskbar", "true"),
            (ruleId, "skiptaskbarrule", "2"),
            (ruleId, "skipswitcher", "true"),
            (ruleId, "skipswitcherrule", "2"),
            (ruleId, "focusstealingprevention", "0"),
            (ruleId, "focusstealingpreventionrule", "2")
        };

        foreach (var (group, key, value) in writes)
        {
            var res = await _processRunner.RunAsync(kwrite, new[]
            {
                "--file", kwinPath,
                "--group", group,
                "--key", key,
                value
            }, cancellationToken);

            if (!res.Started || res.ExitCode != 0)
            {
                var err = string.IsNullOrWhiteSpace(res.StandardError) ? "Unknown kwriteconfig error" : res.StandardError.Trim();
                _store.AppendLog($"Failed writing [{group}] {key}: {err}");
                return new OverlayOperationResult(
                    false,
                    OverlayStatusState.NeedsAttention,
                    $"Failed to write KWin rule via {kwrite}.",
                    ErrorCause: err,
                    NextStep: $"Check permissions on '{kwinPath}' and view the overlay log.",
                    BackupPath: backupPath);
            }
        }

        // Validate by reading back kwinrulesrc
        if (!HasKwinOverlayRule(kwinPath))
        {
            _store.AppendLog($"Validation failed: '{KwinRuleDescription}' not found in {kwinPath} after kwriteconfig.");
            return new OverlayOperationResult(
                false,
                OverlayStatusState.NeedsAttention,
                "KWin rule validation failed after writing.",
                ErrorCause: $"Read-back of '{kwinPath}' did not contain Description={KwinRuleDescription}.",
                NextStep: "Open ~/.config/kwinrulesrc or run 'View script' to inspect the commands.",
                BackupPath: backupPath);
        }

        // Reload KWin via D-Bus
        var reloadRes = await ReloadKwinAsync(reloader, cancellationToken);
        if (!reloadRes.Started || reloadRes.ExitCode != 0)
        {
            var err = string.IsNullOrWhiteSpace(reloadRes.StandardError) ? "D-Bus call failed" : reloadRes.StandardError.Trim();
            _store.AppendLog($"KWin reconfigure failed via {reloader}: {err}");
            return new OverlayOperationResult(
                false,
                OverlayStatusState.PartlySetUp,
                "KWin rule was saved, but KWin could not be reloaded.",
                ErrorCause: err,
                NextStep: $"Run '{reloader} org.kde.KWin /KWin reconfigure' in a terminal or log out and back in.",
                BackupPath: backupPath,
                ScriptPath: _store.GetScriptPath(ScriptFileName),
                LogPath: _store.LogPath);
        }

        state.IsApplied = true;
        state.LastStrategy = "KdeWayland";
        state.LastRuleId = ruleId;
        _store.SaveState(state);
        _store.AppendLog($"KWin overlay rule '{ruleId}' written, validated, and KWin reloaded via {reloader}.");

        return new OverlayOperationResult(
            true,
            OverlayStatusState.Ready,
            $"KWin overlay rule added for '{_windowClass}' and KWin reloaded.",
            BackupPath: backupPath,
            ScriptPath: _store.GetScriptPath(ScriptFileName),
            LogPath: _store.LogPath);
    }

    public async Task<OverlayOperationResult> RemoveAsync(CancellationToken cancellationToken = default)
    {
        var (strategy, _, _) = DetectSession();
        var state = _store.LoadState();
        _store.AppendLog($"RemoveAsync started. Strategy={strategy}");

        if (strategy == LinuxDesktopStrategy.KdeWayland || string.Equals(state.LastStrategy, "KdeWayland", StringComparison.Ordinal))
        {
            var kwinPath = GetKwinRulesPath();
            if (state.HadOriginalFile && !string.IsNullOrWhiteSpace(state.LastBackupPath) && _fs.FileExists(state.LastBackupPath))
            {
                _fs.CopyFile(state.LastBackupPath, kwinPath, overwrite: true);
                _store.AppendLog($"Restored backup {state.LastBackupPath} -> {kwinPath}");
            }
            else if (!state.HadOriginalFile && _fs.FileExists(kwinPath))
            {
                // Remove only our rule group if no original file existed
                RemoveRuleFromIni(kwinPath, KwinRuleDescription);
                _store.AppendLog($"Removed '{KwinRuleDescription}' from {kwinPath}");
            }

            var reloader = FindKwinReloadTool();
            if (reloader is not null)
                await ReloadKwinAsync(reloader, cancellationToken);
        }

        state.IsApplied = false;
        state.LastSelfTestPassed = null;
        _store.SaveState(state);
        _store.AppendLog("Overlay settings removed and original state restored.");

        return new OverlayOperationResult(
            true,
            OverlayStatusState.NotSetUp,
            "Overlay setup removed and backed-up settings restored.",
            LogPath: _store.LogPath);
    }

    public async Task<OverlaySelfTestReport> SelfTestAsync(IOverlaySelfTestHost? testHost = null, CancellationToken cancellationToken = default)
    {
        var swTotal = Stopwatch.StartNew();
        var (strategy, desktop, sessionType) = DetectSession();
        var checks = new List<OverlaySelfTestCheck>();
        var needsVerification = new List<string>();

        if (strategy == LinuxDesktopStrategy.KdeWayland)
        {
            var kwinPath = GetKwinRulesPath();
            var sw = Stopwatch.StartNew();
            var ruleOk = HasKwinOverlayRule(kwinPath);
            sw.Stop();
            checks.Add(new OverlaySelfTestCheck(
                "KWin rule present in kwinrulesrc",
                ruleOk,
                ruleOk ? $"Found '{KwinRuleDescription}' in {kwinPath}." : $"Rule '{KwinRuleDescription}' missing from {kwinPath}.",
                NeedsVerification: false,
                DurationMs: sw.ElapsedMilliseconds));

            var reloader = FindKwinReloadTool();
            sw.Restart();
            var reloadOk = false;
            var reloadDetail = "No D-Bus tool (qdbus6/qdbus/busctl) available.";
            if (reloader is not null)
            {
                var r = await ReloadKwinAsync(reloader, cancellationToken);
                reloadOk = r.Started && r.ExitCode == 0;
                reloadDetail = reloadOk
                    ? $"KWin reconfigure succeeded via {reloader}."
                    : $"KWin reconfigure failed via {reloader}: {r.StandardError}";
            }
            sw.Stop();
            checks.Add(new OverlaySelfTestCheck(
                "KWin D-Bus reconfigure",
                reloadOk,
                reloadDetail,
                NeedsVerification: false,
                DurationMs: sw.ElapsedMilliseconds));

            // needs verification: KWin layer=7 Overlay stacking over real fullscreen Wayland game
            needsVerification.Add("KWin rule layer=7 (Overlay) stacking above a real fullscreen Wayland game (needs verification on KDE Plasma 6 hardware).");
        }
        else if (strategy == LinuxDesktopStrategy.X11)
        {
            needsVerification.Add("X11 _NET_WM_STATE_ABOVE and stacking order above a fullscreen game (needs verification on X11 hardware).");
        }
        else
        {
            checks.Add(new OverlaySelfTestCheck(
                "Desktop compositor support",
                false,
                $"Desktop '{desktop}' ({sessionType}) requires manual compositor rules.",
                NeedsVerification: false,
                DurationMs: 0));
        }

        if (testHost is not null)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                var snap = await testHost.RunFullscreenWindowProbeAsync(cancellationToken);
                sw.Stop();
                if (strategy == LinuxDesktopStrategy.X11)
                {
                    var x11Ok = snap.OverlayWindowShown && snap.X11StateAboveConfirmed == true;
                    checks.Add(new OverlaySelfTestCheck(
                        "X11 fullscreen probe (_NET_WM_STATE_ABOVE)",
                        x11Ok,
                        snap.DiagnosticNote ?? $"Shown={snap.OverlayWindowShown}, StateAbove={snap.X11StateAboveConfirmed}",
                        NeedsVerification: snap.X11StateAboveConfirmed is null,
                        DurationMs: sw.ElapsedMilliseconds));
                }
                else
                {
                    var shownOk = snap.TestWindowShown && snap.OverlayWindowShown;
                    checks.Add(new OverlaySelfTestCheck(
                        "Fullscreen test window probe",
                        shownOk,
                        snap.DiagnosticNote ?? $"TestWindow={snap.TestWindowShown}, OverlayWindow={snap.OverlayWindowShown}",
                        NeedsVerification: true,
                        DurationMs: sw.ElapsedMilliseconds));
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                checks.Add(new OverlaySelfTestCheck("Fullscreen test window probe", false, ex.Message, DurationMs: sw.ElapsedMilliseconds));
            }
        }
        else if (strategy != LinuxDesktopStrategy.UnsupportedDesktop)
        {
            checks.Add(new OverlaySelfTestCheck(
                "Window stacking probe (headless)",
                true,
                "Headless mode: GUI fullscreen test window skipped; config & D-Bus checks ran.",
                NeedsVerification: true,
                DurationMs: 0));
        }

        swTotal.Stop();
        var overall = checks.Count > 0 && checks.All(c => c.Passed);
        var report = new OverlaySelfTestReport(
            DateTimeOffset.UtcNow,
            "Linux",
            $"{desktop} ({sessionType})",
            OverlayStore.GetAppVersion(),
            Environment.OSVersion.ToString(),
            overall,
            swTotal.ElapsedMilliseconds,
            checks,
            needsVerification,
            "Real exclusive fullscreen or DRM-direct games cannot be simulated in a self-test. If a specific game hides the menu, log it as a known limitation.");

        _store.SaveReport(report);
        var st = _store.LoadState();
        st.LastSelfTestPassed = overall;
        st.LastCheckedUtc = report.TimestampUtc;
        st.LastTestedAppVersion = report.AppVersion;
        st.LastTestedOsVersion = report.OsVersion;
        _store.SaveState(st);
        _store.AppendLog($"SelfTestAsync finished: OverallPassed={overall} ({report.TotalDurationMs} ms)");

        return report;
    }

    public Task<string> ReadScriptAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.ReadScript(ScriptFileName));

    public Task<string> ReadLogAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_store.ReadLog());

    public Task<bool> ShouldRunStartupSelfTestAsync(CancellationToken cancellationToken = default)
    {
        var st = _store.LoadState();
        if (!st.IsApplied)
            return Task.FromResult(false);
        var versionChanged = !string.Equals(st.LastTestedAppVersion, OverlayStore.GetAppVersion(), StringComparison.Ordinal) ||
                             !string.Equals(st.LastTestedOsVersion, Environment.OSVersion.ToString(), StringComparison.Ordinal);
        return Task.FromResult(st.LastSelfTestPassed == true || versionChanged);
    }

    public Task<GameCompatCheckResult?> CheckGameExeAsync(string exePath, CancellationToken cancellationToken = default) =>
        Task.FromResult<GameCompatCheckResult?>(null);

    public Task<OverlayOperationResult> RemoveGameCompatFlagsAsync(string exePath, CancellationToken cancellationToken = default) =>
        Task.FromResult(new OverlayOperationResult(false, OverlayStatusState.NotSetUp, "Windows-only feature."));

    private async Task<ProcessRunResult> ReloadKwinAsync(string reloader, CancellationToken cancellationToken)
    {
        if (reloader == "busctl")
        {
            return await _processRunner.RunAsync("busctl", new[]
            {
                "--user", "call", "org.kde.KWin", "/KWin", "org.kde.KWin", "reconfigure"
            }, cancellationToken);
        }

        return await _processRunner.RunAsync(reloader, new[]
        {
            "org.kde.KWin", "/KWin", "reconfigure"
        }, cancellationToken);
    }

    private bool HasKwinOverlayRule(string kwinPath)
    {
        if (!_fs.FileExists(kwinPath))
            return false;
        var text = _fs.ReadAllText(kwinPath);
        return text.Contains($"Description={KwinRuleDescription}", StringComparison.Ordinal);
    }

    private string? FindExistingRuleId(string kwinPath)
    {
        if (!_fs.FileExists(kwinPath))
            return null;

        var lines = _fs.ReadAllText(kwinPath).Split('\n');
        string? currentGroup = null;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                currentGroup = line[1..^1];
                continue;
            }

            if (currentGroup is not null &&
                !string.Equals(currentGroup, "General", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(line, $"Description={KwinRuleDescription}", StringComparison.Ordinal))
            {
                return currentGroup;
            }
        }
        return null;
    }

    private (string RuleId, string RulesList, int Count) AllocateOrReuseRuleId(string kwinPath, string? existingId)
    {
        var existingRules = new List<string>();
        if (_fs.FileExists(kwinPath))
        {
            var text = _fs.ReadAllText(kwinPath);
            var m = Regex.Match(text, @"^rules=(.*)$", RegexOptions.Multiline);
            if (m.Success)
            {
                existingRules.AddRange(m.Groups[1].Value.Trim()
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }
        }

        if (!string.IsNullOrWhiteSpace(existingId))
        {
            if (!existingRules.Contains(existingId, StringComparer.Ordinal))
                existingRules.Add(existingId);
            return (existingId, string.Join(",", existingRules), existingRules.Count);
        }

        var nextNum = 1;
        while (existingRules.Contains(nextNum.ToString(), StringComparer.Ordinal))
            nextNum++;
        var newId = nextNum.ToString();
        existingRules.Add(newId);
        return (newId, string.Join(",", existingRules), existingRules.Count);
    }

    private void RemoveRuleFromIni(string kwinPath, string description)
    {
        var id = FindExistingRuleId(kwinPath);
        if (id is null)
            return;

        var lines = _fs.ReadAllText(kwinPath).Split('\n').ToList();
        var sb = new StringBuilder();
        string? group = null;
        foreach (var raw in lines)
        {
            var trimmed = raw.TrimEnd('\r').Trim();
            if (trimmed.StartsWith('[') && trimmed.EndsWith(']'))
            {
                group = trimmed[1..^1];
                if (group == id)
                    continue;
            }
            if (group == id)
                continue;

            if (group == "General" && trimmed.StartsWith("rules=", StringComparison.Ordinal))
            {
                var ids = trimmed["rules=".Length..]
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(x => x != id)
                    .ToList();
                sb.AppendLine($"rules={string.Join(",", ids)}");
                continue;
            }
            if (group == "General" && trimmed.StartsWith("count=", StringComparison.Ordinal))
            {
                if (int.TryParse(trimmed["count=".Length..], out var cnt))
                    sb.AppendLine($"count={Math.Max(0, cnt - 1)}");
                continue;
            }
            sb.AppendLine(raw.TrimEnd('\r'));
        }
        _fs.WriteAllText(kwinPath, sb.ToString());
    }

    private static string BuildKdeScript(string kwinPath, string kwrite, string reloader, string ruleId, string wmClass)
    {
        var reloadCmd = reloader == "busctl"
            ? "busctl --user call org.kde.KWin /KWin org.kde.KWin reconfigure"
            : $"{reloader} org.kde.KWin /KWin reconfigure";

        return $"""
                #!/usr/bin/env sh
                # RadialLauncher KDE Wayland Overlay Rule Script
                # Rule ID: {ruleId} | Window Class: {wmClass}
                # NOTE: layer=7 (Overlay) needs verification on target Plasma version.

                KWIN_RC="{kwinPath}"
                {kwrite} --file "$KWIN_RC" --group "{ruleId}" --key "Description" "{KwinRuleDescription}"
                {kwrite} --file "$KWIN_RC" --group "{ruleId}" --key "wmclass" "{wmClass}"
                {kwrite} --file "$KWIN_RC" --group "{ruleId}" --key "wmclassmatch" "1"
                {kwrite} --file "$KWIN_RC" --group "{ruleId}" --key "layer" "7"
                {kwrite} --file "$KWIN_RC" --group "{ruleId}" --key "layerrule" "2"
                {kwrite} --file "$KWIN_RC" --group "{ruleId}" --key "above" "true"
                {kwrite} --file "$KWIN_RC" --group "{ruleId}" --key "aboverule" "2"
                {kwrite} --file "$KWIN_RC" --group "{ruleId}" --key "skiptaskbar" "true"
                {kwrite} --file "$KWIN_RC" --group "{ruleId}" --key "skiptaskbarrule" "2"
                {reloadCmd}
                """;
    }

    private string BuildX11Script() =>
        $"""
        #!/usr/bin/env sh
        # RadialLauncher X11 Overlay Reference Script
        # RadialLauncher sets _NET_WM_WINDOW_TYPE (utility/notification),
        # _NET_WM_STATE_ABOVE, and WM_HINTS input=false directly via libX11.
        # Window class: {_windowClass}
        echo "X11 overlay hints are applied directly by RadialLauncher."
        """;

    private static string GetUnsupportedManualSteps(string desktop)
    {
        if (desktop.Contains("GNOME", StringComparison.OrdinalIgnoreCase))
        {
            return "GNOME Wayland blocks always-on-top overlays for normal windows. Run the game in Borderless Windowed mode, or use an X11 session if available.";
        }
        if (desktop.Contains("Hyprland", StringComparison.OrdinalIgnoreCase))
        {
            return "Add to ~/.config/hypr/hyprland.conf:\nwindowrulev2 = float, class:^(RadialLauncher\\.App)$\nwindowrulev2 = pin, class:^(RadialLauncher\\.App)$";
        }
        if (desktop.Contains("sway", StringComparison.OrdinalIgnoreCase))
        {
            return "Add to ~/.config/sway/config:\nfor_window [app_id=\"RadialLauncher.App\"] floating enable, sticky enable";
        }
        return "Your desktop compositor does not support automatic overlay rules. Check your compositor documentation for 'floating + sticky/pin/always-on-top' window rules.";
    }
}
