namespace RadialLauncher.Core.Models;

public sealed class AppSettings
{
    public const int MinOpacityPercent = 30;
    public const int MaxOpacityPercent = 100;
    public const int MinHitTargetSizePx = 48;
    public const int MinHoverDelayMs = 100;
    public const int MaxHoverDelayMs = 400;
    public const int MinUiScalePercent = 50;
    public const int MaxUiScalePercent = 550;

    public MenuStyleMode MenuStyle { get; set; } = MenuStyleMode.Auto;
    public ThemePreference Theme { get; set; } = ThemePreference.FollowSystem;
    public int OpacityPercent { get; set; } = 92;
    public int BlurStrengthPercent { get; set; }
    public bool EnableBlur
    {
        get => BlurStrengthPercent > 0;
        set
        {
            if (value && BlurStrengthPercent == 0)
                BlurStrengthPercent = 60;
            else if (!value)
                BlurStrengthPercent = 0;
        }
    }
    public bool StartWithSystem { get; set; }
    public ScreenPreference ScreenMode { get; set; } = ScreenPreference.PointerScreen;
    public string? PreferredScreenName { get; set; }
    public int HitTargetSizePx { get; set; } = 52;
    public int HoverDelayMs { get; set; } = 180;
    public bool DwellToClick { get; set; }
    public bool EnableGamepad { get; set; }
    public bool OpenMenuWithController { get; set; } = true;
    public bool EnableTriggerWizard { get; set; } = true;
    public bool ReduceAnimation { get; set; }
    public bool ShowPowerMenu { get; set; }
    public int AutoCloseSeconds { get; set; }
    public bool EnableSoundFeedback { get; set; }
    public bool SnapCursorToCenter { get; set; }
    public int UiScalePercent { get; set; } = 100;

    /// <summary>When true, <see cref="UiScaleByScreen"/> overrides <see cref="UiScalePercent"/> per target screen.</summary>
    public bool SaveScalePerScreen { get; set; }
    public Dictionary<string, int> UiScaleByScreen { get; set; } = new();

    /// <summary>Key used in <see cref="UiScaleByScreen"/>: one entry per screen and menu style ("Screen 1|Radial").</summary>
    public static string ScaleKey(string screenName, MenuStyleMode style) =>
        $"{screenName}|{(style == MenuStyleMode.Auto ? MenuStyleMode.Radial : style)}";

    /// <summary>Scale for the screen a menu is currently opening on (not persisted).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int? RuntimeUiScaleOverride { get; set; }

    /// <summary>The scale rendering code should use: the per-screen override when set, otherwise the global scale.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int EffectiveUiScalePercent => Math.Clamp(RuntimeUiScaleOverride ?? UiScalePercent, MinUiScalePercent, MaxUiScalePercent);
    public bool ShowRecentMenu { get; set; }
    public bool ShowMediaControls { get; set; }
    public bool ShowRunningApps { get; set; }
    public bool ShowTimerMenu { get; set; }
    public bool ShowFocusMenu { get; set; }
    public bool ShowDeviceSwitcherMenu { get; set; }
    public string? AccentColorHex { get; set; }
    public bool ShowCornerDocks { get; set; }
    public Dictionary<ScreenCorner, Guid?> CornerAssignments { get; set; } = new();
    public bool RunInBackground { get; set; } = true;
    public string? OpenMenuShortcut { get; set; } = "Ctrl+Alt+R";
    public string LanguageCode { get; set; } = "auto";
    /// <summary>When off, a context-aware profile (night time, game running ...) never swaps the menu layout.</summary>
    public bool ContextProfilesChangeMenu { get; set; } = true;
    /// <summary>When off, a context-aware profile never changes the theme or accent color.</summary>
    public bool ContextProfilesChangeTheme { get; set; } = true;
    public bool EnableSmartProfiles { get; set; }
    public Guid? ActiveProfileOverrideId { get; set; }
    public bool EnableCustomRingGeometry { get; set; }
    public int RingThicknessScalePercent { get; set; } = 100;
    public int RingGapPx { get; set; } = 5;
    public int SliceSpacingDegrees { get; set; } = 2;
    public bool UseGlassGradientStyle { get; set; }
    /// <summary>When false (default) deep radial layers keep their ring size instead of shrinking to fit.</summary>
    public bool ShrinkDeepRings { get; set; }

