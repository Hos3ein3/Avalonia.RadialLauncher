using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.Services;

/// <summary>
/// Alt+Tab with the controller: holding the first button of the chord keeps Alt (Cmd on a Mac) pressed, every press of the second button taps Tab (the next
/// window), the bumpers or the D-pad move inside the switcher, and letting go of the first button releases Alt so the chosen window comes forward.
/// </summary>
public sealed class WindowSwitcher
{
    private readonly ISyntheticInputService _input;
    private readonly string _modifier;

    public WindowSwitcher(ISyntheticInputService input, bool isMac = false)
    {
        _input = input;
        _modifier = isMac ? "Win" : "Alt";            // "Win" is the Command key on a Mac in the synthetic input
    }

    /// <summary>True from the first step until the held button is let go.</summary>
    public bool Active { get; private set; }

    /// <summary>The next window (the first call opens the switcher).</summary>
    public void Next()
    {
        Begin();
        _input.SendKeyTap("Tab");
    }

    /// <summary>The previous window (Shift + Tab while the switcher is open).</summary>
    public void Previous()
    {
        Begin();
        _input.KeyEvent("Shift", true);
        _input.SendKeyTap("Tab");
        _input.KeyEvent("Shift", false);
    }

    /// <summary>An arrow key inside the switcher ("Left", "Right", "Up", "Down").</summary>
    public void Arrow(string direction)
    {
        Begin();
        _input.SendKeyTap(direction);
    }

    /// <summary>The held button was let go: the window that is chosen comes forward.</summary>
    public void End()
    {
        if (!Active)
            return;
        Active = false;
        _input.KeyEvent(_modifier, false);
    }

    private void Begin()
    {
        if (Active)
            return;
        Active = true;
        _input.KeyEvent(_modifier, true);
    }
}
