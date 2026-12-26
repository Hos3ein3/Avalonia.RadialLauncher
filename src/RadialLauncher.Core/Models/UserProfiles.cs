namespace RadialLauncher.Core.Models;

/// <summary>
/// A user profile is a complete, separate setup: its own menus, theme, settings, game library, game controller profiles and
/// context-aware profiles. Switching user swaps all of it.
/// </summary>
/// <summary>What changes when you switch to a user.</summary>
public enum UserSwitchScope
{
    /// <summary>The user has a whole setup of their own (menu, theme, settings, games, controller): everything changes.</summary>
    Everything = 0,
    /// <summary>Only the look changes (menu style, colours); the menu and every other setting stay as they are.</summary>
    LookOnly = 1,
    /// <summary>The user owns the parts ticked in <see cref="UserProfileInfo.OwnParts"/>; everything else is shared.</summary>
    Custom = 2
}

[Flags]
public enum SettingParts
{
    None = 0,
    /// <summary>The menu itself: icons, folders, order, context-aware profiles.</summary>
    Menu = 1,
    /// <summary>Menu style and everything that belongs to a theme (colours of a console style, startup, loading and sound choices per theme).</summary>
    MenuStyle = 2,
    /// <summary>Light / dark theme, accent colour, opacity, blur.</summary>
    Colors = 4,
    /// <summary>Navigation sound, splash, loading screen, background sound.</summary>
    Sounds = 8,
    /// <summary>Controller profiles, mapper, chords and your controllers.</summary>
    Controller = 16,
    /// <summary>The game library and game profiles.</summary>
    Games = 32,
    All = Menu | MenuStyle | Colors | Sounds | Controller | Games
}

public sealed class UserProfileInfo
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "User";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    /// <summary>The user's own picture (a file in the data folder); empty = initials on a coloured circle.</summary>
    public string ImagePath { get; set; } = string.Empty;
    public UserSwitchScope Scope { get; set; } = UserSwitchScope.Everything;
    /// <summary>For <see cref="UserSwitchScope.Custom"/>: the parts this user has of their own.</summary>
    public SettingParts OwnParts { get; set; } = SettingParts.MenuStyle | SettingParts.Colors;
    /// <summary>The user whose setup supplies everything this user does not own (needs a user with their own whole setup).</summary>
    public Guid? BaseUserId { get; set; }

    /// <summary>The parts that belong to this user alone.</summary>
    public SettingParts Own => Scope switch
    {
        UserSwitchScope.Everything => SettingParts.All,
        UserSwitchScope.LookOnly => SettingParts.MenuStyle | SettingParts.Colors,
        _ => OwnParts
    };
}

public sealed class UserProfileIndex
{
    public Guid ActiveId { get; set; }
    public List<UserProfileInfo> Users { get; set; } = new();

    public UserProfileInfo? Active => Users.FirstOrDefault(u => u.Id == ActiveId);
}
