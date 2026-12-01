namespace RadialLauncher.Core.Models;

public enum OverlayStatusState
{
    NotSetUp,
    Ready,
    PartlySetUp,
    NeedsAttention,
    NeedsManualStep
}

public sealed record ProcessRunResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool Started);

public sealed record OverlayConsentPreview(
    string Title,
    string Summary,
    IReadOnlyList<string> Changes,
    IReadOnlyList<string> FilesOrKeysTouched,
    bool RequiresAdmin,
    string? ScriptPreview);

public sealed record OverlayStatusResult(
    OverlayStatusState State,
    string StateLabel,
    string Summary,
    string PlatformDetail,
    string? NextStep = null,
    string? ScriptPath = null,
    string? LogPath = null,
    string? ReportPath = null,
    DateTimeOffset? LastCheckedUtc = null,
    bool IsFlatpak = false,
    string? FlatpakOverrideCommand = null);

public sealed record OverlayOperationResult(
    bool Success,
    OverlayStatusState NewState,
    string Message,
    string? ErrorCause = null,
    string? NextStep = null,
    string? BackupPath = null,
    string? ScriptPath = null,
    string? LogPath = null);

public sealed record OverlaySelfTestCheck(
    string Name,
    bool Passed,
    string Detail,
    bool NeedsVerification = false,
    long DurationMs = 0);

public sealed record OverlaySelfTestReport(
    DateTimeOffset TimestampUtc,
    string Platform,
    string SessionInfo,
    string AppVersion,
    string OsVersion,
    bool OverallPassed,
    long TotalDurationMs,
    IReadOnlyList<OverlaySelfTestCheck> Checks,
    IReadOnlyList<string> NeedsVerificationItems,
    string? KnownLimitations = null);

public sealed record OverlayHostWindowSnapshot(
    bool TestWindowShown,
    bool OverlayWindowShown,
    bool? OverlayVisibleNative,
    bool? OverlayAboveTestWindowInZOrder,
    bool? OverlayActivated,
    bool? DwmCloaked,
    bool? X11StateAboveConfirmed,
    long? MacWindowLevel,
    ulong? MacCollectionBehavior,
    string? DiagnosticNote = null);

public sealed record GameCompatCheckResult(
    string ExePath,
    bool HasCompatibilityFlags,
    IReadOnlyList<string> FlagsFound,
    string Summary,
    bool CanRemoveWithConsent);
