namespace RadialLauncher.Core.Models;

public enum ScreenSaverMode
{
    /// <summary>A built-in animation (starfield, bubbles, clock, or any of the console / launcher animations).</summary>
    Animation = 0,
    /// <summary>A slideshow of your pictures.</summary>
    Slideshow = 1
}

/// <summary>The screen saver: starts after the PC has been idle (no mouse, keyboard or controller input), ends on any input.</summary>
public sealed class ScreenSaverSettings
{
    public bool Enabled { get; set; }
    public int IdleMinutes { get; set; } = 10;
    public ScreenSaverMode Mode { get; set; } = ScreenSaverMode.Animation;
    public string AnimationId { get; set; } = "starfield";
    /// <summary>Folder with pictures for the slideshow; empty = Assets/myMedia/screensaver.</summary>
    public string SlideshowFolder { get; set; } = string.Empty;
    public int SlideSeconds { get; set; } = 8;
    public bool Shuffle { get; set; } = true;
    /// <summary>Slow zoom on each picture.</summary>
    public bool KenBurns { get; set; } = true;
    public bool ShowClock { get; set; } = true;
    /// <summary>0-80: darkens the picture / animation.</summary>
    public int DimPercent { get; set; }
    public bool NotWhileGameRunning { get; set; } = true;

    public ScreenSaverSettings Clone() => (ScreenSaverSettings)MemberwiseClone();

    public void Normalize()
    {
        IdleMinutes = Math.Clamp(IdleMinutes <= 0 ? 10 : IdleMinutes, 1, 240);
        SlideSeconds = Math.Clamp(SlideSeconds <= 0 ? 8 : SlideSeconds, 2, 120);
        DimPercent = Math.Clamp(DimPercent, 0, 80);
        if (string.IsNullOrWhiteSpace(AnimationId))
            AnimationId = "starfield";
        SlideshowFolder ??= string.Empty;
    }
}

public sealed record ScreenSaverAnimation(string Id, string Name, string Description);

public static class ScreenSaverAnimations
{
    public static IReadOnlyList<ScreenSaverAnimation> All { get; } = new List<ScreenSaverAnimation>
    {
        new("starfield", "Starfield", "Stars flying past, slowly."),
        new("bubbles", "Bubbles", "Soft glowing bubbles rising."),
        new("clock", "Big clock", "A large clock that drifts around the screen."),
    }.Concat(SplashAnimations.All.Select(a => new ScreenSaverAnimation(a.Id, a.Name, a.Description))).ToList();

    public static ScreenSaverAnimation Find(string? id) =>
        All.FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];
}
