using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

public sealed record ProfileContext(
    bool IsGamepadConnected,
    int ScreenCount,
    TimeSpan CurrentTimeOfDay,
    Func<string, bool> IsProcessRunning);

public static class ProfileSelector
{
    public static MenuNode SelectEffectiveRoot(MenuConfig config, ProfileContext context) =>
        SelectEffectiveProfile(config, context)?.Root ?? config.Root;

    public static MenuProfile? SelectEffectiveProfile(MenuConfig config, ProfileContext context)
    {
        if (config.Settings.ActiveProfileOverrideId is { } overrideId)
        {
            var manual = config.Profiles.FirstOrDefault(p => p.Id == overrideId);
            if (manual is not null)
                return manual;
        }

        if (!config.Settings.EnableSmartProfiles || config.Profiles.Count == 0)
            return null;

        foreach (var profile in config.Profiles)
        {
            if (Matches(profile, context))
                return profile;
        }

        return null;
    }

    public static bool Matches(MenuProfile profile, ProfileContext context) => profile.Trigger switch
    {
        ProfileTriggerType.GamepadConnected => context.IsGamepadConnected,
        ProfileTriggerType.ExternalDisplay => context.ScreenCount > 1,
        ProfileTriggerType.ProcessRunning => !string.IsNullOrWhiteSpace(profile.TriggerValue) &&
                                             context.IsProcessRunning(profile.TriggerValue.Trim()),
        ProfileTriggerType.TimeRange => IsWithinTimeRange(profile.TriggerValue, context.CurrentTimeOfDay),
        _ => false
    };

    public static bool IsWithinTimeRange(string? range, TimeSpan current)
    {
        if (string.IsNullOrWhiteSpace(range))
            return false;

        var parts = range.Split('-', 2, StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
            return false;

        if (!TimeSpan.TryParse(parts[0], out var start) || !TimeSpan.TryParse(parts[1], out var end))
            return false;

        if (start <= end)
            return current >= start && current <= end;

        // Overnight range (e.g. 22:00-06:00)
        return current >= start || current <= end;
    }
}
