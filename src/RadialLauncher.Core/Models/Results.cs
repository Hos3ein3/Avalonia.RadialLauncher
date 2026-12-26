namespace RadialLauncher.Core.Models;

public sealed record LaunchResult(bool Success, string? ErrorMessage = null)
{
    public static LaunchResult Ok() => new(true);
    public static LaunchResult Fail(string message) => new(false, message);
}

public sealed record ValidationIssue(Guid NodeId, string Field, string Message);

public sealed class ValidationSummary
{
    public IReadOnlyList<ValidationIssue> Issues { get; }
    public bool IsValid => Issues.Count == 0;

    public ValidationSummary(IReadOnlyList<ValidationIssue> issues)
    {
        Issues = issues;
    }

    public IReadOnlyList<ValidationIssue> GetIssuesForNode(Guid nodeId) =>
        Issues.Where(i => i.NodeId == nodeId).ToList();
}

public sealed record SliceGeometryInfo(
    int SliceIndex,
    int ItemIndex,
    double StartAngleDegrees,
    double SweepAngleDegrees,
    double MidAngleDegrees,
    MenuNode Node);

public sealed record InstalledAppEntry(
    string Name,
    LaunchType LaunchType,
    string Command,
    string? Arguments = null,
    string? IconPath = null,
    string? SourceDescription = null,
    string? Hint = null);

public sealed record RingMetrics(
    double HubRadius,
    double RingThickness,
    double TotalOuterRadius,
    double ScaleFactor);
