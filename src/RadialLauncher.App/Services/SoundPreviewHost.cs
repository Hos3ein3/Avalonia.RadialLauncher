using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.Services;

/// <summary>Lets Settings play a navigation-sound preview through the running sound service.</summary>
public static class SoundPreviewHost
{
    public static ISoundFeedbackService? Current { get; set; }
}