    // Per-menu-style options (Settings -> Themes)
    public int RadialIconScalePercent { get; set; } = 100;
    public bool RadialLabelsOnHoverOnly { get; set; } = false;
    public bool TileOpenFoldersInNewPage { get; set; } = true;
    public int TileScalePercent { get; set; } = 100;
    public int ClassicCardWidthPx { get; set; } = 164;
    public bool ClassicSearchSubfolders { get; set; } = false;
    public int SpotlightMaxResults { get; set; } = 40;
    public bool SpotlightShowPath { get; set; } = true;
    public bool DockAtTop { get; set; } = false;
    public int DockIconSizePx { get; set; } = 56;
    public int CornerDockSizePx { get; set; } = 116;
    public bool RadialShowCenterTitle { get; set; } = true;
    public int RadialHoverEmphasisPercent { get; set; } = 100;
    public bool RadialShowShortcutPills { get; set; } = true;
    public int ClassicCardHeightPx { get; set; } = 116;
    public bool ClassicShowFolderBadge { get; set; } = true;
    public bool ClassicShowShortcutBadges { get; set; } = true;
    public bool TileRandomColors { get; set; } = true;
    public bool TileShowItemCount { get; set; } = true;
    public int TileSpacingPx { get; set; } = 5;
    public int SpotlightWidthPx { get; set; } = 840;
    public bool SpotlightShowBadges { get; set; } = true;
    public bool SpotlightSearchAllFolders { get; set; } = true;
    public bool DockShowHints { get; set; } = true;
    public int DockSpacingPx { get; set; } = 8;
    public bool DockShowUtilityButtons { get; set; } = true;
    public int CornerDockOpacityPercent { get; set; } = 100;
    public int CornerDockHoverGrowPx { get; set; } = 6;
    public bool CornerDockShowLabel { get; set; } = true;
    public int RadialHubSizePercent { get; set; } = 100;
    public int RadialBorderWidthPercent { get; set; } = 100;
    public bool ClassicShowBreadcrumbs { get; set; } = true;
    public int ClassicCardCornerRadiusPx { get; set; } = 12;
    public int ClassicLabelFontSize { get; set; } = 14;
    public int TileCornerRadiusPx { get; set; } = 3;
    public bool TileShowShortcutKeys { get; set; } = true;
    public int TileLabelFontSize { get; set; } = 13;
    public int SpotlightSearchFontSize { get; set; } = 18;
    public int SpotlightResultFontSize { get; set; } = 17;
    public bool SpotlightUpperPosition { get; set; } = false;
    public int DockCornerRadiusPx { get; set; } = 22;
    public int DockEdgeMarginPx { get; set; } = 16;
    public int CornerDockBorderPercent { get; set; } = 100;
    public int CornerDockIconSizePx { get; set; } = 26;
    public int RadialSliceOpacityPercent { get; set; } = 100;
    public int RadialLabelFontScalePercent { get; set; } = 100;
    public bool RadialShowPagination { get; set; } = true;
    public int RadialLabelMaxChars { get; set; } = 14;
    public int ClassicCardSpacingPx { get; set; } = 6;
    public int ClassicIconSizePx { get; set; } = 36;
    public bool ClassicShowSearchBox { get; set; } = true;
    public int ClassicLabelMaxLines { get; set; } = 2;
    public int TileIconSizePx { get; set; } = 40;
    public bool TileShowSearchBox { get; set; } = true;
    public bool TileShowTitle { get; set; } = true;
    public int TileBrightnessPercent { get; set; } = 100;
    public int SpotlightRowPaddingPx { get; set; } = 3;
    public int SpotlightIconSizePx { get; set; } = 30;
    public bool SpotlightShowHints { get; set; } = true;
    public int SpotlightCornerRadiusPx { get; set; } = 16;
    public bool SpotlightShowUtilityButtons { get; set; } = true;
    public bool DockShowTooltips { get; set; } = true;
    public int DockPaddingPx { get; set; } = 12;
    public int DockBorderWidthPercent { get; set; } = 100;
    public bool DockShowSeparator { get; set; } = true;
    public int CornerDockOffsetPx { get; set; } = 0;
    public int CornerDockLabelMaxChars { get; set; } = 10;
    public bool CornerDockHideUntilHover { get; set; } = false;
    public bool RadialIconTintOnHover { get; set; } = true;
    public int RadialLabelBackingPercent { get; set; } = 100;
    public int ClassicHeaderCornerRadiusPx { get; set; } = 12;
    public bool ClassicShowHeaderButtons { get; set; } = true;
    public int ClassicCardBorderWidthPx { get; set; } = 1;
    public int TileHeaderFontSize { get; set; } = 26;
    public bool TileShowHeaderButtons { get; set; } = true;
    public int SpotlightMaxListHeightPx { get; set; } = 560;
    public int SpotlightBorderWidthPx { get; set; } = 2;
    public bool SpotlightShowSearchIcon { get; set; } = true;
    public int SpotlightPaddingPx { get; set; } = 16;
    public int DockItemCornerRadiusPx { get; set; } = 14;
    public int DockUtilitySizePx { get; set; } = 44;
    public bool CornerDockShowBorder { get; set; } = true;
    public string? CornerDockFillColorHex { get; set; }
    public bool RememberLastFolder { get; set; } = false;
    public bool ShowLaunchToast { get; set; } = false;
    public bool UseNativeNotifications { get; set; } = false;
    public bool BlockMenuInFullscreen { get; set; } = false;
    public bool CloseOnFocusLoss { get; set; } = false;
    public string? BackgroundColorHex { get; set; }
    public int CarouselCardWidthPx { get; set; } = 200;
    public int CarouselCardHeightPx { get; set; } = 240;
    public int CarouselVisibleCards { get; set; } = 5;
    public int CarouselCenterScalePercent { get; set; } = 140;
    public int CarouselSpacingPx { get; set; } = 16;
    public int CarouselCardCornerRadiusPx { get; set; } = 18;
    public int CarouselSideOpacityPercent { get; set; } = 60;
    public int CarouselAnimationMs { get; set; } = 180;
    public int CarouselVerticalPositionPercent { get; set; } = 50;
    public bool CarouselShowLabels { get; set; } = true;
    public bool CarouselUseTileColors { get; set; } = true;
    public bool CarouselShowItemCount { get; set; } = true;
    public int RadialHubBorderWidthPercent { get; set; } = 100;
    public int RadialHubOpacityPercent { get; set; } = 100;
    public int ClassicContentMarginPx { get; set; } = 20;
    public int TileContentMarginPx { get; set; } = 40;
    public string? SpotlightPlaceholderText { get; set; }
    public bool SpotlightAutoSelectFirst { get; set; } = true;
    public bool DockShowScrollbar { get; set; } = true;
    public int CarouselFocusBorderPx { get; set; } = 3;
    public bool CarouselWrapAround { get; set; } = true;
    public bool CarouselShowPosition { get; set; } = true;
    public int ToastDurationSeconds { get; set; } = 5;
    public ScreenCorner ToastPosition { get; set; } = ScreenCorner.BottomRight;
    public int ToastWidthPx { get; set; } = 360;
    public bool ConfirmBeforeQuit { get; set; } = false;
    public int MenuOpenDelayMs { get; set; } = 0;
    public int CornerDockFontSize { get; set; } = 11;
    public bool EnableFlickToLaunch { get; set; }
    public bool EnableCustomLayoutSizing { get; set; }
    public bool EnableTrackpadScrubbing { get; set; }
    public bool EnableGamepadRumble { get; set; }
    public bool EnableSplashImage { get; set; }
    public bool EnableSplashSound { get; set; }
    public bool EnableSplashAnimation { get; set; }
    /// <summary>DS4Windows-style controller mapper (Settings → Controller).</summary>
    public ControllerRemapSettings ControllerRemap { get; set; } = new();
    public ScreenSaverSettings ScreenSaver { get; set; } = new();
    /// <summary>Play a video full screen at startup (a theme's own startup video wins over this one).</summary>
    public bool EnableSplashVideo { get; set; }
    public string SplashVideoPath { get; set; } = string.Empty;
    /// <summary>Loop a sound while the menu is open (a theme's own sound wins).</summary>
    public bool EnableMenuBackgroundSound { get; set; }
    public string MenuBackgroundSoundPath { get; set; } = string.Empty;
    /// <summary>Show a themed loading screen after launching an app until it appears (or the time runs out).</summary>
    public bool ShowLoadingScreen { get; set; } = true;
    public int LoadingScreenSeconds { get; set; } = 15;
    /// <summary>"theme" = the animation of the current menu theme, otherwise a <see cref="SplashAnimations"/> id.</summary>
    public string LoadingScreenAnimationId { get; set; } = SplashAnimations.ThemeId;
    /// <summary>When on, the order of icons / folders is stored per theme instead of once for all themes.</summary>
    public bool MenuOrderPerTheme { get; set; }
    /// <summary>Built-in categories (Power, Media, ...) a theme does not show: style key → category keys.</summary>
    public Dictionary<string, List<string>> HiddenSystemCategoriesByStyle { get; set; } = new();
    /// <summary>Order of the items inside each built-in category (key = category key, value = item names), set in the Menu editor.</summary>
    public Dictionary<string, List<string>> BuiltInItemOrder { get; set; } = new();
    /// <summary>Per-theme startup splash, sounds and loading screen (key = menu style name). Missing = use the general settings.</summary>
    public Dictionary<string, ThemeMediaSettings> ThemeMedia { get; set; } = new();
    /// <summary>"theme" (default) = a console / launcher's own animation, the RadialLauncher one for every other menu; or an animation id.</summary>
    public string SplashAnimationId { get; set; } = SplashAnimations.ThemeId;
    public List<string> RemovedSplashAssets { get; set; } = new();
    public string NavRightKey { get; set; } = "Right";
    public string NavLeftKey { get; set; } = "Left";
    public string NavDownKey { get; set; } = "Down";
    public string NavUpKey { get; set; } = "Up";
    public string NavConfirmKey { get; set; } = "Enter";
    public string NavBackKey { get; set; } = "Backspace";
    public string NavCloseKey { get; set; } = "Escape";
    public string NavTabKey { get; set; } = "Tab";
    public bool ShowDateAndTime { get; set; }
    /// <summary>Built-in menu: connected controllers and other devices with their battery and charging state.</summary>
    public bool ShowConnectedDevices { get; set; }
    /// <summary>Built-in menu: switch user or context-aware profile.</summary>
    public bool ShowProfileMenu { get; set; }
    /// <summary>When RadialLauncher starts: show the profile page and ask who is using it (true), or carry on with the profile used last (false, the default).</summary>
    public bool AskForProfileAtStartup { get; set; }
    public int ClockScalePercent { get; set; } = 100;
    public ClockFormat ClockFormat { get; set; } = ClockFormat.Full;
    /// <summary>Size of the controller / keyboard hints bar and battery pill shown in every menu style.</summary>
    public int InputHintsScalePercent { get; set; } = 100;

    /// <summary>Show the menu every time the launcher starts (including at login).</summary>
    public bool ShowMenuOnStartup { get; set; }

    // Resource monitor ("Most consuming hardware"): top CPU / RAM / GPU / network programs with End Task.
    public bool ShowResourceMonitor { get; set; }
    /// <summary>Adds a Gallery folder to the menu: the pictures, sounds and videos you put in Assets/myMedia/gallery.</summary>
    public bool ShowGalleryMenu { get; set; }
    /// <summary>false = shown only while a menu is open; true = always on screen.</summary>
    public bool ResourceMonitorAlwaysOn { get; set; }
    public ScreenCorner ResourceMonitorCorner { get; set; } = ScreenCorner.TopRight;
    public int ResourceMonitorScalePercent { get; set; } = 100;

