namespace RadialLauncher.Core.Models;

public static class MenuNodeExtensions
{
    /// <summary>
    /// Entries of the Task manager (numbers, programs to end) act in place: choosing one must not close the menu, so the live numbers
    /// can change and the program you want to end can be chosen.
    /// </summary>
    public static bool KeepsMenuOpen(this MenuNode node) => node.AppDetails?.LaunchType == LaunchType.EndTask;
}
