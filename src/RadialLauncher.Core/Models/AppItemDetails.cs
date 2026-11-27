namespace RadialLauncher.Core.Models;

public sealed class AppItemDetails
{
    public LaunchType LaunchType { get; set; } = LaunchType.Executable;
    public string Command { get; set; } = string.Empty;
    public string? Arguments { get; set; }
    public string? WorkingDirectory { get; set; }
    public bool RunInTerminal { get; set; }
    public bool RequireConfirmation { get; set; }

    public AppItemDetails Clone() => new()
    {
        LaunchType = LaunchType,
        Command = Command,
        Arguments = Arguments,
        WorkingDirectory = WorkingDirectory,
        RunInTerminal = RunInTerminal,
        RequireConfirmation = RequireConfirmation
    };
}
