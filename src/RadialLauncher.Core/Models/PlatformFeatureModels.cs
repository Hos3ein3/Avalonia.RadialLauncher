namespace RadialLauncher.Core.Models;

public enum PermissionState
{
    Granted = 0,
    Missing = 1,
    Unknown = 2
}

public sealed record PermissionItem(
    string Id,
    string Title,
    PermissionState Status,
    string Reason,
    string FixInstructions,
    string? CopyableSnippet = null,
    bool CanOpenSystemSettings = false,
    string? SystemSettingsTarget = null);

public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    string CurrentVersion,
    string? LatestVersion,
    string? ReleaseUrl,
    string? ErrorMessage = null,
    string? DownloadUrl = null,
    string? Notes = null);

public enum DiagnosticLogLevel
{
    Error = 0,
    Warning = 1,
    Info = 2,
    Debug = 3
}

public enum ActivationFallbackMode
{
    Notification = 0,
    Tray = 1,
    None = 2
}

public enum GamepadStickChoice
{
    Left = 0,
    Right = 1
}

public enum ColorBlindAccentPreset
{
    None = 0,
    OkabeItoBlue = 1,
    OkabeItoOrange = 2,
    OkabeItoVermilion = 3
}
