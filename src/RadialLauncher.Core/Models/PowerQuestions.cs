namespace RadialLauncher.Core.Models;

/// <summary>The question asked before a power action runs (shut down, restart, restart into another OS ...).</summary>
public static class PowerQuestions
{
    public sealed record Question(string Text, string ConfirmLabel);

    /// <summary>Null for entries that are not a power action (they get the general "run this?" question).</summary>
    public static Question? For(string? name)
    {
        var n = (name ?? string.Empty).Trim();
        if (n.Length == 0)
            return null;
        var warn = " Programs that are still open will be closed without saving.";
        if (n.StartsWith("Restart into ", StringComparison.OrdinalIgnoreCase))
            return new Question($"Restart the computer now and start {n["Restart into ".Length..]}?" + warn, "Restart now");
        if (n.StartsWith("Restart to firmware", StringComparison.OrdinalIgnoreCase))
            return new Question("Restart the computer now into the firmware (UEFI) settings?" + warn, "Restart now");
        if (n.Equals("Restart", StringComparison.OrdinalIgnoreCase))
            return new Question("Restart the computer now?" + warn, "Restart now");
        if (n.Equals("Shutdown", StringComparison.OrdinalIgnoreCase) || n.Equals("Shut Down", StringComparison.OrdinalIgnoreCase))
            return new Question("Shut the computer down now?" + warn, "Shut down now");
        if (n.Equals("Hibernate", StringComparison.OrdinalIgnoreCase))
            return new Question("Hibernate the computer now?", "Hibernate");
        if (n.Equals("Log Out", StringComparison.OrdinalIgnoreCase))
            return new Question("Log out now?" + warn, "Log out");
        return null;
    }
}
