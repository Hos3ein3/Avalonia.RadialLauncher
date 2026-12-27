namespace RadialLauncher.App.Views.PS4;

/// <summary>
/// The sounds of the PlayStation 4 pages: a soft tick when the focus moves, a click when something is chosen. The pages only say "moved" / "chosen";
/// the app connects these to its sound service (and the "sound when moving and selecting" setting), so a page needs no sound code of its own.
/// </summary>
public static class Ps4Sounds
{
    public static Action? Move { get; set; }
    public static Action? Select { get; set; }

    internal static void Moved() => Move?.Invoke();
    internal static void Chosen() => Select?.Invoke();
}
