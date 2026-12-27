namespace RadialLauncher.App.Views.Xbox360;

/// <summary>
/// The sounds of the Xbox 360 pages: a soft tick when the focus moves, a click when something is chosen. The pages only say "moved" / "chosen";
/// the app connects these to its sound service (and the "sound when moving and selecting" setting), so a page needs no sound code of its own.
/// </summary>
public static class Xbox360Sounds
{
    public static Action? Move { get; set; }
    public static Action? Select { get; set; }

    internal static void Moved() => Move?.Invoke();
    internal static void Chosen() => Select?.Invoke();
}
