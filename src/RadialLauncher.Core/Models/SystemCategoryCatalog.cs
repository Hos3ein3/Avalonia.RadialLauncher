namespace RadialLauncher.Core.Models;

/// <summary>The built-in categories the app adds to the menu (Settings → Features), with their fixed ids.</summary>
public static class SystemCategoryCatalog
{
    public sealed record Entry(string Key, Guid Id, string Name, string Icon, Func<AppSettings, bool> IsEnabled);

    public static readonly IReadOnlyList<Entry> All =
    [
        new("recent",  Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0003"), "Recent",         "builtin:star",     s => s.ShowRecentMenu),
        new("media",   Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0002"), "Media",          "builtin:music",    s => s.ShowMediaControls),
        new("running", Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0004"), "Running Apps",   "builtin:terminal",     s => s.ShowRunningApps),
        new("timer",   Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0005"), "Timer",          "builtin:timer",    s => s.ShowTimerMenu),
        new("focus",   Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0006"), "Present / Focus","builtin:tv",s => s.ShowFocusMenu),
        new("devices", Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0007"), "Devices",        "builtin:speaker", s => s.ShowDeviceSwitcherMenu),
        new("monitor", Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0009"), "Task manager",   "builtin:desktop",  s => s.ShowResourceMonitor),
        new("games",   Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0008"), "Games",          "builtin:games",    s => s.ShowGameLibrary),
        new("store",   Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee000d"), "Store",          "builtin:store",    s => s.ShowStore),
        new("browser", Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee000e"), "Browser",        "builtin:globe",    s => s.ShowBrowserMenu),
        new("gallery", Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee000a"), "Gallery",         "builtin:photo",    s => s.ShowGalleryMenu),
        new("connected", Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee000b"), "Connected devices", "builtin:battery_charging", s => s.ShowConnectedDevices),
        new("profile", Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee000c"), "Profile", "builtin:user", s => s.ShowProfileMenu),
        new("power",   Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0001"), "Power",          "builtin:shutdown", s => s.ShowPowerMenu),
    ];

    /// <summary>Task manager, Profile and Power are buttons in the menu header (next to Manage and Settings), not cards.</summary>
    public static readonly IReadOnlySet<string> HeaderKeys = new HashSet<string> { "monitor", "profile", "power" };

    public static bool IsHeaderOnly(string key) => HeaderKeys.Contains(key);

    public static Entry? Find(Guid id) => All.FirstOrDefault(e => e.Id == id);

    public static MenuNode CreatePlaceholder(Entry e) => new()
    {
        Id = e.Id,
        Name = e.Name,
        IconPath = e.Icon,
        Type = MenuNodeType.Category,
        IsEnabled = true,
        IsSystemPlaceholder = true
    };
}
