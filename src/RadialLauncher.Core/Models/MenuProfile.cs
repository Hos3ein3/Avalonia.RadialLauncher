namespace RadialLauncher.Core.Models;

/// <summary>What a context-aware profile may change: follow the general switch, or decide for itself.</summary>
public enum ProfileChange { UseGeneral = 0, Yes = 1, No = 2 }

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
    /// <summary>Does this profile swap the menu layout for its own? "No" keeps the user's normal menu and only changes the look.</summary>
    public ProfileChange ChangeMenu { get; set; }
    /// <summary>Does this profile change the look (menu style, theme, accent)?</summary>
    public ProfileChange ChangeTheme { get; set; }
    /// <summary>The menu style (PlayStation 5, Xbox One, Radial …) this profile uses; empty = the normal one. Needs <see cref="ChangeTheme"/>.</summary>
    public MenuStyleMode? MenuStyleOverride { get; set; }
    /// <summary>A picture for this profile (shown on the profile switch page); empty = initials.</summary>
    public string? ImagePath { get; set; }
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
        ChangeMenu = ChangeMenu,
        ChangeTheme = ChangeTheme,
        MenuStyleOverride = MenuStyleOverride,
        ImagePath = ImagePath,
        Root = Root.Clone()
    };
}

/// <summary>What the profile in use actually changes, after mixing its own choices with the general switches.</summary>
public sealed record ProfileEffects(bool ChangeMenu, bool ChangeTheme, MenuStyleMode? StyleOverride)
{
    public static ProfileEffects Resolve(AppSettings settings, MenuProfile? profile)
    {
        if (profile is null)
            return new ProfileEffects(false, false, null);
        var menu = profile.ChangeMenu switch { ProfileChange.Yes => true, ProfileChange.No => false, _ => settings.ContextProfilesChangeMenu };
        var theme = profile.ChangeTheme switch { ProfileChange.Yes => true, ProfileChange.No => false, _ => settings.ContextProfilesChangeTheme };
        return new ProfileEffects(menu, theme, theme && profile.MenuStyleOverride is { } s && s != MenuStyleMode.Auto ? s : null);
    }
}
