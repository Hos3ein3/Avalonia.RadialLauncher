namespace RadialLauncher.Core.Models;

/// <summary>The button chords of one controller. A null value means "use the general chord"; an empty one means "no chord".</summary>
public sealed class ControllerChordSettings
{
    /// <summary>Opens the menu from the controller (for example "Back+Start").</summary>
    public string? MenuChord { get; set; }
    /// <summary>Opens or closes the built-in keyboard (for example "Back+FaceTop").</summary>
    public string? OskChord { get; set; }
    /// <summary>Switches between windows like Alt+Tab: hold the first button (e.g. Options / Start) and press the second (e.g. Square) once for every step.</summary>
    public string? SwitchChord { get; set; }

    public ControllerChordSettings Clone() => (ControllerChordSettings)MemberwiseClone();
}
