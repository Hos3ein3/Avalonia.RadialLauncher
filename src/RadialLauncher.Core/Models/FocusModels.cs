namespace RadialLauncher.Core.Models;

public enum FocusMode
{
    NoActivate,
    Activate
}

public enum MenuFocusBehavior
{
    Auto,
    NoActivate,
    Activate
}

public enum MenuLifecycleState
{
    Closed,
    Opening,
    Open,
    Closing
}

public sealed record FocusCapabilities(
    bool CanCapturePrevious,
    bool CanRestorePrevious,
    bool SupportsNoActivate,
    string StrategyName,
    string? LimitationNote = null);

public sealed record FocusRestoreResult(
    bool Success,
    bool Retried,
    bool SkippedNoTarget,
    bool TargetClosed,
    bool TargetElevated,
    long ElapsedMs,
    string Strategy,
    string? FailureReason = null,
    bool NeedsVerification = false);

public sealed record FocusSelfTestScenarioResult(
    string Scenario,
    bool Passed,
    long RestoreTimeMs,
    string Detail,
    bool NeedsVerification = false);

public sealed record FocusSelfTestReport(
    DateTimeOffset TimestampUtc,
    string Platform,
    string SessionInfo,
    string StrategyName,
    bool OverallPassed,
    long TotalDurationMs,
    IReadOnlyList<FocusSelfTestScenarioResult> Scenarios,
    IReadOnlyList<string> NeedsVerificationItems,
    string? KnownLimitations = null);
