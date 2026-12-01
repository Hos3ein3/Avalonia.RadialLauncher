namespace RadialLauncher.Core.Models;

/// <summary>
/// A user profile is a complete, separate setup: its own menus, theme, settings, game library, game controller profiles and
/// context-aware profiles. Switching user swaps all of it.
/// </summary>
public sealed class UserProfileInfo
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "User";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class UserProfileIndex
{
    public Guid ActiveId { get; set; }
    public List<UserProfileInfo> Users { get; set; } = new();

    public UserProfileInfo? Active => Users.FirstOrDefault(u => u.Id == ActiveId);
}