    /// <summary>Colour/size changes per console style (only styles the user changed; others use the console default).</summary>
    public Dictionary<string, ConsoleStyleSettings> ConsoleStyles { get; set; } = new();

    public ConsoleStyleSettings ConsoleStyleFor(MenuStyleMode style) =>
        ConsoleStyles is not null && ConsoleStyles.TryGetValue(RadialLauncher.Core.Models.ConsoleStyles.Key(style), out var custom)
            ? custom.Clone()
            : RadialLauncher.Core.Models.ConsoleStyles.Default(style);

    // Floating control: an always-on-top panel with media, remote keys and a keyboard (for YouTube, Spotify ...).
    public bool EnableFloatingControl { get; set; }
    public ScreenCorner FloatingControlCorner { get; set; } = ScreenCorner.BottomRight;
    public int FloatingControlScalePercent { get; set; } = 100;
    /// <summary>0 = no background at all, only the buttons.</summary>
    public int FloatingControlBackgroundOpacityPercent { get; set; }
    /// <summary>Controller buttons held together to send controller input to the floating control and back.</summary>
    public string FloatingControlChord { get; set; } = "LB+RB";

    /// <summary>Per-game controller behaviour (see <see cref="GameControllerProfile"/>).</summary>
    public List<GameControllerProfile> GameControllerProfiles { get; set; } = new();

    // Game Library
    public bool ShowGameLibrary { get; set; }
    /// <summary>true = the Games category holds one folder per launcher (Steam, Heroic ...); false = one flat list.</summary>
    public bool GameLibraryFolderPerLauncher { get; set; }
    /// <summary>Optional SteamGridDB API key (steamgriddb.com/profile/preferences/api) used to download cover art.</summary>
    public string SteamGridDbApiKey { get; set; } = string.Empty;
    /// <summary>RAWG (rawg.io) key: release date, genres, ratings and average playtime of games.</summary>
    public string RawgApiKey { get; set; } = string.Empty;
    /// <summary>API League (apileague.com) key: the "Read more" page of a game and the Store's similar games.</summary>
    public string ApiLeagueApiKey { get; set; } = string.Empty;
    /// <summary>Store: games similar to the ones on the wishlist (API League).</summary>
    public bool StoreShowSimilar { get; set; } = true;
    /// <summary>Steam Web API key and the account's SteamID64: time played and last played of Steam games.</summary>
    public string SteamApiKey { get; set; } = string.Empty;
    public string SteamId64 { get; set; } = string.Empty;
    /// <summary>Shows the game information (year, genres, ratings, time played ...) on menus.</summary>
    public bool ShowGameInfo { get; set; } = true;
    /// <summary>The Store category: current prices of a wishlist from gg.deals (api.gg.deals, needs a free key).</summary>
    public bool ShowStore { get; set; }
    public string GgDealsApiKey { get; set; } = string.Empty;
    /// <summary>gg.deals region code for the prices: us, gb, de, fr, ca, au, es, it, nl, pl, br ...</summary>
    public string GgDealsRegion { get; set; } = "eu";
    /// <summary>True once the region was picked by hand (until then "us" from an older version becomes "eu").</summary>
    public bool GgDealsRegionChosen { get; set; }
    /// <summary>Steam app ids or Steam store links, one per line.</summary>
    public string StoreWishlist { get; set; } = string.Empty;
    /// <summary>Also lists the games on the Steam wishlist of <see cref="SteamId64"/> (public profile).</summary>
    public bool StoreIncludeSteamWishlist { get; set; } = true;
    /// <summary>Which lists the Store has: your wishlist, most popular (Steam top sellers), best deals (Steam specials), new releases and games at their historical low.</summary>
    public bool StoreShowWishlist { get; set; } = true;
    public bool StoreShowPopular { get; set; } = true;
    public bool StoreShowBest { get; set; } = true;
    public bool StoreShowNew { get; set; } = true;
    public bool StoreShowLow { get; set; } = true;
    /// <summary>A "Stores and deals sites" sub-category with the web shops (Steam, Epic, GOG, Ubisoft, EA ...), deal trackers and game-info sites as icons.</summary>
    public bool StoreShowSites { get; set; } = true;

    // ── Browser ──
    /// <summary>Which browser opens web pages: the built-in one (a real browser inside the app), an app-style window of an installed browser, or the system's default.</summary>
    public BrowserMode BrowserMode { get; set; } = BrowserMode.Embedded;
    public string BrowserHomeUrl { get; set; } = "https://duckduckgo.com/";
    /// <summary>Search address; {0} is replaced by what was typed in the address bar.</summary>
    public string BrowserSearchUrl { get; set; } = "https://duckduckgo.com/?q={0}";
    /// <summary>Web links of menu items (the Store, "Open a web address" items) open in the browser chosen here instead of the system's default.</summary>
    public bool BrowserOpenLinksInside { get; set; } = true;
    public bool BrowserFullscreen { get; set; } = true;
    public bool ShowBrowserMenu { get; set; }
    public List<BrowserBookmark> BrowserBookmarks { get; set; } = new()
    {
        new BrowserBookmark("DuckDuckGo", "https://duckduckgo.com/"),
        new BrowserBookmark("YouTube", "https://www.youtube.com/"),
        new BrowserBookmark("Wikipedia", "https://www.wikipedia.org/"),
        new BrowserBookmark("gg.deals", "https://gg.deals/"),
        new BrowserBookmark("Steam Store", "https://store.steampowered.com/")
    };
    /// <summary>Size of the battery card (controllers + laptop). 0 hides it. It is always drawn at least 1.3x the hints.</summary>
    public int BatteryScalePercent { get; set; } = 150;
    /// <summary>Size of the one-line status (user, profile, game, mapper) at the bottom of the menu.</summary>
    public int StatusLineScalePercent { get; set; } = 100;
    /// <summary>Hide the OS taskbar / panel while a full-screen menu is open (Windows and Linux).</summary>
    public bool HideTaskbarWhileMenuOpen { get; set; } = true;
    public string ActiveControllerProfileKey { get; set; } = "Xbox";
    /// <summary>Menu and keyboard chords per controller (key = controller profile key). A controller without an entry uses <see cref="ControllerMenuChord"/> / <see cref="OskToggleChord"/>.</summary>
    public Dictionary<string, ControllerChordSettings> ControllerChords { get; set; } = new();
    /// <summary>Your controllers (names, colours, show in menus), so two pads of one model can be told apart.</summary>
    public List<ControllerIdentity> Controllers { get; set; } = new();
    /// <summary>Show the name and status of the controllers in every menu (each controller can still be hidden).</summary>
    public bool ShowControllerStatusInMenus { get; set; } = true;

    /// <summary>The chord that opens the menu for a controller.</summary>
    public string MenuChordFor(string? profileKey) =>
        ControllerChords is not null && profileKey is not null && ControllerChords.TryGetValue(profileKey, out var c) && c?.MenuChord is { } own ? own : ControllerMenuChord;

    /// <summary>Shortcuts of the controller: a double press or a hold of a button runs an action (hide all windows, screenshot, open the keyboard ...).</summary>
    public bool EnableControllerShortcuts { get; set; } = true;
    public List<ControllerShortcut> ControllerShortcuts { get; set; } = RadialLauncher.Core.Models.ControllerShortcuts.Defaults();

    /// <summary>Switch between windows with the controller, like Alt+Tab (Cmd+Tab on a Mac): hold the first button of the chord and press the second.</summary>
    public bool EnableWindowSwitch { get; set; } = true;
    /// <summary>The general window-switch chord (Options + Square on a PlayStation pad, Menu + X on an Xbox pad): the first button is held, the second steps to the next window.</summary>
    public string WindowSwitchChord { get; set; } = "Start+FaceLeft";

    /// <summary>The chord that switches windows for a controller.</summary>
    public string SwitchChordFor(string? profileKey) =>
        ControllerChords is not null && profileKey is not null && ControllerChords.TryGetValue(profileKey, out var c) && c?.SwitchChord is { } own ? own : WindowSwitchChord;

