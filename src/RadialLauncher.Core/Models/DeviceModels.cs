namespace RadialLauncher.Core.Models;

public enum DeviceKind
{
    AudioOutput = 0,
    AudioInput = 1,
    Display = 2,
    Mouse = 3,
    Keyboard = 4,
    Controller = 5
}

/// <summary>One connected piece of hardware shown on the I/O settings tab.</summary>
public sealed record DeviceInfo(
    DeviceKind Kind,
    string Id,
    string Name,
    string Detail = "",
    bool IsDefault = false);

/// <summary>One line of the system information shown on the I/O tab (e.g. Group "Operating system", Label "Version").</summary>
public sealed record SystemInfoEntry(string Group, string Label, string Value);
