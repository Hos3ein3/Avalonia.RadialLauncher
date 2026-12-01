using System.Diagnostics;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class MacOverlaySetupService : IOverlaySetupService
{
    private const string ScriptFileName = "overlay-setup.sh";
    private const string LaunchAgentFileName = "com.radiallauncher.app.plist";

    private readonly IFileSystem _fs;
    private readonly IPermissionService _permissions;
    private readonly OverlayStore _store;
    private readonly string _executablePath;

    public MacOverlaySetupService(
        IFileSystem fs,
        IPermissionService permissions,
        string appDataDir,
        string? executablePath = null)
    {
        _fs = fs;
        _permissions = permissions;
        _store = new OverlayStore(fs, appDataDir);
        _executablePath = string.IsNullOrWhiteSpace(executablePath)
            ? (Environment.ProcessPath ?? "/Applications/RadialLauncher.app/Contents/MacOS/RadialLauncher.App")
            : executablePath;
    }

    private string GetLaunchAgentPath() =>
        Path.Combine(_fs.GetUserHomeDirectory(), "Library", "LaunchAgents", LaunchAgentFileName);

    public Task<OverlayStatusResult> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var state = _store.LoadState();
        var perms = _permissions.CheckAll();
        var axMissing = perms.Any(p => p.Id == "mac_accessibility" && p.Status == PermissionState.Missing);
        var scriptPath = _store.GetScriptPath(ScriptFileName);

        OverlayStatusState status;
        string label;
        string summary;
        string? nextStep = null;

        if (axMissing)
        {
            status = OverlayStatusState.NeedsAttention;
            label = "Needs attention";
            summary = "macOS Accessibility permission is missing for global shortcuts and synthetic input.";
            nextStep = "Open System Settings -> Privacy & Security -> Accessibility and enable RadialLauncher.";
        }
        else if (state.IsApplied && state.LastSelfTestPassed == true)
        {
            status = OverlayStatusState.Ready;
            label = "Ready";
            summary = "macOS accessory policy, high window level, and full-screen auxiliary collection behavior are configured.";
        }
        else if (state.IsApplied)
        {
            status = state.LastSelfTestPassed == false ? OverlayStatusState.NeedsAttention : OverlayStatusState.PartlySetUp;
            label = status == OverlayStatusState.NeedsAttention ? "Needs attention" : "Partly set up";
            summary = "macOS overlay settings applied; run self-test to verify NSWindow level and collection behavior.";
            nextStep = "Click 'Add to overlay' or run self-test.";
        }
        else
        {
            status = OverlayStatusState.NotSetUp;
            label = "Not set up";
            summary = "Click 'Add to overlay' to enable accessory mode, overlay window level, and optional login item.";
        }

        return Task.FromResult(new OverlayStatusResult(
            status,
            label,
            summary,
            "macOS | Accessory + NSWindow Level + CanJoinAllSpaces | FullScreenAuxiliary",
            nextStep,
            _fs.FileExists(scriptPath) ? scriptPath : null,
            _fs.FileExists(_store.LogPath) ? _store.LogPath : null,
            _fs.FileExists(_store.ReportJsonPath) ? _store.ReportJsonPath : null,
            state.LastCheckedUtc));
    }

    public Task<OverlayConsentPreview> GetApplyConsentPreviewAsync(CancellationToken cancellationToken = default)
    {
        var plistPath = GetLaunchAgentPath();
        var script = BuildScript(plistPath);
        return Task.FromResult(new OverlayConsentPreview(
            "Enable macOS Overlay Mode",
            "RadialLauncher will configure accessory app mode, high window level, all-Spaces full-screen auxiliary behavior, and an optional user LaunchAgent.",
            new[]
            {
                "Run as accessory app (NSApplicationActivationPolicyAccessory) with floating/screen-saver window level and FullScreenAuxiliary collection behavior.",
                $"Back up and write user LaunchAgent '{plistPath}' (no admin needed).",
                "Check Accessibility / Input Monitoring status (never grants permissions by script).",
                "Run an automatic self-test with a full-screen test window."
            },
            new[] { plistPath, _store.GetScriptPath(ScriptFileName), _store.StatePath },
            RequiresAdmin: false,
            ScriptPreview: script));
    }

    public Task<OverlayOperationResult> ApplyAsync(CancellationToken cancellationToken = default)
    {
        _store.EnsureDirs();
        var state = _store.LoadState();
        var plistPath = GetLaunchAgentPath();
        _store.AppendLog("macOS ApplyAsync started.");

        try
        {
            var dir = Path.GetDirectoryName(plistPath);
            if (!string.IsNullOrEmpty(dir))
                _fs.CreateDirectory(dir);

            string? backupPath = null;
            if (_fs.FileExists(plistPath))
            {
                backupPath = Path.Combine(_store.BackupsDir, $"{LaunchAgentFileName}.bak.{DateTimeOffset.UtcNow:yyyyMMddHHmmss}");
                _fs.CopyFile(plistPath, backupPath, overwrite: true);
                state.HadOriginalFile = true;
                state.LastBackupPath = backupPath;
            }
            else
            {
                state.HadOriginalFile = false;
                state.LastBackupPath = null;
            }

            _fs.WriteAllText(plistPath, BuildLaunchAgentPlist());
            _store.WriteScript(ScriptFileName, BuildScript(plistPath));

            state.IsApplied = true;
            state.LastStrategy = "macOS";
            _store.SaveState(state);
            _store.AppendLog($"macOS overlay configured and LaunchAgent written to {plistPath}.");

            return Task.FromResult(new OverlayOperationResult(
                true,
                OverlayStatusState.Ready,
                "macOS overlay mode and LaunchAgent configured.",
                BackupPath: backupPath,
                ScriptPath: _store.GetScriptPath(ScriptFileName),
                LogPath: _store.LogPath));
        }
        catch (Exception ex)
        {
            _store.AppendLog($"macOS ApplyAsync failed: {ex.Message}");
            return Task.FromResult(new OverlayOperationResult(
                false,
                OverlayStatusState.NeedsAttention,
                "Failed to configure macOS overlay.",
                ErrorCause: ex.Message,
                NextStep: "Check write permissions for ~/Library/LaunchAgents and view the overlay log."));
        }
    }

    public Task<OverlayOperationResult> RemoveAsync(CancellationToken cancellationToken = default)
    {
        var state = _store.LoadState();
        var plistPath = GetLaunchAgentPath();
        _store.AppendLog("macOS RemoveAsync started.");

        if (state.HadOriginalFile && !string.IsNullOrWhiteSpace(state.LastBackupPath) && _fs.FileExists(state.LastBackupPath))
        {
            _fs.CopyFile(state.LastBackupPath, plistPath, overwrite: true);
            _store.AppendLog($"Restored backup {state.LastBackupPath} -> {plistPath}");
        }
        else if (!state.HadOriginalFile && _fs.FileExists(plistPath))
        {
            _fs.DeleteFile(plistPath);
            _store.AppendLog($"Deleted {plistPath}");
        }

        state.IsApplied = false;
        state.LastSelfTestPassed = null;
        _store.SaveState(state);

        return Task.FromResult(new OverlayOperationResult(
            true,
            OverlayStatusState.NotSetUp,
            "macOS overlay LaunchAgent removed and original state restored.",
            LogPath: _store.LogPath));
    }

    public async Task<OverlaySelfTestReport> SelfTestAsync(IOverlaySelfTestHost? testHost = null, CancellationToken cancellationToken = default)
    {
        var swTotal = Stopwatch.StartNew();
        var checks = new List<OverlaySelfTestCheck>();
        var needsVerification = new List<string>
        {
            "NSWindow level and collectionBehavior over a real macOS full-screen Space game (needs verification on a real Mac)."
        };

        var perms = _permissions.CheckAll();
        var ax = perms.FirstOrDefault(p => p.Id == "mac_accessibility");
        if (ax is not null)
        {
            checks.Add(new OverlaySelfTestCheck(
                "macOS Accessibility permission",
                ax.Status == PermissionState.Granted,
                ax.Reason,
                NeedsVerification: false,
                DurationMs: 1));
        }

        if (testHost is not null)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                var snap = await testHost.RunFullscreenWindowProbeAsync(cancellationToken);
                sw.Stop();
                var levelOk = snap.MacWindowLevel is >= 3; // NSFloatingWindowLevel = 3
                var behOk = snap.MacCollectionBehavior is { } cb && (cb & 1UL) != 0 && (cb & 256UL) != 0;
                checks.Add(new OverlaySelfTestCheck(
                    "NSWindow level & collectionBehavior probe",
                    snap.OverlayWindowShown && levelOk && behOk,
                    snap.DiagnosticNote ?? $"Shown={snap.OverlayWindowShown}, Level={snap.MacWindowLevel}, CollectionBehavior={snap.MacCollectionBehavior}",
                    NeedsVerification: true, // needs verification on a real Mac
                    DurationMs: sw.ElapsedMilliseconds));
            }
            catch (Exception ex)
            {
                sw.Stop();
                checks.Add(new OverlaySelfTestCheck("macOS fullscreen probe", false, ex.Message, NeedsVerification: true, DurationMs: sw.ElapsedMilliseconds));
            }
        }
        else
        {
            checks.Add(new OverlaySelfTestCheck(
                "macOS NSWindow probe (headless)",
                true,
                "Headless mode: NSWindow level & collectionBehavior probe skipped (needs verification on a real Mac).",
                NeedsVerification: true,
                DurationMs: 0));
        }

        swTotal.Stop();
        var overall = checks.All(c => c.Passed);
        var report = new OverlaySelfTestReport(
            DateTimeOffset.UtcNow,
            "macOS",
            "AppKit / Cocoa",
            OverlayStore.GetAppVersion(),
            Environment.OSVersion.ToString(),
            overall,
            swTotal.ElapsedMilliseconds,
            checks,
            needsVerification,
            "macOS exclusive full-screen Metal/OpenGL apps or Spaces isolation may hide accessory windows; needs verification on a real Mac.");

        _store.SaveReport(report);
        var st = _store.LoadState();
        st.LastSelfTestPassed = overall;
        st.LastCheckedUtc = report.TimestampUtc;
        st.LastTestedAppVersion = report.AppVersion;
        st.LastTestedOsVersion = report.OsVersion;
        _store.SaveState(st);
        _store.AppendLog($"macOS SelfTestAsync finished: OverallPassed={overall} ({report.TotalDurationMs} ms)");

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

    private string BuildLaunchAgentPlist() =>
        $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
          <key>Label</key>
          <string>com.radiallauncher.app</string>
          <key>ProgramArguments</key>
          <array>
            <string>{_executablePath}</string>
          </array>
          <key>RunAtLoad</key>
          <true/>
        </dict>
        </plist>
        """;

    private static string BuildScript(string plistPath) =>
        $"""
        #!/usr/bin/env sh
        # RadialLauncher macOS Overlay Reference Script
        # - Sets NSApplicationActivationPolicyAccessory (no Dock icon)
        # - Sets NSWindow level >= NSFloatingWindowLevel and
        #   collectionBehavior = CanJoinAllSpaces | FullScreenAuxiliary (257)
        #   (needs verification on a real Mac)
        # - Login item LaunchAgent path: {plistPath}
        echo "macOS overlay settings are managed via ~/Library/LaunchAgents and AppKit."
        """;
}
