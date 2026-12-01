using System.Diagnostics;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class WindowsOverlaySetupService : IOverlaySetupService
{
    private const string ScriptFileName = "overlay-setup.ps1";
    private const string RunSubKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "RadialLauncher";
    private const string AppCompatSubKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    private readonly IFileSystem _fs;
    private readonly IRegistryAccessor _registry;
    private readonly OverlayStore _store;
    private readonly string _executablePath;

    public WindowsOverlaySetupService(
        IFileSystem fs,
        IRegistryAccessor registry,
        string appDataDir,
        string? executablePath = null)
    {
        _fs = fs;
        _registry = registry;
        _store = new OverlayStore(fs, appDataDir);
        _executablePath = string.IsNullOrWhiteSpace(executablePath)
            ? (Environment.ProcessPath ?? "RadialLauncher.App.exe")
            : executablePath;
    }

    public Task<OverlayStatusResult> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var state = _store.LoadState();
        var elevatedFg = _registry.IsForegroundAppElevated();
        var isElevated = _registry.IsCurrentProcessElevated();
        var scriptPath = _store.GetScriptPath(ScriptFileName);

        OverlayStatusState status;
        string label;
        string summary;
        string? nextStep = null;

        if (elevatedFg && !isElevated)
        {
            status = OverlayStatusState.NeedsAttention;
            label = "Needs attention";
            summary = "The current foreground app is running as Administrator. A normal app cannot control elevated windows.";
            nextStep = "Only run RadialLauncher as Administrator if you specifically need to interact with elevated games.";
        }
        else if (state.IsApplied && state.LastSelfTestPassed == true)
        {
            status = OverlayStatusState.Ready;
            label = "Ready";
            summary = "Windows overlay window flags (Topmost, WS_EX_TOOLWINDOW, WS_EX_NOACTIVATE, WM_MOUSEACTIVATE) are active.";
        }
        else if (state.IsApplied)
        {
            status = state.LastSelfTestPassed == false ? OverlayStatusState.NeedsAttention : OverlayStatusState.PartlySetUp;
            label = status == OverlayStatusState.NeedsAttention ? "Needs attention" : "Partly set up";
            summary = status == OverlayStatusState.NeedsAttention
                ? "Overlay is enabled, but the last self-test found an issue."
                : "Overlay is enabled, waiting for self-test verification.";
            nextStep = "Click 'Add to overlay' or run self-test to verify z-order above fullscreen windows.";
        }
        else
        {
            status = OverlayStatusState.NotSetUp;
            label = "Not set up";
            summary = "Click 'Add to overlay' to configure Windows overlay window flags and optional startup entry.";
        }

        return Task.FromResult(new OverlayStatusResult(
            status,
            label,
            summary,
            $"Windows | Elevated: {isElevated} | Foreground Elevated: {elevatedFg}",
            nextStep,
            _fs.FileExists(scriptPath) ? scriptPath : null,
            _fs.FileExists(_store.LogPath) ? _store.LogPath : null,
            _fs.FileExists(_store.ReportJsonPath) ? _store.ReportJsonPath : null,
            state.LastCheckedUtc));
    }

    public Task<OverlayConsentPreview> GetApplyConsentPreviewAsync(CancellationToken cancellationToken = default)
    {
        var script = BuildScript();
        return Task.FromResult(new OverlayConsentPreview(
            "Enable Windows Overlay Mode",
            "RadialLauncher will configure its menu window as a non-activating topmost overlay and save a backup before any registry change.",
            new[]
            {
                "Apply Topmost, WS_EX_TOOLWINDOW, WS_EX_NOACTIVATE, and WM_MOUSEACTIVATE (MA_NOACTIVATE) on menu windows.",
                $"Back up HKCU\\{RunSubKey}\\{RunValueName} and register RadialLauncher to start with Windows (no admin needed).",
                "Save a readable PowerShell reference script in your app data folder.",
                "Run an automatic self-test with a fullscreen test window."
            },
            new[]
            {
                $@"HKCU\{RunSubKey}\{RunValueName}",
                _store.GetScriptPath(ScriptFileName),
                _store.StatePath
            },
            RequiresAdmin: false,
            ScriptPreview: script));
    }

    public Task<OverlayOperationResult> ApplyAsync(CancellationToken cancellationToken = default)
    {
        _store.EnsureDirs();
        var state = _store.LoadState();
        _store.AppendLog("Windows ApplyAsync started.");

        try
        {
            var existingRun = _registry.GetHkcuValue(RunSubKey, RunValueName);
            state.HadOriginalRegistryValue = existingRun is not null;
            state.OriginalRegistryValue = existingRun;

            var quotedExe = _executablePath.Contains(' ') && !_executablePath.StartsWith('"')
                ? $"\"{_executablePath}\""
                : _executablePath;
            _registry.SetHkcuValue(RunSubKey, RunValueName, quotedExe);

            var script = BuildScript();
            _store.WriteScript(ScriptFileName, script);

            state.IsApplied = true;
            state.LastStrategy = "Windows";
            _store.SaveState(state);
            _store.AppendLog($"Applied HKCU\\{RunSubKey}\\{RunValueName} = {quotedExe}");

            return Task.FromResult(new OverlayOperationResult(
                true,
                OverlayStatusState.Ready,
                "Windows overlay mode enabled and startup entry saved.",
                ScriptPath: _store.GetScriptPath(ScriptFileName),
                LogPath: _store.LogPath));
        }
        catch (Exception ex)
        {
            _store.AppendLog($"Windows ApplyAsync failed: {ex.Message}");
            return Task.FromResult(new OverlayOperationResult(
                false,
                OverlayStatusState.NeedsAttention,
                "Failed to apply Windows overlay settings.",
                ErrorCause: ex.Message,
                NextStep: "Check that your user account can write to HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Run."));
        }
    }

    public Task<OverlayOperationResult> RemoveAsync(CancellationToken cancellationToken = default)
    {
        var state = _store.LoadState();
        _store.AppendLog("Windows RemoveAsync started.");

        try
        {
            if (state.HadOriginalRegistryValue && state.OriginalRegistryValue is not null)
                _registry.SetHkcuValue(RunSubKey, RunValueName, state.OriginalRegistryValue);
            else
                _registry.DeleteHkcuValue(RunSubKey, RunValueName);

            // Restore any game compatibility flags that were removed with consent
            foreach (var kvp in state.GameCompatBackups)
            {
                if (kvp.Value is null)
                    _registry.DeleteHkcuValue(AppCompatSubKey, kvp.Key);
                else
                    _registry.SetHkcuValue(AppCompatSubKey, kvp.Key, kvp.Value);
            }
            state.GameCompatBackups.Clear();

            state.IsApplied = false;
            state.LastSelfTestPassed = null;
            _store.SaveState(state);
            _store.AppendLog("Windows overlay settings removed and backups restored.");

            return Task.FromResult(new OverlayOperationResult(
                true,
                OverlayStatusState.NotSetUp,
                "Windows overlay settings removed and backed-up registry values restored.",
                LogPath: _store.LogPath));
        }
        catch (Exception ex)
        {
            _store.AppendLog($"Windows RemoveAsync failed: {ex.Message}");
            return Task.FromResult(new OverlayOperationResult(
                false,
                OverlayStatusState.NeedsAttention,
                "Failed to remove Windows overlay settings.",
                ErrorCause: ex.Message,
                NextStep: "View the overlay log for the exact registry key error."));
        }
    }

    public Task<GameCompatCheckResult?> CheckGameExeAsync(string exePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return Task.FromResult<GameCompatCheckResult?>(null);

        var raw = _registry.GetHkcuValue(AppCompatSubKey, exePath);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return Task.FromResult<GameCompatCheckResult?>(new GameCompatCheckResult(
                exePath,
                false,
                Array.Empty<string>(),
                "No user AppCompatFlags found for this game. Windows Fullscreen Optimizations are not disabled.",
                false));
        }

        var flags = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(f => f != "~")
            .ToList();
        var hasDisableFso = flags.Any(f => f.Contains("DISABLEDXMAXIMIZEDWINDOWED", StringComparison.OrdinalIgnoreCase));
        var summary = hasDisableFso
            ? $"Found DISABLEDXMAXIMIZEDWINDOWED in AppCompatFlags ({raw}). This forces exclusive fullscreen and can block overlays."
            : $"Found AppCompatFlags: {raw}";

        return Task.FromResult<GameCompatCheckResult?>(new GameCompatCheckResult(
            exePath,
            flags.Count > 0,
            flags,
            summary,
            hasDisableFso));
    }

    public Task<OverlayOperationResult> RemoveGameCompatFlagsAsync(string exePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(exePath))
            return Task.FromResult(new OverlayOperationResult(false, OverlayStatusState.NeedsAttention, "No game .exe selected."));

        var state = _store.LoadState();
        var existing = _registry.GetHkcuValue(AppCompatSubKey, exePath);
        if (!state.GameCompatBackups.ContainsKey(exePath))
            state.GameCompatBackups[exePath] = existing;

        if (string.IsNullOrWhiteSpace(existing))
            return Task.FromResult(new OverlayOperationResult(true, OverlayStatusState.Ready, "No flags to remove."));

        var remaining = existing.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(f => !f.Contains("DISABLEDXMAXIMIZEDWINDOWED", StringComparison.OrdinalIgnoreCase) && f != "~")
            .ToList();

        if (remaining.Count == 0)
            _registry.DeleteHkcuValue(AppCompatSubKey, exePath);
        else
            _registry.SetHkcuValue(AppCompatSubKey, exePath, "~ " + string.Join(" ", remaining));

        _store.SaveState(state);
        _store.AppendLog($"Removed DISABLEDXMAXIMIZEDWINDOWED for '{exePath}' (backup saved).");

        return Task.FromResult(new OverlayOperationResult(
            true,
            OverlayStatusState.Ready,
            $"Removed fullscreen-optimization disable flag for {Path.GetFileName(exePath)} (backup saved; Remove undoes this).",
            LogPath: _store.LogPath));
    }

    public async Task<OverlaySelfTestReport> SelfTestAsync(IOverlaySelfTestHost? testHost = null, CancellationToken cancellationToken = default)
    {
        var swTotal = Stopwatch.StartNew();
        var checks = new List<OverlaySelfTestCheck>();
        var needsVerification = new List<string>();

        var fgElevated = _registry.IsForegroundAppElevated();
        checks.Add(new OverlaySelfTestCheck(
            "Foreground elevation check",
            true,
            fgElevated
                ? "Foreground window is elevated; non-elevated overlay cannot control elevated apps."
                : "Foreground window is not elevated.",
            NeedsVerification: false,
            DurationMs: 1));

        if (testHost is not null)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                var snap = await testHost.RunFullscreenWindowProbeAsync(cancellationToken);
                sw.Stop();
                var zOk = snap.OverlayVisibleNative == true &&
                          snap.OverlayAboveTestWindowInZOrder == true &&
                          snap.OverlayActivated != true &&
                          snap.DwmCloaked != true;
                checks.Add(new OverlaySelfTestCheck(
                    "Windows native z-order, visibility, DWM cloak & no-activate",
                    zOk,
                    snap.DiagnosticNote ?? $"Visible={snap.OverlayVisibleNative}, Above={snap.OverlayAboveTestWindowInZOrder}, Activated={snap.OverlayActivated}, Cloaked={snap.DwmCloaked}",
                    NeedsVerification: snap.OverlayAboveTestWindowInZOrder is null,
                    DurationMs: sw.ElapsedMilliseconds));
            }
            catch (Exception ex)
            {
                sw.Stop();
                checks.Add(new OverlaySelfTestCheck("Windows fullscreen window probe", false, ex.Message, DurationMs: sw.ElapsedMilliseconds));
            }
        }
        else
        {
            checks.Add(new OverlaySelfTestCheck(
                "Windows fullscreen window probe (headless)",
                true,
                "Headless mode: GUI z-order test skipped.",
                NeedsVerification: true,
                DurationMs: 0));
            needsVerification.Add("Windows z-order (GetWindow), IsWindowVisible, DWMWA_CLOAKED, and non-activation over a fullscreen window (needs verification on Windows desktop).");
        }

        swTotal.Stop();
        var overall = checks.All(c => c.Passed);
        var report = new OverlaySelfTestReport(
            DateTimeOffset.UtcNow,
            "Windows",
            "Win32 Desktop",
            OverlayStore.GetAppVersion(),
            Environment.OSVersion.ToString(),
            overall,
            swTotal.ElapsedMilliseconds,
            checks,
            needsVerification,
            "Real exclusive fullscreen cannot be simulated. On Windows 10/11 most games use Fullscreen Optimizations (borderless internally) where overlays work; if an exclusive-fullscreen game hides the menu, log it as a known limitation for that game.");

        _store.SaveReport(report);
        var st = _store.LoadState();
        st.LastSelfTestPassed = overall;
        st.LastCheckedUtc = report.TimestampUtc;
        st.LastTestedAppVersion = report.AppVersion;
        st.LastTestedOsVersion = report.OsVersion;
        _store.SaveState(st);
        _store.AppendLog($"Windows SelfTestAsync finished: OverallPassed={overall} ({report.TotalDurationMs} ms)");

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

    private string BuildScript() =>
        $"""
        # RadialLauncher Windows Overlay Reference Script
        # Window flags applied natively in-process (no DLL injection):
        #   WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE + Topmost + WM_MOUSEACTIVATE -> MA_NOACTIVATE
        # Optional HKCU Run entry (no admin required):
        New-Item -Path "HKCU:\{RunSubKey}" -Force | Out-Null
        Set-ItemProperty -Path "HKCU:\{RunSubKey}" -Name "{RunValueName}" -Value '"{_executablePath}"'
        """;
}
