namespace RadialLauncher.Core.Models;

public sealed class AppSettings
{
    public const int MinOpacityPercent = 30;
    public const int MaxOpacityPercent = 100;
    public const int MinHitTargetSizePx = 48;
    public const int MinHoverDelayMs = 100;
    public const int MaxHoverDelayMs = 400;
    public const int MinUiScalePercent = 50;
    public const int MaxUiScalePercent = 250;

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
    public bool EnableSmartProfiles { get; set; }
    public Guid? ActiveProfileOverrideId { get; set; }
    public bool EnableCustomRingGeometry { get; set; }
    public int RingThicknessScalePercent { get; set; } = 100;
    public int RingGapPx { get; set; } = 5;
    public int SliceSpacingDegrees { get; set; } = 2;
    public bool UseGlassGradientStyle { get; set; }
    public bool EnableFlickToLaunch { get; set; }
    public bool EnableCustomLayoutSizing { get; set; }
    public bool EnableTrackpadScrubbing { get; set; }
    public bool EnableGamepadRumble { get; set; }
    public bool EnableSplashImage { get; set; }
    public bool EnableSplashSound { get; set; }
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
    public int ClockScalePercent { get; set; } = 100;
    public string ActiveControllerProfileKey { get; set; } = "Xbox";
    public Dictionary<string, Dictionary<string, ControllerAction>> ControllerProfiles { get; set; } = new();

    public void Normalize()
    {
        OpacityPercent = Math.Clamp(OpacityPercent, MinOpacityPercent, MaxOpacityPercent);
        BlurStrengthPercent = Math.Clamp(BlurStrengthPercent, 0, 100);
        HitTargetSizePx = Math.Max(MinHitTargetSizePx, HitTargetSizePx);
        HoverDelayMs = HoverDelayMs <= 0 ? 0 : Math.Clamp(HoverDelayMs, MinHoverDelayMs, MaxHoverDelayMs);
        AutoCloseSeconds = Math.Max(0, AutoCloseSeconds);
        UiScalePercent = Math.Clamp(UiScalePercent, MinUiScalePercent, MaxUiScalePercent);
        RingThicknessScalePercent = Math.Clamp(RingThicknessScalePercent, 70, 140);
        RingGapPx = Math.Clamp(RingGapPx, 0, 16);
        SliceSpacingDegrees = Math.Clamp(SliceSpacingDegrees, 0, 8);
        CornerAssignments ??= new Dictionary<ScreenCorner, Guid?>();
        RemovedSplashAssets ??= new List<string>();
        NavRightKey = string.IsNullOrWhiteSpace(NavRightKey) ? "Right" : NavRightKey.Trim();
        NavLeftKey = string.IsNullOrWhiteSpace(NavLeftKey) ? "Left" : NavLeftKey.Trim();
        NavDownKey = string.IsNullOrWhiteSpace(NavDownKey) ? "Down" : NavDownKey.Trim();
        NavUpKey = string.IsNullOrWhiteSpace(NavUpKey) ? "Up" : NavUpKey.Trim();
        NavConfirmKey = string.IsNullOrWhiteSpace(NavConfirmKey) ? "Enter" : NavConfirmKey.Trim();
        NavBackKey = string.IsNullOrWhiteSpace(NavBackKey) ? "Backspace" : NavBackKey.Trim();
        NavCloseKey = string.IsNullOrWhiteSpace(NavCloseKey) ? "Escape" : NavCloseKey.Trim();
        NavTabKey = string.IsNullOrWhiteSpace(NavTabKey) ? "Tab" : NavTabKey.Trim();
        ClockScalePercent = Math.Clamp(ClockScalePercent, 50, 250);
        ActiveControllerProfileKey = string.IsNullOrWhiteSpace(ActiveControllerProfileKey) ? "Xbox" : ActiveControllerProfileKey.Trim();
        ControllerProfiles ??= new Dictionary<string, Dictionary<string, ControllerAction>>(StringComparer.OrdinalIgnoreCase);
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
        ActiveProfileOverrideId = ActiveProfileOverrideId,
        EnableCustomRingGeometry = EnableCustomRingGeometry,
        RingThicknessScalePercent = RingThicknessScalePercent,
        RingGapPx = RingGapPx,
        SliceSpacingDegrees = SliceSpacingDegrees,
        UseGlassGradientStyle = UseGlassGradientStyle,
        EnableFlickToLaunch = EnableFlickToLaunch,
        EnableCustomLayoutSizing = EnableCustomLayoutSizing,
        EnableTrackpadScrubbing = EnableTrackpadScrubbing,
        EnableGamepadRumble = EnableGamepadRumble,
        EnableSplashImage = EnableSplashImage,
        EnableSplashSound = EnableSplashSound,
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
        ClockScalePercent = ClockScalePercent,
        ActiveControllerProfileKey = ActiveControllerProfileKey,
        ControllerProfiles = ControllerProfileDefaults.CloneProfiles(ControllerProfiles)
    };
}
