namespace RadialLauncher.Core.Models;

/// <summary>Copies parts of one setup into another, so two users can share a menu and still have their own look (or any mix).</summary>
public static class ConfigParts
{
    /// <summary>A copy of <paramref name="baseConfig"/> in which the <paramref name="parts"/> come from <paramref name="own"/>.</summary>
    public static MenuConfig Overlay(MenuConfig baseConfig, MenuConfig own, SettingParts parts)
    {
        var result = baseConfig.Clone();
        Copy(own, result, parts);
        return result;
    }

    public static void Copy(MenuConfig from, MenuConfig to, SettingParts parts)
    {
        var f = from.Settings;
        var t = to.Settings;
        if (parts.HasFlag(SettingParts.Menu))
        {
            to.Root = from.Root.Clone();
            to.Profiles = from.Profiles.Select(p => p.Clone()).ToList();
            to.StyleMenuOrders = MenuOrderService.CloneAll(from.StyleMenuOrders);
            t.MenuOrderPerTheme = f.MenuOrderPerTheme;
            t.BuiltInItemOrder = f.BuiltInItemOrder.ToDictionary(k => k.Key, k => new List<string>(k.Value));
            t.HiddenSystemCategoriesByStyle = f.HiddenSystemCategoriesByStyle.ToDictionary(k => k.Key, k => new List<string>(k.Value));
            t.ShowRecentMenu = f.ShowRecentMenu; t.ShowMediaControls = f.ShowMediaControls; t.ShowRunningApps = f.ShowRunningApps; t.ShowTimerMenu = f.ShowTimerMenu;
            t.ShowFocusMenu = f.ShowFocusMenu; t.ShowDeviceSwitcherMenu = f.ShowDeviceSwitcherMenu; t.ShowPowerMenu = f.ShowPowerMenu; t.ShowResourceMonitor = f.ShowResourceMonitor;
            t.ShowGalleryMenu = f.ShowGalleryMenu; t.ShowConnectedDevices = f.ShowConnectedDevices; t.ShowProfileMenu = f.ShowProfileMenu; t.ShowGameLibrary = f.ShowGameLibrary; t.ShowStore = f.ShowStore; t.ShowBrowserMenu = f.ShowBrowserMenu;
            t.ShowDateAndTime = f.ShowDateAndTime; t.ClockFormat = f.ClockFormat; t.ClockScalePercent = f.ClockScalePercent;
            t.ActiveProfileOverrideId = f.ActiveProfileOverrideId;
        }

        if (parts.HasFlag(SettingParts.MenuStyle))
        {
            t.MenuStyle = f.MenuStyle;
            t.ConsoleStyles = f.ConsoleStyles.ToDictionary(k => k.Key, k => k.Value.Clone());
            t.ThemeMedia = f.ThemeMedia.ToDictionary(k => k.Key, k => k.Value.Clone());
        }

        if (parts.HasFlag(SettingParts.Colors))
        {
            t.Theme = f.Theme;
            t.AccentColorHex = f.AccentColorHex;
            t.OpacityPercent = f.OpacityPercent;
            t.BlurStrengthPercent = f.BlurStrengthPercent;
            t.HighContrastTheme = f.HighContrastTheme;
        }

        if (parts.HasFlag(SettingParts.Sounds))
        {
            t.EnableSoundFeedback = f.EnableSoundFeedback;
            t.EnableSplashImage = f.EnableSplashImage; t.EnableSplashSound = f.EnableSplashSound; t.EnableSplashAnimation = f.EnableSplashAnimation; t.EnableSplashVideo = f.EnableSplashVideo;
            t.SplashAnimationId = f.SplashAnimationId; t.SplashVideoPath = f.SplashVideoPath;
            t.EnableMenuBackgroundSound = f.EnableMenuBackgroundSound; t.MenuBackgroundSoundPath = f.MenuBackgroundSoundPath;
            t.ShowLoadingScreen = f.ShowLoadingScreen; t.LoadingScreenAnimationId = f.LoadingScreenAnimationId; t.LoadingScreenSeconds = f.LoadingScreenSeconds;
        }

        if (parts.HasFlag(SettingParts.Controller))
        {
            t.ControllerProfiles = f.ControllerProfiles.ToDictionary(k => k.Key, k => new Dictionary<string, ControllerAction>(k.Value, StringComparer.OrdinalIgnoreCase));
            t.ActiveControllerProfileKey = f.ActiveControllerProfileKey;
            t.ControllerRemap = f.ControllerRemap.Clone();
            t.ControllerChords = f.ControllerChords.ToDictionary(k => k.Key, k => k.Value.Clone());
            t.Controllers = f.Controllers.Select(c => c.Clone()).ToList();
            t.ShowControllerStatusInMenus = f.ShowControllerStatusInMenus;
            t.ControllerMenuChord = f.ControllerMenuChord; t.OskToggleChord = f.OskToggleChord; t.EnableWindowSwitch = f.EnableWindowSwitch; t.WindowSwitchChord = f.WindowSwitchChord;
        }

        if (parts.HasFlag(SettingParts.Games))
        {
            to.GameLibrary = from.GameLibrary.Select(g => g).ToList();
            t.GameControllerProfiles = f.GameControllerProfiles.Select(g => g).ToList();
        }
    }
}