    /// <summary>The chord that opens the built-in keyboard for a controller.</summary>
    public string OskChordFor(string? profileKey) =>
        ControllerChords is not null && profileKey is not null && ControllerChords.TryGetValue(profileKey, out var c) && c?.OskChord is { } own ? own : OskToggleChord;
    public Dictionary<string, Dictionary<string, ControllerAction>> ControllerProfiles { get; set; } = new();

    // Fonts per language
    public string EnglishFontFamily { get; set; } = "Inter";
    public string PersianFontFamily { get; set; } = "Vazirmatn";

    // Task 2: Menu Display & Focus
    public bool AlwaysOnTop { get; set; } = true;
    public ActivationFallbackMode ActivationFallback { get; set; } = ActivationFallbackMode.Notification;
    public bool WarnOnFullscreenGame { get; set; } = true;

    // Task 3: Gamepad Mouse Mode + On-Screen Keyboard
    public bool EnableGamepadMouse { get; set; }
    public string GamepadMouseToggleChord { get; set; } = "Back+Start";
    public GamepadStickChoice GamepadMouseStick { get; set; } = GamepadStickChoice.Left;
    public double GamepadMouseSensitivity { get; set; } = 12.0;
    public double GamepadMouseDeadZone { get; set; } = 0.20;
    public double GamepadMouseAcceleration { get; set; } = 1.5;
    public int GamepadMouseScrollSpeed { get; set; } = 3;
    public bool GamepadMouseInvertY { get; set; }
    public bool GamepadMouseDpadArrows { get; set; } = true;
    /// <summary>The stick moves the cursor all the time (while no launcher menu is open), without the toggle chord.</summary>
    public bool GamepadMouseAlwaysOn { get; set; }
    /// <summary>Shows the ProtonDB rating (Platinum, Gold ...) on the tiles of Steam games.</summary>
    public bool ShowProtonDbBadges { get; set; } = true;
    /// <summary>PS5 / DualShock 4 touchpad moves the cursor (press = left click, tap = optional click), except in the programs listed in <see cref="GamepadMouseExceptPrograms"/>.</summary>
    public bool EnableTouchpadMouse { get; set; }
    public double TouchpadMouseSensitivity { get; set; } = 1.0;
    public bool TouchpadTapToClick { get; set; } = true;
    /// <summary>Tap with two fingers = right click.</summary>
    public bool TouchpadTwoFingerRightClick { get; set; } = true;
    /// <summary>Pressing the pad in on its right half = right click (left half = left click), like a laptop touchpad.</summary>
    public bool TouchpadPressRightSide { get; set; } = true;
    /// <summary>Programs where the controller is left alone (comma or line separated, e.g. "steam, steamwebhelper"): no cursor, no mouse mode.</summary>
    public string GamepadMouseExceptPrograms { get; set; } = "steam, steamwebhelper";
    public bool IsGamepadMouseExcepted(string? program)
    {
        if (string.IsNullOrWhiteSpace(program) || string.IsNullOrWhiteSpace(GamepadMouseExceptPrograms))
            return false;
        var fg = ControllerRemapSettings.NormalizeProgram(program);
        return GamepadMouseExceptPrograms.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ControllerRemapSettings.NormalizeProgram)
            .Any(x => string.Equals(x, fg, StringComparison.OrdinalIgnoreCase));
    }
    public string OskLayout { get; set; } = "EN";
    /// <summary>Controller buttons held together to open / close the virtual keyboard (empty = only from gamepad mouse mode).</summary>
    public string OskToggleChord { get; set; } = string.Empty;
    /// <summary>The built-in on-screen keyboard (opened by a controller chord or by A on a text box). Off = it never opens.</summary>
    public bool EnableOnScreenKeyboard { get; set; } = true;

    // Task 4: Accessibility
    public bool HighContrastTheme { get; set; }
    public ColorBlindAccentPreset ColorBlindAccent { get; set; } = ColorBlindAccentPreset.None;
    public int FontScalePercent { get; set; } = 100;
    public int SoundVolumePercent { get; set; } = 70;
    public bool EnableNarration { get; set; }

    // Task 5: Update Check & Diagnostics
    public bool CheckUpdatesOnStartup { get; set; } = true;
    /// <summary>When a newer version is found, download it, install it and restart without asking.</summary>
    public bool AutoInstallUpdates { get; set; }
    public const string DefaultUpdateCheckUrl = "https://api.github.com/repos/Hos3ein3/Avalonia.RadialLauncher/releases/latest";
    public string UpdateCheckUrl { get; set; } = DefaultUpdateCheckUrl;
    public DiagnosticLogLevel LogLevel { get; set; } = DiagnosticLogLevel.Info;

    // Developer Publish Mode
    public bool DevModeEnabled { get; set; }
    public string PublishOs { get; set; } = "win";
    public string PublishCpu { get; set; } = "x64";
    public string PublishOutputFolder { get; set; } = "";
    public bool PublishSelfContained { get; set; } = true;

    // Confirmation Pages Media (from Assets/myMedia)
    public string ConfirmationImageAsset { get; set; } = "(None)";
    public string ConfirmationSoundAsset { get; set; } = "(None)";

    // Shell / OS Visibility
    public bool ShowInTaskbar { get; set; } = true;
    public bool ShowInStatusBar { get; set; } = true;
    public int MenuBackgroundOpacityPercent { get; set; } = 92;

    // Focus Management, Controller Chord & Game-Safe Mode (EA Javelin / Bazzite)
    public MenuFocusBehavior MenuFocusBehavior { get; set; } = MenuFocusBehavior.Auto;
    public string ControllerMenuChord { get; set; } = "Back+Start";
    public List<string> GameSafeExecutables { get; set; } = new()
    {
        "FC25.exe",
        "FC24.exe",
        "FIFA23.exe",
        "EAAntiCheat.GameServiceLauncher.exe"
    };

    public void Normalize()
    {
        OpacityPercent = Math.Clamp(OpacityPercent, MinOpacityPercent, MaxOpacityPercent);
        BlurStrengthPercent = Math.Clamp(BlurStrengthPercent, 0, 100);
        HitTargetSizePx = Math.Max(MinHitTargetSizePx, HitTargetSizePx);
        HoverDelayMs = HoverDelayMs <= 0 ? 0 : Math.Clamp(HoverDelayMs, MinHoverDelayMs, MaxHoverDelayMs);
        AutoCloseSeconds = Math.Max(0, AutoCloseSeconds);
        UiScalePercent = Math.Clamp(UiScalePercent, MinUiScalePercent, MaxUiScalePercent);
        UiScaleByScreen ??= new Dictionary<string, int>();
        foreach (var key in UiScaleByScreen.Keys.ToList())
            UiScaleByScreen[key] = Math.Clamp(UiScaleByScreen[key], MinUiScalePercent, MaxUiScalePercent);
        RingThicknessScalePercent = Math.Clamp(RingThicknessScalePercent, 70, 140);
        RingGapPx = Math.Clamp(RingGapPx, 0, 16);
        RadialHubBorderWidthPercent = Math.Clamp(RadialHubBorderWidthPercent, 0, 300);
        RadialHubOpacityPercent = Math.Clamp(RadialHubOpacityPercent, 30, 100);
        ClassicContentMarginPx = Math.Clamp(ClassicContentMarginPx, 0, 60);
        TileContentMarginPx = Math.Clamp(TileContentMarginPx, 0, 120);
        CarouselFocusBorderPx = Math.Clamp(CarouselFocusBorderPx, 0, 8);
        ToastDurationSeconds = Math.Clamp(ToastDurationSeconds, 1, 30);
        ToastWidthPx = Math.Clamp(ToastWidthPx, 260, 560);
        MenuOpenDelayMs = Math.Clamp(MenuOpenDelayMs, 0, 1500);
        RadialLabelBackingPercent = Math.Clamp(RadialLabelBackingPercent, 0, 100);
        ClassicHeaderCornerRadiusPx = Math.Clamp(ClassicHeaderCornerRadiusPx, 0, 28);
        ClassicCardBorderWidthPx = Math.Clamp(ClassicCardBorderWidthPx, 0, 5);
        TileHeaderFontSize = Math.Clamp(TileHeaderFontSize, 16, 48);
        SpotlightMaxListHeightPx = Math.Clamp(SpotlightMaxListHeightPx, 200, 900);
        SpotlightBorderWidthPx = Math.Clamp(SpotlightBorderWidthPx, 0, 6);
        SpotlightPaddingPx = Math.Clamp(SpotlightPaddingPx, 4, 40);
        DockItemCornerRadiusPx = Math.Clamp(DockItemCornerRadiusPx, 0, 28);
        DockUtilitySizePx = Math.Clamp(DockUtilitySizePx, 30, 64);
        CarouselCardWidthPx = Math.Clamp(CarouselCardWidthPx, 120, 360);
        CarouselCardHeightPx = Math.Clamp(CarouselCardHeightPx, 120, 420);
        CarouselVisibleCards = Math.Clamp(CarouselVisibleCards, 3, 9);
        CarouselCenterScalePercent = Math.Clamp(CarouselCenterScalePercent, 100, 200);
        CarouselSpacingPx = Math.Clamp(CarouselSpacingPx, -40, 80);
        CarouselCardCornerRadiusPx = Math.Clamp(CarouselCardCornerRadiusPx, 0, 40);
        CarouselSideOpacityPercent = Math.Clamp(CarouselSideOpacityPercent, 20, 100);
        CarouselAnimationMs = Math.Clamp(CarouselAnimationMs, 0, 600);
        CarouselVerticalPositionPercent = Math.Clamp(CarouselVerticalPositionPercent, 20, 80);
        RadialSliceOpacityPercent = Math.Clamp(RadialSliceOpacityPercent, 30, 100);
        RadialLabelFontScalePercent = Math.Clamp(RadialLabelFontScalePercent, 70, 160);
        RadialLabelMaxChars = Math.Clamp(RadialLabelMaxChars, 6, 24);
        ClassicCardSpacingPx = Math.Clamp(ClassicCardSpacingPx, 0, 30);
        ClassicIconSizePx = Math.Clamp(ClassicIconSizePx, 20, 80);
        ClassicLabelMaxLines = Math.Clamp(ClassicLabelMaxLines, 1, 4);
        TileIconSizePx = Math.Clamp(TileIconSizePx, 20, 80);
        TileBrightnessPercent = Math.Clamp(TileBrightnessPercent, 50, 130);
        SpotlightRowPaddingPx = Math.Clamp(SpotlightRowPaddingPx, 0, 16);
        SpotlightIconSizePx = Math.Clamp(SpotlightIconSizePx, 16, 48);
        SpotlightCornerRadiusPx = Math.Clamp(SpotlightCornerRadiusPx, 0, 40);
        DockPaddingPx = Math.Clamp(DockPaddingPx, 2, 30);
        DockBorderWidthPercent = Math.Clamp(DockBorderWidthPercent, 0, 300);
        CornerDockOffsetPx = Math.Clamp(CornerDockOffsetPx, 0, 60);
        CornerDockLabelMaxChars = Math.Clamp(CornerDockLabelMaxChars, 4, 16);
        CornerDockFontSize = Math.Clamp(CornerDockFontSize, 8, 16);
        RadialHubSizePercent = Math.Clamp(RadialHubSizePercent, 70, 140);
        RadialBorderWidthPercent = Math.Clamp(RadialBorderWidthPercent, 0, 300);
        ClassicCardCornerRadiusPx = Math.Clamp(ClassicCardCornerRadiusPx, 0, 28);
        ClassicLabelFontSize = Math.Clamp(ClassicLabelFontSize, 11, 22);
        TileCornerRadiusPx = Math.Clamp(TileCornerRadiusPx, 0, 20);
        TileLabelFontSize = Math.Clamp(TileLabelFontSize, 10, 20);
        SpotlightSearchFontSize = Math.Clamp(SpotlightSearchFontSize, 12, 30);
        SpotlightResultFontSize = Math.Clamp(SpotlightResultFontSize, 12, 26);
        DockCornerRadiusPx = Math.Clamp(DockCornerRadiusPx, 0, 40);
        DockEdgeMarginPx = Math.Clamp(DockEdgeMarginPx, 0, 80);
        CornerDockBorderPercent = Math.Clamp(CornerDockBorderPercent, 0, 300);
        CornerDockIconSizePx = Math.Clamp(CornerDockIconSizePx, 16, 64);
        RadialHoverEmphasisPercent = Math.Clamp(RadialHoverEmphasisPercent, 0, 200);
        ClassicCardHeightPx = Math.Clamp(ClassicCardHeightPx, 90, 260);
        TileSpacingPx = Math.Clamp(TileSpacingPx, 0, 20);
        SpotlightWidthPx = Math.Clamp(SpotlightWidthPx, 520, 1400);
        DockSpacingPx = Math.Clamp(DockSpacingPx, 2, 24);
        CornerDockOpacityPercent = Math.Clamp(CornerDockOpacityPercent, 30, 100);
        CornerDockHoverGrowPx = Math.Clamp(CornerDockHoverGrowPx, 0, 30);
        RadialIconScalePercent = Math.Clamp(RadialIconScalePercent, 50, 160);
        TileScalePercent = Math.Clamp(TileScalePercent, 60, 160);
        ClassicCardWidthPx = Math.Clamp(ClassicCardWidthPx, 110, 300);
        SpotlightMaxResults = Math.Clamp(SpotlightMaxResults, 5, 60);
        DockIconSizePx = Math.Clamp(DockIconSizePx, 36, 110);
        CornerDockSizePx = Math.Clamp(CornerDockSizePx, 80, 280);
        SliceSpacingDegrees = Math.Clamp(SliceSpacingDegrees, 0, 8);
        CornerAssignments ??= new Dictionary<ScreenCorner, Guid?>();
        RemovedSplashAssets ??= new List<string>();
        SplashVideoPath ??= string.Empty;
        ControllerRemap ??= new ControllerRemapSettings();
        ScreenSaver ??= new ScreenSaverSettings();
        ScreenSaver.Normalize();
        ControllerRemap.EnsureDefaults();
        if (string.IsNullOrWhiteSpace(LoadingScreenAnimationId))
            LoadingScreenAnimationId = SplashAnimations.ThemeId;
        MenuBackgroundSoundPath ??= string.Empty;
        LoadingScreenSeconds = Math.Clamp(LoadingScreenSeconds <= 0 ? 15 : LoadingScreenSeconds, 3, 120);
        HiddenSystemCategoriesByStyle ??= new Dictionary<string, List<string>>();
        BuiltInItemOrder ??= new Dictionary<string, List<string>>();
        ThemeMedia ??= new Dictionary<string, ThemeMediaSettings>();
        foreach (var tm in ThemeMedia.Values) tm?.Normalize();
        if (string.IsNullOrWhiteSpace(SplashAnimationId))
            SplashAnimationId = SplashAnimations.ThemeId;
        NavRightKey = string.IsNullOrWhiteSpace(NavRightKey) ? "Right" : NavRightKey.Trim();
        NavLeftKey = string.IsNullOrWhiteSpace(NavLeftKey) ? "Left" : NavLeftKey.Trim();
        NavDownKey = string.IsNullOrWhiteSpace(NavDownKey) ? "Down" : NavDownKey.Trim();
        NavUpKey = string.IsNullOrWhiteSpace(NavUpKey) ? "Up" : NavUpKey.Trim();
        NavConfirmKey = string.IsNullOrWhiteSpace(NavConfirmKey) ? "Enter" : NavConfirmKey.Trim();
        NavBackKey = string.IsNullOrWhiteSpace(NavBackKey) ? "Backspace" : NavBackKey.Trim();
        NavCloseKey = string.IsNullOrWhiteSpace(NavCloseKey) ? "Escape" : NavCloseKey.Trim();
        NavTabKey = string.IsNullOrWhiteSpace(NavTabKey) ? "Tab" : NavTabKey.Trim();
        ClockScalePercent = Math.Clamp(ClockScalePercent, 50, 250);
        InputHintsScalePercent = Math.Clamp(InputHintsScalePercent, 0, 300);
        FloatingControlScalePercent = Math.Clamp(FloatingControlScalePercent, 60, 250);
        ResourceMonitorScalePercent = Math.Clamp(ResourceMonitorScalePercent, 60, 250);
        ConsoleStyles ??= new Dictionary<string, ConsoleStyleSettings>();
        FloatingControlBackgroundOpacityPercent = Math.Clamp(FloatingControlBackgroundOpacityPercent, 0, 100);
        FloatingControlChord = FloatingControlChord?.Trim() ?? string.Empty;
        GameControllerProfiles ??= new List<GameControllerProfile>();
        SteamGridDbApiKey = SteamGridDbApiKey?.Trim() ?? string.Empty;
        RawgApiKey = RawgApiKey?.Trim() ?? string.Empty;
        ApiLeagueApiKey = ApiLeagueApiKey?.Trim() ?? string.Empty;
        SteamApiKey = SteamApiKey?.Trim() ?? string.Empty;
        SteamId64 = SteamId64?.Trim() ?? string.Empty;
        GgDealsApiKey = GgDealsApiKey?.Trim() ?? string.Empty;
        GgDealsRegion = string.IsNullOrWhiteSpace(GgDealsRegion) ? "eu" : GgDealsRegion.Trim().ToLowerInvariant();
        if (!GgDealsRegionChosen && GgDealsRegion == "us")
            GgDealsRegion = "eu";              // prices in euro unless a region was chosen by hand
        StoreWishlist ??= string.Empty;
        BrowserHomeUrl = string.IsNullOrWhiteSpace(BrowserHomeUrl) ? "https://duckduckgo.com/" : BrowserHomeUrl.Trim();
        BrowserSearchUrl = string.IsNullOrWhiteSpace(BrowserSearchUrl) || !BrowserSearchUrl.Contains("{0}") ? "https://duckduckgo.com/?q={0}" : BrowserSearchUrl.Trim();
        BrowserBookmarks ??= new();
        BatteryScalePercent = Math.Clamp(BatteryScalePercent, 0, 300);
        StatusLineScalePercent = Math.Clamp(StatusLineScalePercent <= 0 ? 100 : StatusLineScalePercent, 50, 300);
        ControllerMenuChord = ControllerMenuChord?.Trim() ?? string.Empty;
        ControllerChords ??= new Dictionary<string, ControllerChordSettings>();
        Controllers ??= new List<ControllerIdentity>();
        ActiveControllerProfileKey = string.IsNullOrWhiteSpace(ActiveControllerProfileKey) ? "Xbox" : ActiveControllerProfileKey.Trim();
        ControllerProfiles ??= new Dictionary<string, Dictionary<string, ControllerAction>>(StringComparer.OrdinalIgnoreCase);
        EnglishFontFamily = string.IsNullOrWhiteSpace(EnglishFontFamily) ? "Inter" : EnglishFontFamily.Trim();
        PersianFontFamily = string.IsNullOrWhiteSpace(PersianFontFamily) ? "Vazirmatn" : PersianFontFamily.Trim();
        GamepadMouseToggleChord = string.IsNullOrWhiteSpace(GamepadMouseToggleChord) ? "Back+Start" : GamepadMouseToggleChord.Trim();
        GamepadMouseSensitivity = Math.Clamp(GamepadMouseSensitivity, 2.0, 40.0);
        TouchpadMouseSensitivity = Math.Clamp(TouchpadMouseSensitivity <= 0 ? 1.0 : TouchpadMouseSensitivity, 0.2, 5.0);
        GamepadMouseDeadZone = Math.Clamp(GamepadMouseDeadZone, 0.05, 0.5);
        GamepadMouseAcceleration = Math.Clamp(GamepadMouseAcceleration, 1.0, 3.0);
        GamepadMouseScrollSpeed = Math.Clamp(GamepadMouseScrollSpeed, 1, 10);
        OskLayout = string.IsNullOrWhiteSpace(OskLayout) ? "EN" : OskLayout.Trim().ToUpperInvariant();
        OskToggleChord = (OskToggleChord ?? string.Empty).Trim();
        ControllerShortcuts = (ControllerShortcuts ?? RadialLauncher.Core.Models.ControllerShortcuts.Defaults()).Where(x => x is not null && !string.IsNullOrWhiteSpace(x.Button) && x.Action != ShortcutAction.None).ToList();
        WindowSwitchChord = string.IsNullOrWhiteSpace(WindowSwitchChord) ? "Start+FaceLeft" : WindowSwitchChord.Trim();
        FontScalePercent = Math.Clamp(FontScalePercent, 80, 200);
        SoundVolumePercent = Math.Clamp(SoundVolumePercent, 0, 100);
        if (string.IsNullOrWhiteSpace(UpdateCheckUrl))
            UpdateCheckUrl = DefaultUpdateCheckUrl;
        PublishOs = string.IsNullOrWhiteSpace(PublishOs) ? "win" : PublishOs.Trim();
        PublishCpu = string.IsNullOrWhiteSpace(PublishCpu) ? "x64" : PublishCpu.Trim();
        if (!string.IsNullOrWhiteSpace(AccentColorHex))
            AccentColorHex = AccentColorHex.Trim();
    }

    public AppSettings Clone() => new()
    {
        MenuStyle = MenuStyle,
        Theme = Theme,
        OpacityPercent = OpacityPercent,
        BlurStrengthPercent = BlurStrengthPercent,
        StartWithSystem = StartWithSystem,
        ScreenMode = ScreenMode,
        PreferredScreenName = PreferredScreenName,
        HitTargetSizePx = HitTargetSizePx,
        HoverDelayMs = HoverDelayMs,
        DwellToClick = DwellToClick,
        EnableGamepad = EnableGamepad,
        OpenMenuWithController = OpenMenuWithController,
        EnableTriggerWizard = EnableTriggerWizard,
        ReduceAnimation = ReduceAnimation,
        ShowPowerMenu = ShowPowerMenu,
        AutoCloseSeconds = AutoCloseSeconds,
        EnableSoundFeedback = EnableSoundFeedback,
        SnapCursorToCenter = SnapCursorToCenter,
        UiScalePercent = UiScalePercent,
        SaveScalePerScreen = SaveScalePerScreen,
        UiScaleByScreen = new Dictionary<string, int>(UiScaleByScreen ?? new Dictionary<string, int>()),
        RuntimeUiScaleOverride = RuntimeUiScaleOverride,
        ShowRecentMenu = ShowRecentMenu,
        ShowMediaControls = ShowMediaControls,
        ShowRunningApps = ShowRunningApps,
        ShowTimerMenu = ShowTimerMenu,
        ShowFocusMenu = ShowFocusMenu,
        ShowDeviceSwitcherMenu = ShowDeviceSwitcherMenu,
        AccentColorHex = AccentColorHex,
        ShowCornerDocks = ShowCornerDocks,
        CornerAssignments = new Dictionary<ScreenCorner, Guid?>(CornerAssignments),
        RunInBackground = RunInBackground,
        OpenMenuShortcut = OpenMenuShortcut,
        LanguageCode = LanguageCode,
        EnableSmartProfiles = EnableSmartProfiles,
        ContextProfilesChangeMenu = ContextProfilesChangeMenu,
        ContextProfilesChangeTheme = ContextProfilesChangeTheme,
        ActiveProfileOverrideId = ActiveProfileOverrideId,
        EnableCustomRingGeometry = EnableCustomRingGeometry,
        RingThicknessScalePercent = RingThicknessScalePercent,
        RingGapPx = RingGapPx,
        SliceSpacingDegrees = SliceSpacingDegrees,
        UseGlassGradientStyle = UseGlassGradientStyle,
        ShrinkDeepRings = ShrinkDeepRings,
        RadialIconScalePercent = RadialIconScalePercent,
        RadialLabelsOnHoverOnly = RadialLabelsOnHoverOnly,
        TileOpenFoldersInNewPage = TileOpenFoldersInNewPage,
        TileScalePercent = TileScalePercent,
        ClassicCardWidthPx = ClassicCardWidthPx,
        ClassicSearchSubfolders = ClassicSearchSubfolders,
        SpotlightMaxResults = SpotlightMaxResults,
        SpotlightShowPath = SpotlightShowPath,
        DockAtTop = DockAtTop,
        DockIconSizePx = DockIconSizePx,
        CornerDockSizePx = CornerDockSizePx,
        RadialShowCenterTitle = RadialShowCenterTitle,
        RadialHoverEmphasisPercent = RadialHoverEmphasisPercent,
        RadialShowShortcutPills = RadialShowShortcutPills,
        ClassicCardHeightPx = ClassicCardHeightPx,
        ClassicShowFolderBadge = ClassicShowFolderBadge,
        ClassicShowShortcutBadges = ClassicShowShortcutBadges,
        TileRandomColors = TileRandomColors,
        TileShowItemCount = TileShowItemCount,
        TileSpacingPx = TileSpacingPx,
        SpotlightWidthPx = SpotlightWidthPx,
        SpotlightShowBadges = SpotlightShowBadges,
        SpotlightSearchAllFolders = SpotlightSearchAllFolders,
        DockShowHints = DockShowHints,
        DockSpacingPx = DockSpacingPx,
        DockShowUtilityButtons = DockShowUtilityButtons,
        CornerDockOpacityPercent = CornerDockOpacityPercent,
        CornerDockHoverGrowPx = CornerDockHoverGrowPx,
        CornerDockShowLabel = CornerDockShowLabel,
        RadialHubSizePercent = RadialHubSizePercent,
        RadialBorderWidthPercent = RadialBorderWidthPercent,
        ClassicShowBreadcrumbs = ClassicShowBreadcrumbs,
        ClassicCardCornerRadiusPx = ClassicCardCornerRadiusPx,
        ClassicLabelFontSize = ClassicLabelFontSize,
        TileCornerRadiusPx = TileCornerRadiusPx,
        TileShowShortcutKeys = TileShowShortcutKeys,
        TileLabelFontSize = TileLabelFontSize,
        SpotlightSearchFontSize = SpotlightSearchFontSize,
        SpotlightResultFontSize = SpotlightResultFontSize,
        SpotlightUpperPosition = SpotlightUpperPosition,
        DockCornerRadiusPx = DockCornerRadiusPx,
        DockEdgeMarginPx = DockEdgeMarginPx,
        CornerDockBorderPercent = CornerDockBorderPercent,
        CornerDockIconSizePx = CornerDockIconSizePx,
        RadialSliceOpacityPercent = RadialSliceOpacityPercent,
        RadialLabelFontScalePercent = RadialLabelFontScalePercent,
        RadialShowPagination = RadialShowPagination,
        RadialLabelMaxChars = RadialLabelMaxChars,
        ClassicCardSpacingPx = ClassicCardSpacingPx,
        ClassicIconSizePx = ClassicIconSizePx,
        ClassicShowSearchBox = ClassicShowSearchBox,
        ClassicLabelMaxLines = ClassicLabelMaxLines,
        TileIconSizePx = TileIconSizePx,
        TileShowSearchBox = TileShowSearchBox,
        TileShowTitle = TileShowTitle,
        TileBrightnessPercent = TileBrightnessPercent,
        SpotlightRowPaddingPx = SpotlightRowPaddingPx,
        SpotlightIconSizePx = SpotlightIconSizePx,
        SpotlightShowHints = SpotlightShowHints,
        SpotlightCornerRadiusPx = SpotlightCornerRadiusPx,
        SpotlightShowUtilityButtons = SpotlightShowUtilityButtons,
        DockShowTooltips = DockShowTooltips,
        DockPaddingPx = DockPaddingPx,
        DockBorderWidthPercent = DockBorderWidthPercent,
        DockShowSeparator = DockShowSeparator,
        CornerDockOffsetPx = CornerDockOffsetPx,
        CornerDockLabelMaxChars = CornerDockLabelMaxChars,
        CornerDockHideUntilHover = CornerDockHideUntilHover,
        RadialIconTintOnHover = RadialIconTintOnHover,
        RadialLabelBackingPercent = RadialLabelBackingPercent,
        ClassicHeaderCornerRadiusPx = ClassicHeaderCornerRadiusPx,
        ClassicShowHeaderButtons = ClassicShowHeaderButtons,
        ClassicCardBorderWidthPx = ClassicCardBorderWidthPx,
        TileHeaderFontSize = TileHeaderFontSize,
        TileShowHeaderButtons = TileShowHeaderButtons,
        SpotlightMaxListHeightPx = SpotlightMaxListHeightPx,
        SpotlightBorderWidthPx = SpotlightBorderWidthPx,
        SpotlightShowSearchIcon = SpotlightShowSearchIcon,
        SpotlightPaddingPx = SpotlightPaddingPx,
        DockItemCornerRadiusPx = DockItemCornerRadiusPx,
        DockUtilitySizePx = DockUtilitySizePx,
        CornerDockShowBorder = CornerDockShowBorder,
        CornerDockFillColorHex = CornerDockFillColorHex,
        RememberLastFolder = RememberLastFolder,
        ShowLaunchToast = ShowLaunchToast,
        UseNativeNotifications = UseNativeNotifications,
        BlockMenuInFullscreen = BlockMenuInFullscreen,
        CloseOnFocusLoss = CloseOnFocusLoss,
        BackgroundColorHex = BackgroundColorHex,
        CarouselCardWidthPx = CarouselCardWidthPx,
        CarouselCardHeightPx = CarouselCardHeightPx,
        CarouselVisibleCards = CarouselVisibleCards,
        CarouselCenterScalePercent = CarouselCenterScalePercent,
        CarouselSpacingPx = CarouselSpacingPx,
        CarouselCardCornerRadiusPx = CarouselCardCornerRadiusPx,
        CarouselSideOpacityPercent = CarouselSideOpacityPercent,
        CarouselAnimationMs = CarouselAnimationMs,
        CarouselVerticalPositionPercent = CarouselVerticalPositionPercent,
        CarouselShowLabels = CarouselShowLabels,
        CarouselUseTileColors = CarouselUseTileColors,
        CarouselShowItemCount = CarouselShowItemCount,
        RadialHubBorderWidthPercent = RadialHubBorderWidthPercent,
        RadialHubOpacityPercent = RadialHubOpacityPercent,
        ClassicContentMarginPx = ClassicContentMarginPx,
        TileContentMarginPx = TileContentMarginPx,
        SpotlightPlaceholderText = SpotlightPlaceholderText,
        SpotlightAutoSelectFirst = SpotlightAutoSelectFirst,
        DockShowScrollbar = DockShowScrollbar,
        CarouselFocusBorderPx = CarouselFocusBorderPx,
        CarouselWrapAround = CarouselWrapAround,
        CarouselShowPosition = CarouselShowPosition,
        ToastDurationSeconds = ToastDurationSeconds,
        ToastPosition = ToastPosition,
        ToastWidthPx = ToastWidthPx,
        ConfirmBeforeQuit = ConfirmBeforeQuit,
        MenuOpenDelayMs = MenuOpenDelayMs,
        CornerDockFontSize = CornerDockFontSize,
        EnableFlickToLaunch = EnableFlickToLaunch,
        EnableCustomLayoutSizing = EnableCustomLayoutSizing,
        EnableTrackpadScrubbing = EnableTrackpadScrubbing,
        EnableGamepadRumble = EnableGamepadRumble,
        EnableSplashImage = EnableSplashImage,
        EnableSplashSound = EnableSplashSound,
        EnableSplashAnimation = EnableSplashAnimation,
        ControllerRemap = (ControllerRemap ?? new()).Clone(),
        ScreenSaver = (ScreenSaver ?? new()).Clone(),
        EnableSplashVideo = EnableSplashVideo,
        SplashVideoPath = SplashVideoPath,
        EnableMenuBackgroundSound = EnableMenuBackgroundSound,
        MenuBackgroundSoundPath = MenuBackgroundSoundPath,
        ShowLoadingScreen = ShowLoadingScreen,
        LoadingScreenSeconds = LoadingScreenSeconds,
        LoadingScreenAnimationId = LoadingScreenAnimationId,
        MenuOrderPerTheme = MenuOrderPerTheme,
        HiddenSystemCategoriesByStyle = (HiddenSystemCategoriesByStyle ?? new()).ToDictionary(k => k.Key, k => new List<string>(k.Value)),
        BuiltInItemOrder = (BuiltInItemOrder ?? new()).ToDictionary(k => k.Key, k => new List<string>(k.Value)),
        ThemeMedia = (ThemeMedia ?? new()).Where(k => k.Value is not null).ToDictionary(k => k.Key, k => k.Value.Clone()),
        SplashAnimationId = SplashAnimationId,
        RemovedSplashAssets = new List<string>(RemovedSplashAssets),
        NavRightKey = NavRightKey,
        NavLeftKey = NavLeftKey,
        NavDownKey = NavDownKey,
        NavUpKey = NavUpKey,
        NavConfirmKey = NavConfirmKey,
        NavBackKey = NavBackKey,
        NavCloseKey = NavCloseKey,
        NavTabKey = NavTabKey,
        ShowDateAndTime = ShowDateAndTime,
        ShowConnectedDevices = ShowConnectedDevices,
        ShowProfileMenu = ShowProfileMenu,
        AskForProfileAtStartup = AskForProfileAtStartup,
        ClockFormat = ClockFormat,
        ClockScalePercent = ClockScalePercent,
        InputHintsScalePercent = InputHintsScalePercent,
        ShowMenuOnStartup = ShowMenuOnStartup,
        ShowResourceMonitor = ShowResourceMonitor,
        ShowGalleryMenu = ShowGalleryMenu,
        ResourceMonitorAlwaysOn = ResourceMonitorAlwaysOn,
        ResourceMonitorCorner = ResourceMonitorCorner,
        ResourceMonitorScalePercent = ResourceMonitorScalePercent,
        ConsoleStyles = (ConsoleStyles ?? new()).ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
        EnableFloatingControl = EnableFloatingControl,
        FloatingControlCorner = FloatingControlCorner,
        FloatingControlScalePercent = FloatingControlScalePercent,
        FloatingControlBackgroundOpacityPercent = FloatingControlBackgroundOpacityPercent,
        FloatingControlChord = FloatingControlChord,
        GameControllerProfiles = (GameControllerProfiles ?? new()).Select(g => g.Clone()).ToList(),
        ShowGameLibrary = ShowGameLibrary,
        GameLibraryFolderPerLauncher = GameLibraryFolderPerLauncher,
        SteamGridDbApiKey = SteamGridDbApiKey,
        RawgApiKey = RawgApiKey,
        ApiLeagueApiKey = ApiLeagueApiKey,
        StoreShowSimilar = StoreShowSimilar,
        SteamApiKey = SteamApiKey,
        SteamId64 = SteamId64,
        ShowGameInfo = ShowGameInfo,
        ShowStore = ShowStore,
        GgDealsApiKey = GgDealsApiKey,
        GgDealsRegion = GgDealsRegion,
        GgDealsRegionChosen = GgDealsRegionChosen,
        StoreWishlist = StoreWishlist,
        StoreIncludeSteamWishlist = StoreIncludeSteamWishlist,
        StoreShowWishlist = StoreShowWishlist,
        StoreShowPopular = StoreShowPopular,
        StoreShowBest = StoreShowBest,
        StoreShowNew = StoreShowNew,
        StoreShowLow = StoreShowLow,
        StoreShowSites = StoreShowSites,
        BrowserMode = BrowserMode,
        BrowserHomeUrl = BrowserHomeUrl,
        BrowserSearchUrl = BrowserSearchUrl,
        BrowserOpenLinksInside = BrowserOpenLinksInside,
        BrowserFullscreen = BrowserFullscreen,
        ShowBrowserMenu = ShowBrowserMenu,
        BrowserBookmarks = BrowserBookmarks.Select(b => new BrowserBookmark(b.Title, b.Url)).ToList(),
        BatteryScalePercent = BatteryScalePercent,
        StatusLineScalePercent = StatusLineScalePercent,
        HideTaskbarWhileMenuOpen = HideTaskbarWhileMenuOpen,
        ActiveControllerProfileKey = ActiveControllerProfileKey,
        ControllerProfiles = ControllerProfileDefaults.CloneProfiles(ControllerProfiles),
        EnglishFontFamily = EnglishFontFamily,
        PersianFontFamily = PersianFontFamily,
        AlwaysOnTop = AlwaysOnTop,
        ActivationFallback = ActivationFallback,
        WarnOnFullscreenGame = WarnOnFullscreenGame,
        EnableGamepadMouse = EnableGamepadMouse,
        GamepadMouseToggleChord = GamepadMouseToggleChord,
        GamepadMouseStick = GamepadMouseStick,
        GamepadMouseSensitivity = GamepadMouseSensitivity,
        GamepadMouseDeadZone = GamepadMouseDeadZone,
        GamepadMouseAcceleration = GamepadMouseAcceleration,
        GamepadMouseScrollSpeed = GamepadMouseScrollSpeed,
        GamepadMouseInvertY = GamepadMouseInvertY,
        GamepadMouseDpadArrows = GamepadMouseDpadArrows,
        GamepadMouseAlwaysOn = GamepadMouseAlwaysOn,
        ShowProtonDbBadges = ShowProtonDbBadges,
        EnableTouchpadMouse = EnableTouchpadMouse,
        TouchpadMouseSensitivity = TouchpadMouseSensitivity,
        TouchpadTapToClick = TouchpadTapToClick,
        TouchpadTwoFingerRightClick = TouchpadTwoFingerRightClick,
        TouchpadPressRightSide = TouchpadPressRightSide,
        GamepadMouseExceptPrograms = GamepadMouseExceptPrograms,
        OskLayout = OskLayout,
        OskToggleChord = OskToggleChord,
        EnableWindowSwitch = EnableWindowSwitch,
        EnableControllerShortcuts = EnableControllerShortcuts,
        ControllerShortcuts = (ControllerShortcuts ?? new()).Where(x => x is not null).Select(x => x.Clone()).ToList(),
        WindowSwitchChord = WindowSwitchChord,
        EnableOnScreenKeyboard = EnableOnScreenKeyboard,
        HighContrastTheme = HighContrastTheme,
        ColorBlindAccent = ColorBlindAccent,
        FontScalePercent = FontScalePercent,
        SoundVolumePercent = SoundVolumePercent,
        EnableNarration = EnableNarration,
        CheckUpdatesOnStartup = CheckUpdatesOnStartup,
        AutoInstallUpdates = AutoInstallUpdates,
        UpdateCheckUrl = UpdateCheckUrl,
        LogLevel = LogLevel,
        DevModeEnabled = DevModeEnabled,
        PublishOs = PublishOs,
        PublishCpu = PublishCpu,
        PublishOutputFolder = PublishOutputFolder,
        PublishSelfContained = PublishSelfContained,
        ConfirmationImageAsset = ConfirmationImageAsset,
        ConfirmationSoundAsset = ConfirmationSoundAsset,
        ShowInTaskbar = ShowInTaskbar,
        ShowInStatusBar = ShowInStatusBar,
        MenuBackgroundOpacityPercent = MenuBackgroundOpacityPercent,
        MenuFocusBehavior = MenuFocusBehavior,
        ControllerMenuChord = ControllerMenuChord,
        ControllerChords = (ControllerChords ?? new()).Where(k => k.Value is not null).ToDictionary(k => k.Key, k => k.Value.Clone()),
        Controllers = (Controllers ?? new()).Select(c => c.Clone()).ToList(),
        ShowControllerStatusInMenus = ShowControllerStatusInMenus,
        GameSafeExecutables = new List<string>(GameSafeExecutables)
    };
}
