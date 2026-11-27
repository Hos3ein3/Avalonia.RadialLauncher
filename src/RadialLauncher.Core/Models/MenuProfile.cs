namespace RadialLauncher.Core.Models;

public sealed class MenuProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Profile";
    public ProfileTriggerType Trigger { get; set; } = ProfileTriggerType.Manual;
    public string? TriggerValue { get; set; }
    public ThemePreference? ThemeOverride { get; set; }
    public string? AccentColorHexOverride { get; set; }
    public string? ActivationImageName { get; set; }
    public string? ActivationSoundName { get; set; }
    public MenuNode Root { get; set; } = new()
    {
        Id = Guid.Empty,
        Name = "Home",
        Type = MenuNodeType.Category
    };

    public MenuProfile Clone() => new()
    {
        Id = Id,
        Name = Name,
        Trigger = Trigger,
        TriggerValue = TriggerValue,
        ThemeOverride = ThemeOverride,
        AccentColorHexOverride = AccentColorHexOverride,
        ActivationImageName = ActivationImageName,
        ActivationSoundName = ActivationSoundName,
        Root = Root.Clone()
    };
}
