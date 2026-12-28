using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Resources;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Platform;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.GameLibrary;
using RadialLauncher.Infrastructure.Storage;

namespace RadialLauncher.App.ViewModels;

public sealed partial class ProfileSlot : ObservableObject
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Initials))]
    private string _name = "Profile";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTimeRangeTrigger))]
    [NotifyPropertyChangedFor(nameof(IsProcessTrigger))]
    [NotifyPropertyChangedFor(nameof(IsNoInputTrigger))]
    [NotifyPropertyChangedFor(nameof(TriggerSummary))]
    private ProfileTriggerType _trigger = ProfileTriggerType.Manual;

    [ObservableProperty]
    private string? _triggerValue;

    [ObservableProperty]
    private ThemePreference? _themeOverride;

    [ObservableProperty]
    private string? _accentColorHexOverride;

    [ObservableProperty]
    private ProfileChange _changeMenu;

    [ObservableProperty]
    private ProfileChange _changeTheme;

    [ObservableProperty]
    private MenuStyleMode? _menuStyleOverride;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Picture))]
    [NotifyPropertyChangedFor(nameof(HasPicture))]
    [NotifyPropertyChangedFor(nameof(NoPicture))]
    private string? _imagePath;

    public Avalonia.Media.Imaging.Bitmap? Picture => RadialLauncher.App.Services.ProfilePictureStore.Load(ImagePath);
    public bool HasPicture => !string.IsNullOrWhiteSpace(ImagePath) && Picture is not null;
    public bool NoPicture => !HasPicture;
    public string Initials => string.IsNullOrWhiteSpace(Name) ? "?" : Name.Trim()[..1].ToUpperInvariant();

    public ManageViewModel.ProfileChangeOption SelectedChangeMenu
    {
        get => ManageViewModel.ProfileChangeOptionsStatic.First(o => o.Value == ChangeMenu);
        set { if (value is not null && ChangeMenu != value.Value) { ChangeMenu = value.Value; OnPropertyChanged(); } }
    }

    public ManageViewModel.ProfileChangeOption SelectedChangeTheme
    {
        get => ManageViewModel.ProfileChangeOptionsStatic.First(o => o.Value == ChangeTheme);
        set { if (value is not null && ChangeTheme != value.Value) { ChangeTheme = value.Value; OnPropertyChanged(); } }
    }

    public ManageViewModel.MenuStyleOption SelectedMenuStyle
    {
        get => ManageViewModel.MenuStyleOptionsStatic.FirstOrDefault(o => o.Value == MenuStyleOverride) ?? ManageViewModel.MenuStyleOptionsStatic[0];
        set { if (value is not null && MenuStyleOverride != value.Value) { MenuStyleOverride = value.Value; OnPropertyChanged(); } }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedActivationImage))]
    private string? _activationImageName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedActivationSound))]
    private string? _activationSoundName;

    public string SelectedActivationImage
    {
        get => string.IsNullOrWhiteSpace(ActivationImageName) ? "(None)" : ActivationImageName;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) || value == "(None)" ? null : value;
            if (ActivationImageName != normalized)
            {
                ActivationImageName = normalized;
                OnPropertyChanged();
            }
        }
    }

    public string SelectedActivationSound
    {
        get => string.IsNullOrWhiteSpace(ActivationSoundName) ? "(None)" : ActivationSoundName;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) || value == "(None)" ? null : value;
            if (ActivationSoundName != normalized)
            {
                ActivationSoundName = normalized;
                OnPropertyChanged();
            }
        }
    }

    public IReadOnlyList<ManageViewModel.AccentColorPreset> ColorPresets => ManageViewModel.AccentColorPresetsStatic;

    [RelayCommand]
    private void SelectColor(string hex) => AccentColorHexOverride = hex;

    [RelayCommand]
    private void ClearColor() => AccentColorHexOverride = null;

    public ManageViewModel.ThemeOverrideOption SelectedThemeOverride
    {
        get => ManageViewModel.ProfileThemeOverrideOptionsStatic.FirstOrDefault(o => o.Value == ThemeOverride)
               ?? ManageViewModel.ProfileThemeOverrideOptionsStatic[0];
        set
        {
            if (value is not null && ThemeOverride != value.Value)
            {
                ThemeOverride = value.Value;
                OnPropertyChanged();
            }
        }
    }

    public MenuNode Root { get; set; } = new() { Id = Guid.Empty, Name = "Home", Type = MenuNodeType.Category };
    public bool IsDefault { get; init; }

    public bool IsTimeRangeTrigger => Trigger == ProfileTriggerType.TimeRange;
    public bool IsProcessTrigger => Trigger == ProfileTriggerType.ProcessRunning;
    public bool IsNoInputTrigger => Trigger is ProfileTriggerType.Manual or ProfileTriggerType.GamepadConnected or ProfileTriggerType.ExternalDisplay;

    public string TriggerSummary => Trigger switch
    {
        ProfileTriggerType.Manual => "Switch manually from the Profile dropdown",
        ProfileTriggerType.GamepadConnected => "Activates when a controller / gamepad is connected",
        ProfileTriggerType.ExternalDisplay => "Activates when 2+ monitors are connected",
        _ => string.Empty
    };

    public TimeSpan? StartTime
    {
        get => ParseRangeEndpoint(0, new TimeSpan(9, 0, 0));
        set
        {
            if (value is { } t)
            {
                var end = EndTime ?? new TimeSpan(17, 0, 0);
                TriggerValue = $"{t:hh\\:mm}-{end:hh\\:mm}";
                OnPropertyChanged();
            }
        }
    }

    public TimeSpan? EndTime
    {
        get => ParseRangeEndpoint(1, new TimeSpan(17, 0, 0));
        set
        {
            if (value is { } t)
            {
                var start = StartTime ?? new TimeSpan(9, 0, 0);
                TriggerValue = $"{start:hh\\:mm}-{t:hh\\:mm}";
                OnPropertyChanged();
            }
        }
    }

    partial void OnTriggerChanged(ProfileTriggerType value)
    {
        if (value == ProfileTriggerType.TimeRange && string.IsNullOrWhiteSpace(TriggerValue))
            TriggerValue = "09:00-17:00";
    }

    private TimeSpan ParseRangeEndpoint(int index, TimeSpan fallback)
    {
        if (!string.IsNullOrWhiteSpace(TriggerValue))
        {
            var parts = TriggerValue.Split('-', StringSplitOptions.TrimEntries);
            if (parts.Length == 2 && TimeSpan.TryParse(parts[index], out var parsed))
                return parsed;
        }
        return fallback;
    }

    public override string ToString() => IsDefault ? $"{Name} (Base)" : $"{Name} ({Trigger})";
}

public partial class ManageViewModel : ObservableObject
{
    private readonly IConfigStore _configStore;
    private readonly ICommandAvailabilityChecker _commandChecker;
    private readonly IProcessLauncher _processLauncher;
    private readonly IIconDetector _iconDetector;
    private readonly ICapabilityService _capabilities;
    private readonly IAutostartService _autostart;
    private readonly IMenuShortcutService _menuShortcutService;
    private readonly IInstalledAppsProvider _installedAppsProvider;
    private readonly IKeyboardShortcutService _keyboardShortcutService;
    private readonly IPlatformService _platform;
    private readonly MenuTreeService _treeService = new();

    private MenuConfig _loadedConfig = new();

    public ObservableCollection<MenuNodeViewModel> TopLevelNodes { get; } = new();
    public RadialMenuViewModel PreviewViewModel { get; }

    public IReadOnlyList<MenuStyleMode> MenuStyleOptions { get; } = Enum.GetValues<MenuStyleMode>();
    public IReadOnlyList<ThemePreference> ThemeOptions { get; } = Enum.GetValues<ThemePreference>();
    public IReadOnlyList<LaunchType> LaunchTypeOptions { get; } = Enum.GetValues<LaunchType>();
    public IReadOnlyList<ScreenPreference> ScreenModeOptions { get; } = Enum.GetValues<ScreenPreference>();

    public sealed record AccentColorPreset(string Name, string Hex);
    public sealed record CornerNodeOption(Guid? Id, string Label)
    {
        public override string ToString() => Label;
    }

    internal static readonly AccentColorPreset[] AccentColorPresetsStatic =
    {
        new("Amber", "#F59E0B"),
        new("Sky", "#38BDF8"),
        new("Emerald", "#10B981"),
        new("Rose", "#F43F5E"),
        new("Violet", "#8B5CF6"),
        new("Orange", "#F97316"),
        new("Teal", "#14B8A6"),
        new("Gold", "#EAB308")
    };

    public IReadOnlyList<AccentColorPreset> AccentColorPresets => AccentColorPresetsStatic;

    /// <summary>Tile colours for the Windows 8 Tiles / Carousel styles (the classic Metro palette first).</summary>
    public IReadOnlyList<AccentColorPreset> TileColorPresets { get; } =
    [
        new("Blue", "#0078D7"), new("Teal", "#008272"), new("Purple", "#68217A"), new("Orange", "#D83B01"),
        new("Green", "#107C10"), new("Magenta", "#B4009E"), new("Deep blue", "#004E8C"), new("Slate", "#4A5568"),
        new("Red", "#C50F1F"), new("Gold", "#CA8A04"), new("Pink", "#E3008C"), new("Cyan", "#0099BC"),
        new("Lime", "#7FBA00"), new("Brown", "#8E562E"), new("Charcoal", "#2D2D2D"), new("Black", "#000000")
    ];

    public sealed record LanguageOption(string Code, string DisplayName)
    {
        public override string ToString() => DisplayName;
    }

    public sealed record ThemeOverrideOption(ThemePreference? Value, string Label)
    {
        public override string ToString() => Label;
    }

    internal static readonly ThemeOverrideOption[] ProfileThemeOverrideOptionsStatic =
    {
        new(null, "Theme: Inherit Global"),
        new(ThemePreference.FollowSystem, "Theme: Follow System"),
        new(ThemePreference.Light, "Theme: Light"),
        new(ThemePreference.Dark, "Theme: Dark")
    };

    public IReadOnlyList<ThemeOverrideOption> ProfileThemeOverrideOptions => ProfileThemeOverrideOptionsStatic;

    public sealed record ProfileChangeOption(ProfileChange Value, string Label)
    {
        public override string ToString() => Label;
    }

    internal static readonly ProfileChangeOption[] ProfileChangeOptionsStatic =
    {
        new(ProfileChange.UseGeneral, "Same as the general switch above"),
        new(ProfileChange.Yes, "Yes, change it"),
        new(ProfileChange.No, "No, keep it")
    };

    public IReadOnlyList<ProfileChangeOption> ProfileChangeOptions => ProfileChangeOptionsStatic;

    public sealed record MenuStyleOption(MenuStyleMode? Value, string Label)
    {
        public override string ToString() => Label;
    }

    internal static readonly MenuStyleOption[] MenuStyleOptionsStatic =
        new[] { new MenuStyleOption(null, "Keep the menu style from Themes") }
            .Concat(Enum.GetValues<MenuStyleMode>().Where(m => m != MenuStyleMode.Auto).Select(m => new MenuStyleOption(m, RadialLauncher.App.Controls.ThemeMediaPanel.PrettyName(m)))).ToArray();

    public IReadOnlyList<MenuStyleOption> ProfileMenuStyleOptions => MenuStyleOptionsStatic;

    public IReadOnlyList<LanguageOption> LanguageOptions { get; } = new LanguageOption[]
    {
        new("auto", "System / Auto"),
        new("en", "English (en)"),
        new("fa", "فارسی — Persian (fa)"),
        new("it", "Italiano — Italian (it)"),
        new("nl", "Nederlands — Dutch (nl)")
    };

    public ObservableCollection<string> InstalledProcessSuggestions { get; } = new();

    public IReadOnlyList<ProfileTriggerType> ProfileTriggerOptions { get; } = Enum.GetValues<ProfileTriggerType>();

    public ObservableCollection<ProfileSlot> EditingProfiles { get; } = new();
    public IReadOnlyList<TileSize> TileSizeOptions { get; } = Enum.GetValues<TileSize>();
    public IReadOnlyList<int> RingCapacityOptions { get; } = new[] { 6, 8, 10, 12 };

    public ObservableCollection<ProfileSlot> SmartProfilesOnly { get; } = new();

    public ObservableCollection<CornerNodeOption> CornerNodeOptions { get; } = new();
    public ObservableCollection<string> AvailableScreens { get; } = new();

    public sealed record BuiltInIconOption(string Key, string Label, string PathData);

    public IReadOnlyList<BuiltInIconOption> BuiltInCategoryIcons { get; } =
        BuiltInIcons.Catalog.Select(c => new BuiltInIconOption(c.Key, c.Label, c.PathData)).ToArray();

    public ObservableCollection<BuiltInIconOption> FilteredBuiltInIcons { get; } = new(
        BuiltInIcons.Catalog.Select(c => new BuiltInIconOption(c.Key, c.Label, c.PathData)));

    [ObservableProperty]
    private string _iconFilterText = string.Empty;

    partial void OnIconFilterTextChanged(string value)
    {
        FilteredBuiltInIcons.Clear();
        var q = value?.Trim() ?? string.Empty;
        foreach (var icon in BuiltInCategoryIcons)
        {
            if (string.IsNullOrEmpty(q) ||
                icon.Label.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                icon.Key.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredBuiltInIcons.Add(icon);
            }
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyPropertyChangedFor(nameof(IsSelectedApp))]
    [NotifyPropertyChangedFor(nameof(IsSelectedRegularApp))]
    [NotifyPropertyChangedFor(nameof(IsSelectedShortcut))]
    [NotifyPropertyChangedFor(nameof(IsSelectedCategory))]
    [NotifyPropertyChangedFor(nameof(IsSelectedIconPickerVisible))]
    [NotifyPropertyChangedFor(nameof(IsSelectedSystemPlaceholder))]
    [NotifyPropertyChangedFor(nameof(HasEditableSelection))]
    private MenuNodeViewModel? _selectedNode;

    // Settings properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EffectivePreviewStyle))]
    [NotifyPropertyChangedFor(nameof(IsClassicPreview))]
    [NotifyPropertyChangedFor(nameof(IsRadialPreview))]
    [NotifyPropertyChangedFor(nameof(IsTilePreview))]
    [NotifyPropertyChangedFor(nameof(IsSpotlightPreview))]
    [NotifyPropertyChangedFor(nameof(IsDockPreview))]
    [NotifyPropertyChangedFor(nameof(LivePreviewHint))]
    private MenuStyleMode _menuStyle = MenuStyleMode.Auto;

    [ObservableProperty]
    private ThemePreference _theme = ThemePreference.FollowSystem;

    [ObservableProperty]
    private int _opacityPercent = 92;

    [ObservableProperty]
    private int _blurStrengthPercent;

    [ObservableProperty]
    private bool _startWithSystem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSpecificScreenSelected))]
    private ScreenPreference _screenMode = ScreenPreference.PointerScreen;

    [ObservableProperty]
    private string? _preferredScreenName;

    [ObservableProperty]
    private int _hitTargetSizePx = 52;

    [ObservableProperty]
    private int _hoverDelayMs = 180;

    [ObservableProperty]
    private bool _dwellToClick;

    [ObservableProperty]
    private bool _enableGamepad;
    [ObservableProperty]
    private bool _openMenuWithController = true;
    [ObservableProperty]
    private bool _enableTriggerWizard = true;

    [ObservableProperty]
    private bool _reduceAnimation;

    [ObservableProperty]
    private bool _showPowerMenu;

    [ObservableProperty]
    private int _autoCloseSeconds;

    [ObservableProperty]
    private bool _enableSoundFeedback;

    [ObservableProperty]
    private bool _snapCursorToCenter;

    [ObservableProperty]
    private int _uiScalePercent = 100;

    [ObservableProperty]
    private bool _showRecentMenu;

    [ObservableProperty]
    private bool _showMediaControls;

    [ObservableProperty]
    private bool _showRunningApps;

    [ObservableProperty]
    private bool _showTimerMenu;

    [ObservableProperty]
    private bool _showFocusMenu;

    [ObservableProperty]
    private bool _showDeviceSwitcherMenu;

    [ObservableProperty]
    private string? _accentColorHex;

    [ObservableProperty]
    private bool _showCornerDocks;

    [ObservableProperty]
    private CornerNodeOption? _topLeftNode;

    [ObservableProperty]
    private CornerNodeOption? _topRightNode;

    [ObservableProperty]
    private CornerNodeOption? _bottomLeftNode;

    [ObservableProperty]
    private CornerNodeOption? _bottomRightNode;

    [ObservableProperty]
    private bool _runInBackground = true;

    [ObservableProperty]
    private string? _openMenuShortcut = "Ctrl+Alt+R";

    [ObservableProperty]
    private LanguageOption? _selectedLanguage;

    [ObservableProperty]
    private bool _enableSmartProfiles;

    [ObservableProperty]
    private bool _enableCustomRingGeometry;

    [ObservableProperty]
    private int _ringThicknessScalePercent = 100;

    [ObservableProperty]
    private int _ringGapPx = 5;

    [ObservableProperty]
    private int _sliceSpacingDegrees = 2;

    [ObservableProperty]
    private bool _useGlassGradientStyle;

    [ObservableProperty]
    private bool _shrinkDeepRings;

    // ── Per-screen UI scale ──
    [ObservableProperty]
    private bool _saveScalePerScreen;

    [ObservableProperty]
    private string? _scaleEditScreen;

    [ObservableProperty]
    private int _screenScalePercent = 100;

    private Dictionary<string, int> _uiScaleByScreen = new();
    private bool _suppressScreenScaleWrite;

    [ObservableProperty]
    private MenuStyleMode _scaleEditStyle = MenuStyleMode.Radial;

    public IReadOnlyList<MenuStyleMode> ScaleStyleOptions { get; } =
        [MenuStyleMode.Radial, MenuStyleMode.Classic, MenuStyleMode.Windows8Tiles, MenuStyleMode.Spotlight, MenuStyleMode.DockBar, MenuStyleMode.Carousel];

    private string? ScaleEditKey => ScaleEditScreen is null ? null : AppSettings.ScaleKey(ScaleEditScreen, ScaleEditStyle);

    public bool HasScreenScale => ScaleEditKey is { } k && _uiScaleByScreen.ContainsKey(k);

    private void ReloadScreenScaleSlider()
    {
        _suppressScreenScaleWrite = true;
        ScreenScalePercent = ScaleEditKey is { } k && _uiScaleByScreen.TryGetValue(k, out var v) ? v : UiScalePercent;
        _suppressScreenScaleWrite = false;
        OnPropertyChanged(nameof(HasScreenScale));
    }

    partial void OnScaleEditStyleChanged(MenuStyleMode value) => ReloadScreenScaleSlider();

    partial void OnSaveScalePerScreenChanged(bool value)
    {
        if (value && ScaleEditScreen is null && AvailableScreens.Count > 0)
            ScaleEditScreen = AvailableScreens[0];
        MarkDirty();
    }

    partial void OnScaleEditScreenChanged(string? value)
    {
        ReloadScreenScaleSlider();
    }

    partial void OnScreenScalePercentChanged(int value)
    {
        if (_suppressScreenScaleWrite || ScaleEditKey is not { } key)
            return;
        _uiScaleByScreen[key] = value;
        OnPropertyChanged(nameof(HasScreenScale));
        MarkDirty();
    }

    [RelayCommand]
    private void ClearScreenScale()
    {
        if (ScaleEditKey is not { } key || !_uiScaleByScreen.Remove(key))
            return;
        ReloadScreenScaleSlider();
        MarkDirty();
    }

    [ObservableProperty]
    private int _radialIconScalePercent;

    [ObservableProperty]
    private bool _radialLabelsOnHoverOnly;

    [ObservableProperty]
    private bool _tileOpenFoldersInNewPage;

    [ObservableProperty]
    private int _tileScalePercent;

    [ObservableProperty]
    private int _classicCardWidthPx;

    [ObservableProperty]
    private bool _classicSearchSubfolders;

    [ObservableProperty]
    private int _spotlightMaxResults;

    [ObservableProperty]
    private bool _spotlightShowPath;

    [ObservableProperty]
    private bool _dockAtTop;

    [ObservableProperty]
    private int _dockIconSizePx;

    [ObservableProperty]
    private int _cornerDockSizePx;

    [ObservableProperty]
    private bool _radialShowCenterTitle;

    [ObservableProperty]
    private int _radialHoverEmphasisPercent;

    [ObservableProperty]
    private bool _radialShowShortcutPills;

    [ObservableProperty]
    private int _classicCardHeightPx;

    [ObservableProperty]
    private bool _classicShowFolderBadge;

    [ObservableProperty]
    private bool _classicShowShortcutBadges;

    [ObservableProperty]
    private bool _tileRandomColors;

    [ObservableProperty]
    private bool _tileShowItemCount;

    [ObservableProperty]
    private int _tileSpacingPx;

    [ObservableProperty]
    private int _spotlightWidthPx;

    [ObservableProperty]
    private bool _spotlightShowBadges;

    [ObservableProperty]
    private bool _spotlightSearchAllFolders;

    [ObservableProperty]
    private bool _dockShowHints;

    [ObservableProperty]
    private int _dockSpacingPx;

    [ObservableProperty]
    private bool _dockShowUtilityButtons;

    [ObservableProperty]
    private int _cornerDockOpacityPercent;

    [ObservableProperty]
    private int _cornerDockHoverGrowPx;

    [ObservableProperty]
    private bool _cornerDockShowLabel;

    [ObservableProperty]
    private int _radialHubSizePercent;

    [ObservableProperty]
    private int _radialBorderWidthPercent;

    [ObservableProperty]
    private bool _classicShowBreadcrumbs;

    [ObservableProperty]
    private int _classicCardCornerRadiusPx;

    [ObservableProperty]
    private int _classicLabelFontSize;

    [ObservableProperty]
    private int _tileCornerRadiusPx;

    [ObservableProperty]
    private bool _tileShowShortcutKeys;

    [ObservableProperty]
    private int _tileLabelFontSize;

    [ObservableProperty]
    private int _spotlightSearchFontSize;

    [ObservableProperty]
    private int _spotlightResultFontSize;

    [ObservableProperty]
    private bool _spotlightUpperPosition;

    [ObservableProperty]
    private int _dockCornerRadiusPx;

    [ObservableProperty]
    private int _dockEdgeMarginPx;

    [ObservableProperty]
    private int _cornerDockBorderPercent;

    [ObservableProperty]
    private int _cornerDockIconSizePx;

    [ObservableProperty]
    private int _radialSliceOpacityPercent;

    [ObservableProperty]
    private int _radialLabelFontScalePercent;

    [ObservableProperty]
    private bool _radialShowPagination;

    [ObservableProperty]
    private int _radialLabelMaxChars;

    [ObservableProperty]
    private int _classicCardSpacingPx;

    [ObservableProperty]
    private int _classicIconSizePx;

    [ObservableProperty]
    private bool _classicShowSearchBox;

    [ObservableProperty]
    private int _classicLabelMaxLines;

    [ObservableProperty]
    private int _tileIconSizePx;

    [ObservableProperty]
    private bool _tileShowSearchBox;

    [ObservableProperty]
    private bool _tileShowTitle;

    [ObservableProperty]
    private int _tileBrightnessPercent;

    [ObservableProperty]
    private int _spotlightRowPaddingPx;

    [ObservableProperty]
    private int _spotlightIconSizePx;

    [ObservableProperty]
    private bool _spotlightShowHints;

    [ObservableProperty]
    private int _spotlightCornerRadiusPx;

    [ObservableProperty]
    private bool _spotlightShowUtilityButtons;

    [ObservableProperty]
    private bool _dockShowTooltips;

    [ObservableProperty]
    private int _dockPaddingPx;

    [ObservableProperty]
    private int _dockBorderWidthPercent;

    [ObservableProperty]
    private bool _dockShowSeparator;

    [ObservableProperty]
    private int _cornerDockOffsetPx;

    [ObservableProperty]
    private int _cornerDockLabelMaxChars;

    [ObservableProperty]
    private bool _cornerDockHideUntilHover;

    [ObservableProperty]
    private bool _radialIconTintOnHover;

    [ObservableProperty]
    private int _radialLabelBackingPercent;

    [ObservableProperty]
    private int _classicHeaderCornerRadiusPx;

    [ObservableProperty]
    private bool _classicShowHeaderButtons;

    [ObservableProperty]
    private int _classicCardBorderWidthPx;

    [ObservableProperty]
    private int _tileHeaderFontSize;

    [ObservableProperty]
    private bool _tileShowHeaderButtons;

    [ObservableProperty]
    private int _spotlightMaxListHeightPx;

    [ObservableProperty]
    private int _spotlightBorderWidthPx;

    [ObservableProperty]
    private bool _spotlightShowSearchIcon;

    [ObservableProperty]
    private int _spotlightPaddingPx;

    [ObservableProperty]
    private int _dockItemCornerRadiusPx;

    [ObservableProperty]
    private int _dockUtilitySizePx;

    [ObservableProperty]
    private bool _cornerDockShowBorder;

    [ObservableProperty]
    private string? _cornerDockFillColorHex;

    [ObservableProperty]
    private bool _rememberLastFolder;

    [ObservableProperty]
    private bool _showLaunchToast;

    [ObservableProperty]
    private bool _useNativeNotifications;

    [ObservableProperty]
    private bool _blockMenuInFullscreen;

    [ObservableProperty]
    private bool _closeOnFocusLoss;

    [ObservableProperty]
    private string? _backgroundColorHex;

    [ObservableProperty]
    private int _carouselCardWidthPx;

    [ObservableProperty]
    private int _carouselCardHeightPx;

    [ObservableProperty]
    private int _carouselVisibleCards;

    [ObservableProperty]
    private int _carouselCenterScalePercent;

    [ObservableProperty]
    private int _carouselSpacingPx;

    [ObservableProperty]
    private int _carouselCardCornerRadiusPx;

    [ObservableProperty]
    private int _carouselSideOpacityPercent;

    [ObservableProperty]
    private int _carouselAnimationMs;

    [ObservableProperty]
    private int _carouselVerticalPositionPercent;

    [ObservableProperty]
    private bool _carouselShowLabels;

    [ObservableProperty]
    private bool _carouselUseTileColors;

    [ObservableProperty]
    private bool _carouselShowItemCount;

    [ObservableProperty]
    private int _radialHubBorderWidthPercent;

    [ObservableProperty]
    private int _radialHubOpacityPercent;

    [ObservableProperty]
    private int _classicContentMarginPx;

    [ObservableProperty]
    private int _tileContentMarginPx;

    [ObservableProperty]
    private string? _spotlightPlaceholderText;

    [ObservableProperty]
    private bool _spotlightAutoSelectFirst;

    [ObservableProperty]
    private bool _dockShowScrollbar;

    [ObservableProperty]
    private int _carouselFocusBorderPx;

    [ObservableProperty]
    private bool _carouselWrapAround;

    [ObservableProperty]
    private bool _carouselShowPosition;

    [ObservableProperty]
    private int _toastDurationSeconds;

    [ObservableProperty]
    private ScreenCorner _toastPosition;

    [ObservableProperty]
    private int _toastWidthPx;

    [ObservableProperty]
    private bool _confirmBeforeQuit;

    [ObservableProperty]
    private int _menuOpenDelayMs;

    [ObservableProperty]
    private int _cornerDockFontSize;

    [ObservableProperty]
    private bool _enableFlickToLaunch;

    [ObservableProperty]
    private bool _enableCustomLayoutSizing;

    [ObservableProperty]
    private bool _enableTrackpadScrubbing;

    [ObservableProperty]
    private bool _enableGamepadRumble;

    [ObservableProperty]
    private bool _enableSplashImage;

    [ObservableProperty]
    private bool _enableSplashSound;

    [ObservableProperty]
    private bool _enableSplashAnimation;

    [ObservableProperty]
    private bool _enableSplashVideo;

    [ObservableProperty]
    private string _splashVideoPath = string.Empty;

    [ObservableProperty]
    private bool _showLoadingScreen = true;

    [ObservableProperty]
    private int _loadingScreenSeconds = 15;

    [ObservableProperty]
    private bool _enableMenuBackgroundSound;

    [ObservableProperty]
    private string _menuBackgroundSoundPath = string.Empty;

    public ObservableCollection<string> BackgroundSoundOptions { get; } = new();
    partial void OnEnableMenuBackgroundSoundChanged(bool value) => MarkDirty();
    partial void OnMenuBackgroundSoundPathChanged(string value) { MarkDirty(); OnPropertyChanged(nameof(MenuBackgroundSoundLabel)); }
    public string MenuBackgroundSoundLabel => string.IsNullOrWhiteSpace(MenuBackgroundSoundPath) ? "No sound chosen" : Path.GetFileName(MenuBackgroundSoundPath);

    public IReadOnlyList<SplashAnimationInfo> LoadingScreenChoices => SplashAnimations.LoadingChoices;

    [ObservableProperty]
    private SplashAnimationInfo _selectedLoadingScreen = SplashAnimations.LoadingChoices[0];

    partial void OnSelectedLoadingScreenChanged(SplashAnimationInfo value) => MarkDirty();

    public ObservableCollection<string> SplashVideoOptions { get; } = new();

    public void RefreshSplashVideos()
    {
        SplashVideoOptions.Clear();
        foreach (var f in SplashAssetsService.GetVideos(_platform))
            SplashVideoOptions.Add(f);
        BackgroundSoundOptions.Clear();
        foreach (var f in SplashAssetsService.GetUserSounds(_platform))
            BackgroundSoundOptions.Add(f);
    }

    partial void OnEnableSplashVideoChanged(bool value) => MarkDirty();
    partial void OnSplashVideoPathChanged(string value) { MarkDirty(); OnPropertyChanged(nameof(SplashVideoLabel)); }
    partial void OnShowLoadingScreenChanged(bool value) => MarkDirty();
    partial void OnLoadingScreenSecondsChanged(int value) => MarkDirty();
    public string SplashVideoLabel => string.IsNullOrWhiteSpace(SplashVideoPath) ? "No video chosen" : Path.GetFileName(SplashVideoPath);

    /// <summary>Save the order of icons / folders once per theme instead of one order for all themes.</summary>
    [ObservableProperty]
    private bool _menuOrderPerTheme;

    private Dictionary<string, List<string>> _hiddenByStyle = new();
    private Dictionary<string, List<string>> _builtInItemOrder = new();
    public Dictionary<string, ThemeMediaSettings> ThemeMedia { get; private set; } = new();
    public Dictionary<string, ControllerChordSettings> ControllerChords { get; private set; } = new();
    /// <summary>The controller shortcuts being edited (double press / hold of a button runs an action).</summary>
    public List<ControllerShortcut> ControllerShortcutList { get; private set; } = new();
    public void MarkControllerShortcutsChanged() => MarkDirty();
    public List<ControllerIdentity> Controllers { get; private set; } = new();
    public bool ShowControllerStatusInMenus { get; set; } = true;
    public void MarkControllersChanged() => MarkDirty();
    /// <summary>The context-aware profile chosen by hand from the Profile menu (kept when Settings saves).</summary>
    private Guid? _activeProfileOverrideId;
    public void MarkControllerChordsChanged() => MarkDirty();
    public void MarkThemeMediaChanged() => MarkDirty();

    /// <summary>One row per built-in category in the Menu editor: show it at all, and show it in the selected theme.</summary>
    public ObservableCollection<SystemCategoryToggle> SystemCategoryToggles { get; } = new();

    public string SelectedThemeName => MenuStyle == MenuStyleMode.Auto ? "Auto" : (ConsoleStyles.IsConsole(MenuStyle) ? ConsoleStyles.DisplayName(MenuStyle) : MenuStyle.ToString());

    public bool IsHiddenInTheme(string key) =>
        _hiddenByStyle.TryGetValue(MenuStyle.ToString(), out var list) && list.Contains(key);

    public void SetHiddenInTheme(string key, bool hidden)
    {
        var style = MenuStyle.ToString();
        if (!_hiddenByStyle.TryGetValue(style, out var list))
            _hiddenByStyle[style] = list = new List<string>();
        if (hidden && !list.Contains(key))
            list.Add(key);
        else if (!hidden)
            list.Remove(key);
        MarkDirty();
        RefreshValidationAndPreview();
    }

    public void SetSystemCategoryGlobally(string key, bool value)
    {
        SetSystemCategoryEnabled(key, value);
    }

    private void RebuildSystemToggles()
    {
        SystemCategoryToggles.Clear();
        foreach (var entry in SystemCategoryCatalog.All)
            SystemCategoryToggles.Add(new SystemCategoryToggle(this, entry.Key, entry.Name, IsSystemCategoryEnabled(entry.Key), !IsHiddenInTheme(entry.Key)));
        // the date and time badge is not a folder, but it is switched on and per theme just like one
        SystemCategoryToggles.Add(new SystemCategoryToggle(this, "clock", "Date & time", ShowDateAndTime, !IsHiddenInTheme("clock")));
        OnPropertyChanged(nameof(SelectedThemeName));
    }

    private Dictionary<string, List<string>> _globalOrders = new();
    private Dictionary<string, Dictionary<string, List<string>>> _styleOrders = new();
    private string? _orderScopeKey;
    private bool _keepOrderOnReload;

    [ObservableProperty]
    private SplashAnimationInfo _selectedSplashAnimation = SplashAnimations.LoadingChoices[0];

    /// <summary>"Theme" first (the default), then every animation.</summary>
    public IReadOnlyList<SplashAnimationInfo> SplashAnimationItems => SplashAnimations.LoadingChoices;

    [ObservableProperty]
    private string _navRightKey = "Right";

    [ObservableProperty]
    private string _navLeftKey = "Left";

    [ObservableProperty]
    private string _navDownKey = "Down";

    [ObservableProperty]
    private string _navUpKey = "Up";

    [ObservableProperty]
    private string _navConfirmKey = "Enter";

    [ObservableProperty]
    private string _navBackKey = "Backspace";

    [ObservableProperty]
    private string _navCloseKey = "Escape";

    [ObservableProperty]
    private string _navTabKey = "Tab";

    [ObservableProperty]
    private bool _showDateAndTime;

    [ObservableProperty]
    private int _clockScalePercent = 100;

    [ObservableProperty]
    private string _activeControllerProfileKey = "Xbox";

    // Fonts per language
    [ObservableProperty] private string _englishFontFamily = "Inter";
    [ObservableProperty] private string _persianFontFamily = "Vazirmatn";
    public ObservableCollection<string> EnglishFontOptions { get; } = BuildEnglishFontOptions();

    private static ObservableCollection<string> BuildEnglishFontOptions()
    {
        string[] curated =
        [
            "Inter", "Segoe UI", "Segoe UI Variable", "SF Pro Text", "SF Pro Display", "Helvetica Neue", "Avenir Next",
            "Noto Sans", "Roboto", "Open Sans", "Lato", "Montserrat", "Poppins", "Source Sans 3", "Fira Sans", "Ubuntu",
            "Cantarell", "IBM Plex Sans", "Calibri", "Verdana", "Tahoma", "Trebuchet MS", "Arial", "Georgia",
            "Times New Roman", "Courier New", "Comic Sans MS", "JetBrains Mono", "Fira Code", "Cascadia Code", "Consolas", "Menlo", "Monaco"
        ];

        var all = new List<string>(curated);
        try
        {
            var installed = Avalonia.Media.FontManager.Current.SystemFonts
                .Select(f => f.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n) && !n.StartsWith('.') && !n.StartsWith('@'))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase);
            foreach (var name in installed)
                if (!all.Contains(name, StringComparer.OrdinalIgnoreCase))
                    all.Add(name);
        }
        catch
        {
            // Font enumeration is best-effort; the curated list is still usable.
        }

        return new ObservableCollection<string>(all);
    }
    public ObservableCollection<string> PersianFontOptions { get; } = BuildPersianFontOptions();

    private static ObservableCollection<string> BuildPersianFontOptions()
    {
        // Vazirmatn ships with the app; the rest are common Arabic-script fonts plus everything installed.
        var all = new List<string>
        {
            "Vazirmatn", "Tahoma", "Segoe UI", "Geeza Pro", "Noto Naskh Arabic", "Noto Sans Arabic", "Noto Kufi Arabic",
            "IRANSans", "Sahel", "Shabnam", "Samim", "Arial", "Times New Roman", "Al Bayan", "Damascus", "Baghdad", "Dubai"
        };
        try
        {
            foreach (var name in Avalonia.Media.FontManager.Current.SystemFonts
                         .Select(f => f.Name)
                         .Where(n => !string.IsNullOrWhiteSpace(n) && !n.StartsWith('.') && !n.StartsWith('@'))
                         .Distinct(StringComparer.OrdinalIgnoreCase)
                         .OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                if (!all.Contains(name, StringComparer.OrdinalIgnoreCase))
                    all.Add(name);
            }
        }
        catch
        {
            // Best-effort font enumeration.
        }

        return new ObservableCollection<string>(all);
    }

    // Task 2: Menu Display
    [ObservableProperty] private bool _alwaysOnTop = true;
    [ObservableProperty] private ActivationFallbackMode _activationFallback = ActivationFallbackMode.Notification;
    [ObservableProperty] private bool _warnOnFullscreenGame = true;
    public IReadOnlyList<ActivationFallbackMode> ActivationFallbackOptions { get; } = Enum.GetValues<ActivationFallbackMode>();

    // Task 3: Gamepad Mouse + OSK
    [ObservableProperty] private bool _enableGamepadMouse;
    [ObservableProperty] private string _gamepadMouseToggleChord = "Back+Start";
    [ObservableProperty] private GamepadStickChoice _gamepadMouseStick = GamepadStickChoice.Left;
    [ObservableProperty] private double _gamepadMouseSensitivity = 12.0;
    [ObservableProperty] private double _gamepadMouseDeadZone = 0.20;
    [ObservableProperty] private double _gamepadMouseAcceleration = 1.5;
    [ObservableProperty] private int _gamepadMouseScrollSpeed = 3;
    [ObservableProperty] private bool _gamepadMouseInvertY;
    [ObservableProperty] private bool _gamepadMouseDpadArrows = true;
    [ObservableProperty] private bool _gamepadMouseAlwaysOn;
    [ObservableProperty] private bool _showProtonDbBadges = true;
    [ObservableProperty] private bool _enableTouchpadMouse;
    [ObservableProperty] private double _touchpadMouseSensitivity = 1.0;
    [ObservableProperty] private bool _touchpadTapToClick = true;
    [ObservableProperty] private bool _touchpadTwoFingerRightClick = true;
    [ObservableProperty] private bool _touchpadPressRightSide = true;
    [ObservableProperty] private string _gamepadMouseExceptPrograms = "steam, steamwebhelper";
    [ObservableProperty] private string _oskLayout = "EN";
    public IReadOnlyList<GamepadStickChoice> GamepadMouseStickOptions { get; } = Enum.GetValues<GamepadStickChoice>();
    public IReadOnlyList<string> OskLayoutOptions { get; } = ["EN", "NL", "IT", "FA"];
    // Virtual keyboard chord: two buttons held together (like Steam's PS + X). Names follow the controller profile (Share / Create / Back ...).
    // Both None = the keyboard only opens from gamepad mouse mode.
    private bool _syncingOskChord;
    public string OskToggleChord { get; private set; } = string.Empty;
    [ObservableProperty] private string _oskChordButton1 = ControllerButtonLabels.NoneLabel;
    [ObservableProperty] private string _oskChordButton2 = ControllerButtonLabels.NoneLabel;
    partial void OnOskChordButton1Changed(string value) => ApplyOskChordPickers();
    partial void OnOskChordButton2Changed(string value) => ApplyOskChordPickers();

    private void ApplyOskChordPickers()
    {
        if (_syncingOskChord)
            return;
        var first = ControllerButtonLabels.KeyFor(OskChordButton1, ActiveControllerProfileKey);
        var second = ControllerButtonLabels.KeyFor(OskChordButton2, ActiveControllerProfileKey);
        OskToggleChord = ControllerButtonLabels.JoinChord(first, second);
        MarkDirty();
    }

    private void RefreshOskChordPickers()
    {
        _syncingOskChord = true;
        try
        {
            var (first, second) = ControllerButtonLabels.SplitChord(OskToggleChord);
            OskChordButton1 = ControllerButtonLabels.LabelOfKey(first, ActiveControllerProfileKey);
            OskChordButton2 = ControllerButtonLabels.LabelOfKey(second, ActiveControllerProfileKey);
        }
        finally
        {
            _syncingOskChord = false;
        }
    }

    // Task 4: Accessibility
    [ObservableProperty] private bool _highContrastTheme;
    [ObservableProperty] private ColorBlindAccentPreset _colorBlindAccent = ColorBlindAccentPreset.None;
    [ObservableProperty] private int _fontScalePercent = 100;
    [ObservableProperty] private int _soundVolumePercent = 70;
    [ObservableProperty] private bool _enableNarration;
    public IReadOnlyList<ColorBlindAccentPreset> ColorBlindAccentOptions { get; } = Enum.GetValues<ColorBlindAccentPreset>();
    public bool IsNarrationAvailable => _narration?.IsAvailable ?? false;
    public string NarrationAvailabilityReason => _narration?.AvailabilityReason ?? "TTS service unavailable.";

    // Task 5: Updates & Diagnostics
    [ObservableProperty] private bool _checkUpdatesOnStartup = true;
    [ObservableProperty] private string _updateCheckUrl = AppSettings.DefaultUpdateCheckUrl;
    [ObservableProperty] private DiagnosticLogLevel _logLevel = DiagnosticLogLevel.Info;
    [ObservableProperty] private string _updateStatusText = "Not checked yet.";
    [ObservableProperty] private string? _updateReleaseUrl;
    public IReadOnlyList<DiagnosticLogLevel> LogLevelOptions { get; } = Enum.GetValues<DiagnosticLogLevel>();
    public string LogDirectory => _crashLog?.LogDirectory ?? string.Empty;

    // Developer Publish
    [ObservableProperty] private bool _devModeEnabled;
    [ObservableProperty] private string _publishOs = OperatingSystem.IsWindows() ? "win" : (OperatingSystem.IsMacOS() ? "osx" : "linux");
    [ObservableProperty] private string _publishCpu = "x64";
    [ObservableProperty] private string _publishOutputFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "RadialLauncher-Publish");
    [ObservableProperty] private bool _publishSelfContained = true;
    [ObservableProperty] private string _confirmationImageAsset = "(None)";
    [ObservableProperty] private string _confirmationSoundAsset = "(None)";
    [ObservableProperty] private bool _showInTaskbar = true;
    [ObservableProperty] private bool _showInStatusBar = true;
    [ObservableProperty] private string _devLogsText = string.Empty;
    public bool IsDevLaunch => Program.IsDevLaunch;
    public bool IsDevLogsVisible => Program.IsDevLaunch || DevModeEnabled;
    /// <summary>True only when the app was started with --dev (the red developer buttons in Diagnostics use this).</summary>
    public bool IsDevCommandLaunch => Program.IsDevLaunch;
    public IReadOnlyList<string> PublishOsOptions { get; } = ["win", "linux", "osx"];
    public IReadOnlyList<string> PublishCpuOptions { get; } = ["x64", "arm64"];

    // Task 1: Permissions
    public ObservableCollection<PermissionItem> PermissionItems { get; } = new();

    public sealed record CustomControllerOption(string Key, string DisplayName)
    {
        public override string ToString() => DisplayName;
    }

    public IReadOnlyList<CustomControllerOption> CustomControllerOptions { get; } =
        ControllerProfileDefaults.CustomControllerOptions
            .Select(o => new CustomControllerOption(o.Key, o.DisplayName))
            .ToArray();

    public Dictionary<string, Dictionary<string, ControllerAction>> ControllerProfiles { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, ControllerAction> GetControllerMappings(string key)
    {
        if (ControllerProfiles.TryGetValue(key, out var existing))
            return new Dictionary<string, ControllerAction>(existing, StringComparer.OrdinalIgnoreCase);

        return ControllerProfileDefaults.CreateDefaultMappings();
    }

    public void UpdateControllerMappings(string key, Dictionary<string, ControllerAction> mappings, bool markDirty = true)
    {
        ControllerProfiles[key] = new Dictionary<string, ControllerAction>(mappings, StringComparer.OrdinalIgnoreCase);
        ActiveControllerProfileKey = key;
        if (markDirty)
            MarkDirty();
    }

    public List<string> RemovedSplashAssets { get; } = new();
    public ObservableCollection<string> ProfileImageAssetOptions { get; } = new() { "(None)" };
    public ObservableCollection<string> ProfileSoundAssetOptions { get; } = new() { "(None)" };
    public IPlatformService PlatformService => _platform;

    public void NotifySplashAssetsModified()
    {
        RefreshProfileAssetOptions();
        MarkDirty();
    }

    // While option lists are rebuilt a ComboBox briefly reports "no selection", which would overwrite the saved value.
    private bool _rebuildingOptions;

    public void RefreshProfileAssetOptions()
    {
        var keepImage = ConfirmationImageAsset;
        var keepSound = ConfirmationSoundAsset;
        _rebuildingOptions = true;
        try
        {
            ProfileImageAssetOptions.Clear();
            ProfileImageAssetOptions.Add("(None)");
            foreach (var img in SplashAssetsService.GetAssets(isImage: true, RemovedSplashAssets, _platform))
                ProfileImageAssetOptions.Add(img.Name);
            if (!string.IsNullOrWhiteSpace(keepImage) && !ProfileImageAssetOptions.Contains(keepImage))
                ProfileImageAssetOptions.Add(keepImage);

            ProfileSoundAssetOptions.Clear();
            ProfileSoundAssetOptions.Add("(None)");
            foreach (var snd in SplashAssetsService.GetAssets(isImage: false, RemovedSplashAssets, _platform))
                ProfileSoundAssetOptions.Add(snd.Name);
            if (!string.IsNullOrWhiteSpace(keepSound) && !ProfileSoundAssetOptions.Contains(keepSound))
                ProfileSoundAssetOptions.Add(keepSound);

            ConfirmationImageAsset = string.IsNullOrWhiteSpace(keepImage) ? "(None)" : keepImage;
            ConfirmationSoundAsset = string.IsNullOrWhiteSpace(keepSound) ? "(None)" : keepSound;
        }
        finally
        {
            _rebuildingOptions = false;
        }
    }

    [ObservableProperty]
    private ProfileSlot? _activeEditingProfile;

    public string MenuEditorTabTitle => AppStrings.MenuEditorTab;
    public string SettingsTabTitle => AppStrings.SettingsTab;
    public string SaveChangesLabel => AppStrings.SaveChanges;
    public string CancelLabel => AppStrings.Cancel;
    public string HelpLabel => AppStrings.Help;
    public string LivePreviewTitle => AppStrings.LivePreviewTitle;
    public string SmartProfilesTitle => AppStrings.SmartProfilesTitle;

    public string ShowCommandPreview => $"\"{Environment.ProcessPath ?? "RadialLauncher"}\" --show";

    [ObservableProperty]
    private bool _hasUnsavedChanges;

    [ObservableProperty]
    private string? _nameError;

    [ObservableProperty]
    private string? _commandError;

    [ObservableProperty]
    private string? _shortcutError;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _isStatusError;

    public bool HasSelection => SelectedNode is not null;
    public bool IsSelectedSystemPlaceholder => SelectedNode?.IsSystemPlaceholder == true;
    public bool HasEditableSelection => SelectedNode is { IsSystemPlaceholder: false };
    public bool IsSelectedApp => SelectedNode?.IsApp == true;
    public bool IsSelectedRegularApp => SelectedNode?.IsRegularApp == true;
    public bool IsSelectedShortcut => SelectedNode?.IsShortcut == true;
    public bool IsSelectedCategory => SelectedNode?.IsCategory == true;
    public bool IsSelectedIconPickerVisible => HasSelection;
    public bool IsBlurSupported => _capabilities.IsBlurSupported();
    public ICapabilityService Capabilities => _capabilities;
    public bool IsCursorSnapSupported => !_platform.IsLinux;
    public IReadOnlyList<ScreenCorner> ToastCornerOptions { get; } = Enum.GetValues<ScreenCorner>();
    public bool IsMacHost => _platform.IsMacOS;
    public bool IsWindowsHost => _platform.IsWindows;
    public bool IsLinuxHost => _platform.IsLinux;
    public bool SupportsNativeNotifications => !_platform.IsWindows;
    public bool IsRunningInFlatpak => _platform.IsRunningInFlatpak;
    public bool IsSpecificScreenSelected => ScreenMode == ScreenPreference.SpecificScreen;
    public MenuStyleMode EffectivePreviewStyle => _capabilities.ResolveEffectiveStyle(MenuStyle);
    public bool IsClassicPreview => EffectivePreviewStyle == MenuStyleMode.Classic;
    public bool IsRadialPreview => EffectivePreviewStyle == MenuStyleMode.Radial;
    public bool IsTilePreview => EffectivePreviewStyle == MenuStyleMode.Windows8Tiles;
    public bool IsSpotlightPreview => EffectivePreviewStyle == MenuStyleMode.Spotlight;
    public bool IsDockPreview => EffectivePreviewStyle == MenuStyleMode.DockBar;

    public string LivePreviewHint => EffectivePreviewStyle switch
    {
        MenuStyleMode.Windows8Tiles => "Windows 8 Tile preview • Click folders to browse",
        MenuStyleMode.Spotlight => "Spotlight preview • Click folders to browse",
        MenuStyleMode.DockBar => "Floating Dock preview • Click folders to browse",
        MenuStyleMode.Carousel => "Carousel preview • Click folders to browse",
        MenuStyleMode.Classic => "Classic UI preview • Click folders to browse",
        _ => "Drag slices to reorder • Click categories to test"
    };

    public event Action<MenuConfig>? ConfigSaved;
    public event Action? RequestClose;
    public event Action? RequestOpenHelp;
    public event Action<string, string>? LaunchFailed;
    public event Action<string, string>? TestPopupRequested;
    public event Action? OpenMenuRequested;
    public void RequestOpenMenu() => OpenMenuRequested?.Invoke();
    internal IGamepadInputService? GamepadService => _gamepadService;
    internal ControllerRemapService? RemapService { get; }
    internal CredentialAutoFillService? CredentialService { get; }

    /// <summary>Working copy of the controller mapper settings (Settings → Controller). The panel edits it in place.</summary>
    public ControllerRemapSettings ControllerRemap { get; private set; } = new();
    public event Action? ControllerRemapReloaded;
    public ScreenSaverSettings ScreenSaver { get; private set; } = new();
    public Action? PreviewScreenSaver { get; set; }
    public void MarkScreenSaverChanged() => MarkDirty();
    public void MarkControllerRemapChanged() => MarkDirty();

    internal ControllerAction ResolveControllerAction(string buttonKey)
    {
        var key = string.IsNullOrWhiteSpace(ActiveControllerProfileKey) ? "Xbox" : ActiveControllerProfileKey;
        var map = _loadedConfig.Settings.ControllerProfiles.TryGetValue(key, out var custom) && custom is not null
            ? custom
            : ControllerProfileDefaults.CreateDefaultMappings();

        return map.TryGetValue(buttonKey, out var action) ? action : ControllerAction.None;
    }

    private readonly IPermissionService? _permissions;
    private readonly INarrationService? _narration;
    private readonly IUpdateCheckService? _updateCheck;
    private readonly ICrashLogService? _crashLog;
    private readonly IDeviceInventoryService? _devices;
    private readonly ISystemInfoService? _systemInfo;
    private readonly ISdl2InstallService? _sdl2;
    private readonly IOverlaySetupService? _overlaySetup;
    private readonly IOverlaySelfTestHost? _overlayTestHost;
    private readonly IFocusManager? _focusManager;
    private readonly KWinFocusHelperService? _kwinHelper;

    // ── Focus Management, Game-Safe Mode & Bazzite Chord ──
    [ObservableProperty] private MenuFocusBehavior _menuFocusBehavior = MenuFocusBehavior.Auto;
    [ObservableProperty] private int _menuBackgroundOpacityPercent = 92;
    partial void OnMenuBackgroundOpacityPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    [ObservableProperty] private string _controllerMenuChord = "Back+Start";
    [ObservableProperty] private string _newGameSafeExeName = string.Empty;
    public ObservableCollection<string> GameSafeExecutables { get; } = new();
    [ObservableProperty] private string _focusStrategyName = "Default";
    [ObservableProperty] private string? _focusLimitationNote;
    [ObservableProperty] private string _focusLastTestSummary = "Not run yet";
    [ObservableProperty] private bool _isKwinFocusHelperInstalled;
    public bool IsLinuxKdeSession => OperatingSystem.IsLinux();
    public IReadOnlyList<MenuFocusBehavior> MenuFocusBehaviorOptions { get; } = Enum.GetValues<MenuFocusBehavior>();
    partial void OnMenuFocusBehaviorChanged(MenuFocusBehavior value) => MarkDirty();
    partial void OnControllerMenuChordChanged(string value)
    {
        MarkDirty();
        if (!_syncingChordPickers)
            RefreshChordPickers();
    }

    // Chord picker: two optional buttons, labelled for the active controller (PlayStation, Xbox, Nintendo, Steam Deck).
    private bool _syncingChordPickers;
    public IReadOnlyList<string> ChordButtonOptions => ControllerButtonLabels.OptionsFor(ActiveControllerProfileKey);
    [ObservableProperty] private string _chordButton1 = ControllerButtonLabels.NoneLabel;
    [ObservableProperty] private string _chordButton2 = ControllerButtonLabels.NoneLabel;

    partial void OnChordButton1Changed(string value) => ApplyChordPickers();
    partial void OnChordButton2Changed(string value) => ApplyChordPickers();
    partial void OnActiveControllerProfileKeyChanged(string value)
    {
        OnPropertyChanged(nameof(ChordButtonOptions));
        OnPropertyChanged(nameof(MouseChordFirstOptions));
        RefreshChordPickers();
        RefreshMouseChordPickers();
        RefreshFloatingChordPickers();
        RefreshOskChordPickers();
    }

    private void ApplyChordPickers()
    {
        if (_syncingChordPickers)
            return;
        _syncingChordPickers = true;
        try
        {
            var first = ControllerButtonLabels.KeyFor(ChordButton1, ActiveControllerProfileKey);
            var second = ControllerButtonLabels.KeyFor(ChordButton2, ActiveControllerProfileKey);
            ControllerMenuChord = ControllerButtonLabels.JoinChord(first, second);
        }
        finally
        {
            _syncingChordPickers = false;
        }
    }

    private void RefreshChordPickers()
    {
        _syncingChordPickers = true;
        try
        {
            var (first, second) = ControllerButtonLabels.SplitChord(ControllerMenuChord);
            ChordButton1 = ControllerButtonLabels.LabelOfKey(first, ActiveControllerProfileKey);
            ChordButton2 = ControllerButtonLabels.LabelOfKey(second, ActiveControllerProfileKey);
        }
        finally
        {
            _syncingChordPickers = false;
        }
    }

    [ObservableProperty] private bool _hideTaskbarWhileMenuOpen = true;
    [ObservableProperty] private int _inputHintsScalePercent = 100;
    [ObservableProperty] private int _batteryScalePercent = 150;
    [ObservableProperty] private int _statusLineScalePercent = 100;
    partial void OnBatteryScalePercentChanged(int value) => MarkDirty();
    partial void OnStatusLineScalePercentChanged(int value) => MarkDirty();
    partial void OnHideTaskbarWhileMenuOpenChanged(bool value) => MarkDirty();
    partial void OnInputHintsScalePercentChanged(int value) => MarkDirty();

    public void AddGameSafeExecutable(string? exeOrPath)
    {
        if (string.IsNullOrWhiteSpace(exeOrPath)) return;
        var name = Path.GetFileName(exeOrPath.Trim());
        if (string.IsNullOrWhiteSpace(name)) name = exeOrPath.Trim();
        if (GameSafeExecutables.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)))
            return;
        GameSafeExecutables.Add(name);
        MarkDirty();
    }

    [RelayCommand]
    private void AddManualGameSafeExe()
    {
        AddGameSafeExecutable(NewGameSafeExeName);
        NewGameSafeExeName = string.Empty;
    }

    public void RemoveGameSafeExecutable(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        var existing = GameSafeExecutables.FirstOrDefault(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            GameSafeExecutables.Remove(existing);
            MarkDirty();
        }
    }

    [RelayCommand]
    private void ResetGameSafeDefaults()
    {
        GameSafeExecutables.Clear();
        foreach (var d in new AppSettings().GameSafeExecutables)
            GameSafeExecutables.Add(d);
        MarkDirty();
    }

    // ── Overlay Setup & Verification ──
    [ObservableProperty] private string _overlayStateLabel = "Not set up";
    [ObservableProperty] private string _overlaySummary = "Checking overlay status...";
    [ObservableProperty] private string _overlayPlatformDetail = string.Empty;
    [ObservableProperty] private string? _overlayNextStep;
    [ObservableProperty] private string? _overlayErrorCause;
    [ObservableProperty] private bool _isOverlayBusy;
    [ObservableProperty] private string _overlayProgressText = string.Empty;
    [ObservableProperty] private string? _overlayFlatpakOverrideCommand;
    [ObservableProperty] private string? _overlayGameCheckSummary;
    [ObservableProperty] private string? _overlayCheckedGameExePath;
    [ObservableProperty] private bool _overlayCanRemoveGameCompatFlags;
    public bool OverlayIsWindows => OperatingSystem.IsWindows();

    // ── SDL2 (game-controller library) ──
    [ObservableProperty]
    private string? _sdl2Status;

    [ObservableProperty]
    private bool _isInstallingSdl2;

    [ObservableProperty]
    private bool _isSdl2Installed;

    public bool CanInstallSdl2 => _sdl2 is not null && !IsSdl2Installed;
    public string Sdl2InstallLabel => _sdl2?.InstallLabel ?? "Install SDL2";

    partial void OnIsSdl2InstalledChanged(bool value) => OnPropertyChanged(nameof(CanInstallSdl2));

    [RelayCommand]
    private void CheckSdl2()
    {
        IsSdl2Installed = _sdl2?.IsInstalled() == true;
        Sdl2Status = IsSdl2Installed
            ? $"SDL2 is installed. Active controller backend: {_gamepadService?.ActiveBackendName ?? "n/a"}."
            : "SDL2 was not found. Without it, controllers use the OS fallback (XInput on Windows, /dev/input on Linux) or nothing on macOS.";
    }

    [RelayCommand]
    private async Task InstallSdl2Async()
    {
        if (_sdl2 is null || IsInstallingSdl2)
            return;

        IsInstallingSdl2 = true;
        Sdl2Status = "Installing SDL2…";
        try
        {
            var progress = new Progress<string>(line => Sdl2Status = line);
            var result = await _sdl2.InstallAsync(progress);
            IsSdl2Installed = _sdl2.IsInstalled();
            if (result.Success)
            {
                Sdl2Status = "SDL2 installed.";
                if (_gamepadService is { IsEnabled: true })
                {
                    await _gamepadService.StopAsync();
                    await _gamepadService.StartAsync();
                    Sdl2Status = $"SDL2 installed. Controller backend: {_gamepadService.ActiveBackendName}.";
                }
                else
                {
                    Sdl2Status = "SDL2 installed. Turn on 'Enable gamepad' to use it.";
                }
                await RefreshDevicesAsync();
            }
            else
            {
                Sdl2Status = result.ErrorMessage;
            }
        }
        catch (Exception ex)
        {
            Sdl2Status = $"SDL2 installation failed: {ex.Message}";
        }
        finally
        {
            IsInstallingSdl2 = false;
        }
    }
    private readonly IGamepadInputService? _gamepadService;

    public ManageViewModel(
        IConfigStore configStore,
        ICommandAvailabilityChecker commandChecker,
        IProcessLauncher processLauncher,
        IIconDetector iconDetector,
        ICapabilityService capabilities,
        IAutostartService autostart,
        IMenuShortcutService menuShortcutService,
        IInstalledAppsProvider installedAppsProvider,
        IPowerMenuProvider powerMenuProvider,
        IMediaControlService mediaControlService,
        IKeyboardShortcutService keyboardShortcutService,
        IPlatformService platform,
        IPermissionService? permissions = null,
        INarrationService? narration = null,
        IUpdateCheckService? updateCheck = null,
        ICrashLogService? crashLog = null,
        IDeviceInventoryService? devices = null,
        IGamepadInputService? gamepad = null,
        ISystemInfoService? systemInfo = null,
        ISdl2InstallService? sdl2 = null,
        IOverlaySetupService? overlaySetup = null,
        IOverlaySelfTestHost? overlayTestHost = null,
        IFocusManager? focusManager = null,
        KWinFocusHelperService? kwinHelper = null,
        ISessionTimerService? timerService = null,
        IPresentationModeService? presentationService = null,
        GameLibraryService? gameLibraryService = null,
        UserProfileService? userProfileService = null,
        ControllerRemapService? remapService = null,
        CredentialAutoFillService? credentialService = null)
    {
        RemapService = remapService;
        CredentialService = credentialService;
        InitGameLibrary(gameLibraryService);
        InitUserProfiles(userProfileService);
        _focusManager = focusManager;
        _kwinHelper = kwinHelper;
        _overlaySetup = overlaySetup;
        _overlayTestHost = overlayTestHost;
        _sdl2 = sdl2;
        _systemInfo = systemInfo;
        _devices = devices;
        _gamepadService = gamepad;
        _permissions = permissions;
        _narration = narration;
        _updateCheck = updateCheck;
        _crashLog = crashLog;
        _configStore = configStore;
        _commandChecker = commandChecker;
        _processLauncher = processLauncher;
        _iconDetector = iconDetector;
        _capabilities = capabilities;
        _autostart = autostart;
        _menuShortcutService = menuShortcutService;
        _installedAppsProvider = installedAppsProvider;
        _keyboardShortcutService = keyboardShortcutService;
        _platform = platform;
        PreviewViewModel = new RadialMenuViewModel(commandChecker, powerMenuProvider, mediaControlService, timerService, presentationService);
    }

    public void SetAvailableScreens(IEnumerable<string> screenNames)
    {
        var keepPreferred = PreferredScreenName;
        var keepScaleScreen = ScaleEditScreen;
        _rebuildingOptions = true;
        try
        {
            AvailableScreens.Clear();
            foreach (var name in screenNames.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase))
                AvailableScreens.Add(name);

            // A saved screen that is not connected right now must stay selectable, or it would be lost on save.
            if (!string.IsNullOrWhiteSpace(keepPreferred) && !AvailableScreens.Contains(keepPreferred))
                AvailableScreens.Add(keepPreferred);

            PreferredScreenName = keepPreferred;
            ScaleEditScreen = keepScaleScreen ?? (AvailableScreens.Count > 0 ? AvailableScreens[0] : null);
        }
        finally
        {
            _rebuildingOptions = false;
        }
    }

    public async Task LoadAsync()
    {
        _loadedConfig = await _configStore.LoadAsync();
        LoadFromConfig(_loadedConfig);
        HasUnsavedChanges = false;
        TakeSavedSnapshot();
        CheckSdl2();
        _ = RefreshDevicesAsync();
        StatusMessage = null;
        _ = PopulateProcessSuggestionsAsync();
    }

    private async Task PopulateProcessSuggestionsAsync()
    {
        try
        {
            var apps = await _installedAppsProvider.GetInstalledAppsAsync();
            var names = apps
                .Select(a => Path.GetFileNameWithoutExtension(a.Command.Trim()))
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();

            InstalledProcessSuggestions.Clear();
            foreach (var name in names)
                InstalledProcessSuggestions.Add(name);
        }
        catch
        {
            // Ignore suggestion loading failure.
        }
    }

    // Expanded-state snapshot taken before a tree rebuild so categories stay open.
    private HashSet<Guid>? _expandedSnapshot;

    private void LoadFromConfig(MenuConfig config)
    {
        if (TopLevelNodes.Count > 0)
        {
            _expandedSnapshot = new HashSet<Guid>();
            CollectExpanded(TopLevelNodes, _expandedSnapshot);
        }
        UnsubscribeAll(TopLevelNodes);
        TopLevelNodes.Clear();

        var s = config.Settings;
        _hiddenByStyle = (s.HiddenSystemCategoriesByStyle ?? new()).ToDictionary(k => k.Key, k => new List<string>(k.Value));
        _builtInItemOrder = (s.BuiltInItemOrder ?? new()).ToDictionary(k => k.Key, k => new List<string>(k.Value));
        ThemeMedia = (s.ThemeMedia ?? new()).Where(k => k.Value is not null).ToDictionary(k => k.Key, k => k.Value.Clone());
        ControllerShortcutList = (s.ControllerShortcuts ?? new()).Where(x => x is not null).Select(x => x.Clone()).ToList();
        ControllerChords = (s.ControllerChords ?? new()).Where(k => k.Value is not null).ToDictionary(k => k.Key, k => k.Value.Clone());
        _activeProfileOverrideId = s.ActiveProfileOverrideId;
        Controllers = (s.Controllers ?? new()).Select(c => c.Clone()).ToList();
        ShowControllerStatusInMenus = s.ShowControllerStatusInMenus;
        ControllerRemap = (s.ControllerRemap ?? new ControllerRemapSettings()).Clone();
        ControllerRemap.EnsureDefaults();
        ScreenSaver = (s.ScreenSaver ?? new ScreenSaverSettings()).Clone();
        ControllerRemapReloaded?.Invoke();
        _menuOrderPerTheme = s.MenuOrderPerTheme;
        _orderScopeKey = s.MenuOrderPerTheme ? MenuOrderService.StyleKey(s.MenuStyle) : null;
        if (!_keepOrderOnReload)
        {
            // The tree in a saved config is in the global order; a theme's own order is layered on top for editing.
            _globalOrders = MenuOrderService.Extract(config.Root);
            _styleOrders = MenuOrderService.CloneAll(config.StyleMenuOrders);
            if (_orderScopeKey is not null && _styleOrders.TryGetValue(_orderScopeKey, out var themeOrder))
            {
                MenuOrderService.Apply(config.Root, themeOrder);
                foreach (var profile in config.Profiles)
                    MenuOrderService.Apply(profile.Root, themeOrder);
            }
        }

        _menuStyle = s.MenuStyle;
        _theme = s.Theme;
        _opacityPercent = s.OpacityPercent;
        _blurStrengthPercent = IsBlurSupported ? s.BlurStrengthPercent : 0;
        _startWithSystem = s.StartWithSystem || _autostart.IsEnabled();
        _screenMode = s.ScreenMode;
        _preferredScreenName = s.PreferredScreenName;
        _hitTargetSizePx = s.HitTargetSizePx;
        _hoverDelayMs = s.HoverDelayMs;
        _dwellToClick = s.DwellToClick;
        _enableGamepad = s.EnableGamepad;
        _openMenuWithController = s.OpenMenuWithController;
        _enableTriggerWizard = s.EnableTriggerWizard;
        _reduceAnimation = s.ReduceAnimation;
        _showPowerMenu = s.ShowPowerMenu;
        LoadExtrasFromConfig(config);
        _autoCloseSeconds = s.AutoCloseSeconds;
        _enableSoundFeedback = s.EnableSoundFeedback;
        _snapCursorToCenter = s.SnapCursorToCenter;
        _uiScalePercent = s.UiScalePercent;
        _showRecentMenu = s.ShowRecentMenu;
        _showMediaControls = s.ShowMediaControls;
        _showRunningApps = s.ShowRunningApps;
        _showTimerMenu = s.ShowTimerMenu;
        _showFocusMenu = s.ShowFocusMenu;
        _showDeviceSwitcherMenu = s.ShowDeviceSwitcherMenu;
        _accentColorHex = s.AccentColorHex;
        _showCornerDocks = s.ShowCornerDocks;
        _runInBackground = s.RunInBackground;
        _openMenuShortcut = s.OpenMenuShortcut;
        _enableSmartProfiles = s.EnableSmartProfiles;
        _enableCustomRingGeometry = s.EnableCustomRingGeometry;
        _ringThicknessScalePercent = s.RingThicknessScalePercent;
        _ringGapPx = s.RingGapPx;
        _sliceSpacingDegrees = s.SliceSpacingDegrees;
        _useGlassGradientStyle = s.UseGlassGradientStyle;
        _shrinkDeepRings = s.ShrinkDeepRings;
        _saveScalePerScreen = s.SaveScalePerScreen;
        _uiScaleByScreen = new Dictionary<string, int>(s.UiScaleByScreen ?? new Dictionary<string, int>());
        _radialIconScalePercent = s.RadialIconScalePercent;
        _radialLabelsOnHoverOnly = s.RadialLabelsOnHoverOnly;
        _tileOpenFoldersInNewPage = s.TileOpenFoldersInNewPage;
        _tileScalePercent = s.TileScalePercent;
        _classicCardWidthPx = s.ClassicCardWidthPx;
        _classicSearchSubfolders = s.ClassicSearchSubfolders;
        _spotlightMaxResults = s.SpotlightMaxResults;
        _spotlightShowPath = s.SpotlightShowPath;
        _dockAtTop = s.DockAtTop;
        _dockIconSizePx = s.DockIconSizePx;
        _cornerDockSizePx = s.CornerDockSizePx;
        _radialShowCenterTitle = s.RadialShowCenterTitle;
        _radialHoverEmphasisPercent = s.RadialHoverEmphasisPercent;
        _radialShowShortcutPills = s.RadialShowShortcutPills;
        _classicCardHeightPx = s.ClassicCardHeightPx;
        _classicShowFolderBadge = s.ClassicShowFolderBadge;
        _classicShowShortcutBadges = s.ClassicShowShortcutBadges;
        _tileRandomColors = s.TileRandomColors;
        _tileShowItemCount = s.TileShowItemCount;
        _tileSpacingPx = s.TileSpacingPx;
        _spotlightWidthPx = s.SpotlightWidthPx;
        _spotlightShowBadges = s.SpotlightShowBadges;
        _spotlightSearchAllFolders = s.SpotlightSearchAllFolders;
        _dockShowHints = s.DockShowHints;
        _dockSpacingPx = s.DockSpacingPx;
        _dockShowUtilityButtons = s.DockShowUtilityButtons;
        _cornerDockOpacityPercent = s.CornerDockOpacityPercent;
        _cornerDockHoverGrowPx = s.CornerDockHoverGrowPx;
        _cornerDockShowLabel = s.CornerDockShowLabel;
        _radialHubSizePercent = s.RadialHubSizePercent;
        _radialBorderWidthPercent = s.RadialBorderWidthPercent;
        _classicShowBreadcrumbs = s.ClassicShowBreadcrumbs;
        _classicCardCornerRadiusPx = s.ClassicCardCornerRadiusPx;
        _classicLabelFontSize = s.ClassicLabelFontSize;
        _tileCornerRadiusPx = s.TileCornerRadiusPx;
        _tileShowShortcutKeys = s.TileShowShortcutKeys;
        _tileLabelFontSize = s.TileLabelFontSize;
        _spotlightSearchFontSize = s.SpotlightSearchFontSize;
        _spotlightResultFontSize = s.SpotlightResultFontSize;
        _spotlightUpperPosition = s.SpotlightUpperPosition;
        _dockCornerRadiusPx = s.DockCornerRadiusPx;
        _dockEdgeMarginPx = s.DockEdgeMarginPx;
        _cornerDockBorderPercent = s.CornerDockBorderPercent;
        _cornerDockIconSizePx = s.CornerDockIconSizePx;
        _radialSliceOpacityPercent = s.RadialSliceOpacityPercent;
        _radialLabelFontScalePercent = s.RadialLabelFontScalePercent;
        _radialShowPagination = s.RadialShowPagination;
        _radialLabelMaxChars = s.RadialLabelMaxChars;
        _classicCardSpacingPx = s.ClassicCardSpacingPx;
        _classicIconSizePx = s.ClassicIconSizePx;
        _classicShowSearchBox = s.ClassicShowSearchBox;
        _classicLabelMaxLines = s.ClassicLabelMaxLines;
        _tileIconSizePx = s.TileIconSizePx;
        _tileShowSearchBox = s.TileShowSearchBox;
        _tileShowTitle = s.TileShowTitle;
        _tileBrightnessPercent = s.TileBrightnessPercent;
        _spotlightRowPaddingPx = s.SpotlightRowPaddingPx;
        _spotlightIconSizePx = s.SpotlightIconSizePx;
        _spotlightShowHints = s.SpotlightShowHints;
        _spotlightCornerRadiusPx = s.SpotlightCornerRadiusPx;
        _spotlightShowUtilityButtons = s.SpotlightShowUtilityButtons;
        _dockShowTooltips = s.DockShowTooltips;
        _dockPaddingPx = s.DockPaddingPx;
        _dockBorderWidthPercent = s.DockBorderWidthPercent;
        _dockShowSeparator = s.DockShowSeparator;
        _cornerDockOffsetPx = s.CornerDockOffsetPx;
        _cornerDockLabelMaxChars = s.CornerDockLabelMaxChars;
        _cornerDockHideUntilHover = s.CornerDockHideUntilHover;
        _radialIconTintOnHover = s.RadialIconTintOnHover;
        _radialLabelBackingPercent = s.RadialLabelBackingPercent;
        _classicHeaderCornerRadiusPx = s.ClassicHeaderCornerRadiusPx;
        _classicShowHeaderButtons = s.ClassicShowHeaderButtons;
        _classicCardBorderWidthPx = s.ClassicCardBorderWidthPx;
        _tileHeaderFontSize = s.TileHeaderFontSize;
        _tileShowHeaderButtons = s.TileShowHeaderButtons;
        _spotlightMaxListHeightPx = s.SpotlightMaxListHeightPx;
        _spotlightBorderWidthPx = s.SpotlightBorderWidthPx;
        _spotlightShowSearchIcon = s.SpotlightShowSearchIcon;
        _spotlightPaddingPx = s.SpotlightPaddingPx;
        _dockItemCornerRadiusPx = s.DockItemCornerRadiusPx;
        _dockUtilitySizePx = s.DockUtilitySizePx;
        _cornerDockShowBorder = s.CornerDockShowBorder;
        _cornerDockFillColorHex = s.CornerDockFillColorHex;
        _rememberLastFolder = s.RememberLastFolder;
        _showLaunchToast = s.ShowLaunchToast;
        _useNativeNotifications = s.UseNativeNotifications;
        _blockMenuInFullscreen = s.BlockMenuInFullscreen;
        _closeOnFocusLoss = s.CloseOnFocusLoss;
        _backgroundColorHex = s.BackgroundColorHex;
        _carouselCardWidthPx = s.CarouselCardWidthPx;
        _carouselCardHeightPx = s.CarouselCardHeightPx;
        _carouselVisibleCards = s.CarouselVisibleCards;
        _carouselCenterScalePercent = s.CarouselCenterScalePercent;
        _carouselSpacingPx = s.CarouselSpacingPx;
        _carouselCardCornerRadiusPx = s.CarouselCardCornerRadiusPx;
        _carouselSideOpacityPercent = s.CarouselSideOpacityPercent;
        _carouselAnimationMs = s.CarouselAnimationMs;
        _carouselVerticalPositionPercent = s.CarouselVerticalPositionPercent;
        _carouselShowLabels = s.CarouselShowLabels;
        _carouselUseTileColors = s.CarouselUseTileColors;
        _carouselShowItemCount = s.CarouselShowItemCount;
        _radialHubBorderWidthPercent = s.RadialHubBorderWidthPercent;
        _radialHubOpacityPercent = s.RadialHubOpacityPercent;
        _classicContentMarginPx = s.ClassicContentMarginPx;
        _tileContentMarginPx = s.TileContentMarginPx;
        _spotlightPlaceholderText = s.SpotlightPlaceholderText;
        _spotlightAutoSelectFirst = s.SpotlightAutoSelectFirst;
        _dockShowScrollbar = s.DockShowScrollbar;
        _carouselFocusBorderPx = s.CarouselFocusBorderPx;
        _carouselWrapAround = s.CarouselWrapAround;
        _carouselShowPosition = s.CarouselShowPosition;
        _toastDurationSeconds = s.ToastDurationSeconds;
        _toastPosition = s.ToastPosition;
        _toastWidthPx = s.ToastWidthPx;
        _confirmBeforeQuit = s.ConfirmBeforeQuit;
        _menuOpenDelayMs = s.MenuOpenDelayMs;
        _cornerDockFontSize = s.CornerDockFontSize;
        _enableFlickToLaunch = s.EnableFlickToLaunch;
        _enableCustomLayoutSizing = s.EnableCustomLayoutSizing;
        _enableTrackpadScrubbing = s.EnableTrackpadScrubbing;
        _enableGamepadRumble = s.EnableGamepadRumble;
        _enableSplashImage = s.EnableSplashImage;
        _enableSplashSound = s.EnableSplashSound;
        _enableSplashAnimation = s.EnableSplashAnimation;
        _enableSplashVideo = s.EnableSplashVideo;
        _enableMenuBackgroundSound = s.EnableMenuBackgroundSound;
        _menuBackgroundSoundPath = s.MenuBackgroundSoundPath ?? string.Empty;
        _splashVideoPath = s.SplashVideoPath ?? string.Empty;
        _showLoadingScreen = s.ShowLoadingScreen;
        _selectedLoadingScreen = SplashAnimations.FindLoading(s.LoadingScreenAnimationId);
        _loadingScreenSeconds = s.LoadingScreenSeconds <= 0 ? 15 : s.LoadingScreenSeconds;
        RefreshSplashVideos();
        RefreshUpdateCooldown();
        _selectedSplashAnimation = SplashAnimations.FindLoading(s.SplashAnimationId);
        _navRightKey = s.NavRightKey;
        _navLeftKey = s.NavLeftKey;
        _navDownKey = s.NavDownKey;
        _navUpKey = s.NavUpKey;
        _navConfirmKey = s.NavConfirmKey;
        _navBackKey = s.NavBackKey;
        _navCloseKey = s.NavCloseKey;
        _navTabKey = s.NavTabKey;
        _showDateAndTime = s.ShowDateAndTime;
        _enableOnScreenKeyboard = s.EnableOnScreenKeyboard;
        _selectedClockFormat = ClockFormats.Item(s.ClockFormat);
        _clockScalePercent = s.ClockScalePercent;
        _activeControllerProfileKey = s.ActiveControllerProfileKey;
        ControllerProfiles = ControllerProfileDefaults.CloneProfiles(s.ControllerProfiles);

        _englishFontFamily = s.EnglishFontFamily;
        _persianFontFamily = s.PersianFontFamily;
        _alwaysOnTop = s.AlwaysOnTop;
        _activationFallback = s.ActivationFallback;
        _warnOnFullscreenGame = s.WarnOnFullscreenGame;
        _enableGamepadMouse = s.EnableGamepadMouse;
        _gamepadMouseToggleChord = s.GamepadMouseToggleChord;
        _gamepadMouseStick = s.GamepadMouseStick;
        _gamepadMouseSensitivity = s.GamepadMouseSensitivity;
        _gamepadMouseDeadZone = s.GamepadMouseDeadZone;
        _gamepadMouseAcceleration = s.GamepadMouseAcceleration;
        _gamepadMouseScrollSpeed = s.GamepadMouseScrollSpeed;
        _gamepadMouseInvertY = s.GamepadMouseInvertY;
        _gamepadMouseDpadArrows = s.GamepadMouseDpadArrows;
        _gamepadMouseAlwaysOn = s.GamepadMouseAlwaysOn;
        _showProtonDbBadges = s.ShowProtonDbBadges;
        _enableTouchpadMouse = s.EnableTouchpadMouse;
        _touchpadMouseSensitivity = s.TouchpadMouseSensitivity;
        _touchpadTapToClick = s.TouchpadTapToClick;
        _touchpadTwoFingerRightClick = s.TouchpadTwoFingerRightClick;
        _touchpadPressRightSide = s.TouchpadPressRightSide;
        _gamepadMouseExceptPrograms = s.GamepadMouseExceptPrograms ?? string.Empty;
        _oskLayout = s.OskLayout;
        OskToggleChord = s.OskToggleChord ?? string.Empty;
        _highContrastTheme = s.HighContrastTheme;
        _colorBlindAccent = s.ColorBlindAccent;
        _fontScalePercent = s.FontScalePercent;
        _soundVolumePercent = s.SoundVolumePercent;
        _enableNarration = s.EnableNarration;
        _checkUpdatesOnStartup = s.CheckUpdatesOnStartup;
        _autoInstallUpdates = s.AutoInstallUpdates;
        _updateCheckUrl = s.UpdateCheckUrl;
        _logLevel = s.LogLevel;
        _devModeEnabled = s.DevModeEnabled;
        _publishOs = s.PublishOs;
        _publishCpu = s.PublishCpu;
        if (!string.IsNullOrWhiteSpace(s.PublishOutputFolder))
            _publishOutputFolder = s.PublishOutputFolder;
        _publishSelfContained = s.PublishSelfContained;
        _confirmationImageAsset = string.IsNullOrWhiteSpace(s.ConfirmationImageAsset) ? "(None)" : s.ConfirmationImageAsset;
        _confirmationSoundAsset = string.IsNullOrWhiteSpace(s.ConfirmationSoundAsset) ? "(None)" : s.ConfirmationSoundAsset;
        _showInTaskbar = s.ShowInTaskbar;
        _showInStatusBar = s.ShowInStatusBar;
        _menuFocusBehavior = s.MenuFocusBehavior;
        _menuBackgroundOpacityPercent = s.MenuBackgroundOpacityPercent;
        _controllerMenuChord = s.ControllerMenuChord;
        _hideTaskbarWhileMenuOpen = s.HideTaskbarWhileMenuOpen;
        _inputHintsScalePercent = s.InputHintsScalePercent;
        _batteryScalePercent = s.BatteryScalePercent;
        _statusLineScalePercent = s.StatusLineScalePercent;
        GameSafeExecutables.Clear();
        foreach (var exe in s.GameSafeExecutables)
        {
            if (!string.IsNullOrWhiteSpace(exe))
                GameSafeExecutables.Add(exe);
        }
        if (_focusManager is not null)
        {
            FocusStrategyName = _focusManager.Capabilities.StrategyName;
            FocusLimitationNote = _focusManager.Capabilities.LimitationNote;
        }
        if (_kwinHelper is not null)
            IsKwinFocusHelperInstalled = _kwinHelper.IsInstalled();
        RefreshDevLogs();

        RefreshPermissions();
        RemovedSplashAssets.Clear();
        if (s.RemovedSplashAssets is { Count: > 0 })
            RemovedSplashAssets.AddRange(s.RemovedSplashAssets);
        RefreshProfileAssetOptions();
        _selectedLanguage = LanguageOptions.FirstOrDefault(l => string.Equals(l.Code, s.LanguageCode, StringComparison.OrdinalIgnoreCase))
                            ?? LanguageOptions[0];
        AppStrings.SetLanguage(_selectedLanguage.Code);

        EditingProfiles.Clear();
        SmartProfilesOnly.Clear();
        var defaultSlot = new ProfileSlot
        {
            Id = Guid.Empty,
            Name = "Default",
            Root = config.Root.Clone(),
            IsDefault = true
        };
        EditingProfiles.Add(defaultSlot);
        foreach (var p in config.Profiles)
        {
            var slot = new ProfileSlot
            {
                Id = p.Id,
                Name = p.Name,
                Trigger = p.Trigger,
                TriggerValue = p.TriggerValue,
                ThemeOverride = p.ThemeOverride,
                AccentColorHexOverride = p.AccentColorHexOverride,
                ActivationImageName = p.ActivationImageName,
                ActivationSoundName = p.ActivationSoundName,
                ChangeMenu = p.ChangeMenu,
                ChangeTheme = p.ChangeTheme,
                MenuStyleOverride = p.MenuStyleOverride,
                ImagePath = p.ImagePath,
                Root = p.Root.Clone(),
                IsDefault = false
            };
            EditingProfiles.Add(slot);
            SmartProfilesOnly.Add(slot);
        }
        _activeEditingProfile = defaultSlot;
        OnPropertyChanged(nameof(ActiveEditingProfile));

        NotifySettingsProperties();

        LoadNodesIntoTree(config.Root);
        RebuildCornerOptions(s.CornerAssignments);
        RebuildSystemToggles();
    }

    private static void CollectExpanded(IEnumerable<MenuNodeViewModel> nodes, HashSet<Guid> into)
    {
        foreach (var n in nodes)
        {
            if (n.IsExpanded)
                into.Add(n.Id);
            CollectExpanded(n.Children, into);
        }
    }

    private static void RestoreExpanded(IEnumerable<MenuNodeViewModel> nodes, HashSet<Guid> expanded)
    {
        foreach (var n in nodes)
        {
            n.IsExpanded = expanded.Contains(n.Id);
            RestoreExpanded(n.Children, expanded);
        }
    }

    private void LoadNodesIntoTree(MenuNode root)
    {
        var expanded = _expandedSnapshot;
        _expandedSnapshot = null;
        if (expanded is null && TopLevelNodes.Count > 0)
        {
            expanded = new HashSet<Guid>();
            CollectExpanded(TopLevelNodes, expanded);
        }
        UnsubscribeAll(TopLevelNodes);
        TopLevelNodes.Clear();
        EnsureSystemPlaceholders(root);
        foreach (var child in root.Children)
        {
            var vm = new MenuNodeViewModel(child);
            SubscribeTree(vm);
            TopLevelNodes.Add(vm);
        }

        if (expanded is not null)
            RestoreExpanded(TopLevelNodes, expanded);
        SelectedNode = TopLevelNodes.FirstOrDefault();
        RefreshValidationAndPreview();
    }

    // ── System categories in the Menu editor ──
    // Recent / Media / Running / Timer / Present / Devices / Power show up as movable entries so the user decides where
    // they sit; their content is filled in when the menu opens.
    private bool IsSystemCategoryEnabled(string key) => key switch
    {
        "recent" => ShowRecentMenu,
        "media" => ShowMediaControls,
        "running" => ShowRunningApps,
        "timer" => ShowTimerMenu,
        "focus" => ShowFocusMenu,
        "devices" => ShowDeviceSwitcherMenu,
        "power" => ShowPowerMenu,
        "games" => ShowGameLibrary,
        "store" => ShowStore,
        "browser" => ShowBrowserMenu,
        "monitor" => ShowResourceMonitor,
        "gallery" => ShowGalleryMenu,
        "connected" => ShowConnectedDevices,
        "profile" => ShowProfileMenu,
        "clock" => ShowDateAndTime,
        _ => false
    };

    private void SetSystemCategoryEnabled(string key, bool value)
    {
        switch (key)
        {
            case "recent": ShowRecentMenu = value; break;
            case "media": ShowMediaControls = value; break;
            case "running": ShowRunningApps = value; break;
            case "timer": ShowTimerMenu = value; break;
            case "focus": ShowFocusMenu = value; break;
            case "devices": ShowDeviceSwitcherMenu = value; break;
            case "power": ShowPowerMenu = value; break;
            case "games": ShowGameLibrary = value; break;
            case "store": ShowStore = value; break;
            case "browser": ShowBrowserMenu = value; break;
            case "monitor": ShowResourceMonitor = value; break;
            case "gallery": ShowGalleryMenu = value; break;
            case "connected": ShowConnectedDevices = value; break;
            case "profile": ShowProfileMenu = value; break;
            case "clock": ShowDateAndTime = value; break;
        }
    }

    /// <summary>Adds a stand-in for every enabled system category that has none, and removes the ones that are switched off.</summary>
    private void EnsureSystemPlaceholders(MenuNode root)
    {
        foreach (var entry in SystemCategoryCatalog.All)
        {
            var enabled = IsSystemCategoryEnabled(entry.Key) && !SystemCategoryCatalog.IsHeaderOnly(entry.Key);
            var found = RemoveOrKeepPlaceholder(root, entry.Id, keep: enabled);
            if (enabled && !found)
                root.Children.Add(SystemCategoryCatalog.CreatePlaceholder(entry));
        }
    }

    private static bool RemoveOrKeepPlaceholder(MenuNode parent, Guid id, bool keep)
    {
        var found = false;
        for (var i = parent.Children.Count - 1; i >= 0; i--)
        {
            var child = parent.Children[i];
            if (child.IsSystemPlaceholder && child.Id == id)
            {
                if (keep)
                    found = true;
                else
                    parent.Children.RemoveAt(i);
                continue;
            }

            if (child.Type == MenuNodeType.Category && RemoveOrKeepPlaceholder(child, id, keep))
                found = true;
        }

        return found;
    }

    private void SyncSystemPlaceholder(string key, bool enabled)
    {
        if (_rebuildingOptions)
            return;

        var entry = SystemCategoryCatalog.All.First(e => e.Key == key);
        if (enabled && !SystemCategoryCatalog.IsHeaderOnly(key))
        {
            if (FindViewModelById(TopLevelNodes, entry.Id) is null)
            {
                var vm = new MenuNodeViewModel(SystemCategoryCatalog.CreatePlaceholder(entry));
                SubscribeTree(vm);
                TopLevelNodes.Add(vm);
            }
        }
        else
        {
            RemoveViewModelById(TopLevelNodes, entry.Id);
        }
    }

    private bool RemoveViewModelById(ObservableCollection<MenuNodeViewModel> nodes, Guid id)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            if (nodes[i].Id == id)
            {
                UnsubscribeAll(new[] { nodes[i] });
                nodes.RemoveAt(i);
                return true;
            }

            if (RemoveViewModelById(nodes[i].Children, id))
                return true;
        }

        return false;
    }

    /// <summary>Example content so the live preview shows the categories that are only filled in at run time.</summary>
    private void ApplyPreviewSamples()
    {
        MenuNode Sample(string name, string icon) => new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            IconPath = icon,
            Type = MenuNodeType.App,
            IsEnabled = true,
            AppDetails = new AppItemDetails { LaunchType = LaunchType.Executable, Command = "sample" }
        };

        MenuNode Category(string key, string name, string icon, params MenuNode[] items)
        {
            var entry = SystemCategoryCatalog.All.First(e => e.Key == key);
            return new MenuNode { Id = entry.Id, Name = name, IconPath = icon, Type = MenuNodeType.Category, IsEnabled = true, Children = items.ToList() };
        }

        PreviewViewModel.RecentItems = new List<MenuNode> { Sample("Recent app 1", "builtin:star"), Sample("Recent app 2", "builtin:star") };
        PreviewViewModel.TaskManagerProvider = () =>
        {
            var consumption = Category("monitor", "Consumption", "builtin:chart_bar", Sample("CPU 23%", "builtin:cpu"), Sample("RAM 8.2 / 16 GB", "builtin:cpu"), Sample("GPU 41%", "builtin:cpu"), Sample("Network ↓ 1.2 MB/s  ↑ 0.2 MB/s", "builtin:cpu"));
            var apps = Category("monitor", "Applications", "builtin:apps", Sample("Browser  1.2 GB", "builtin:terminal"), Sample("Game launcher  480 MB", "builtin:games"));
            var root = Category("monitor", "Task manager", "builtin:desktop", consumption, apps);
            consumption.Id = Guid.NewGuid();
            apps.Id = Guid.NewGuid();
            return root;
        };
        PreviewViewModel.GalleryProvider = () => Category("gallery", "Gallery", "builtin:photo", Sample("Holiday photos", "builtin:photo"), Sample("Favourite song", "builtin:music"), Sample("Trailer", "builtin:video"));
        PreviewViewModel.StoreSampleProvider = () => Category("store", "Store", "builtin:store", Sample("Sample deal 1", "builtin:store"), Sample("Sample deal 2", "builtin:store"));
        PreviewViewModel.GamesSampleProvider = () => Category("games", "Games", "builtin:games", Sample("Sample game 1", "builtin:games"), Sample("Sample game 2", "builtin:games"));
        PreviewViewModel.RunningAppsCategory = Category("running", "Running Apps", "builtin:terminal", Sample("Running app 1", "builtin:terminal"), Sample("Running app 2", "builtin:terminal"));
        PreviewViewModel.DevicesCategory = Category("devices", "Devices", "builtin:speaker", Sample("Speakers", "builtin:speaker"), Sample("Headphones", "builtin:headphones"));
    }

    private void NotifySettingsProperties()
    {
        RefreshOskChordPickers();
        OnPropertyChanged(nameof(MenuStyle));
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(OpacityPercent));
        OnPropertyChanged(nameof(BlurStrengthPercent));
        OnPropertyChanged(nameof(StartWithSystem));
        OnPropertyChanged(nameof(ScreenMode));
        if (!string.IsNullOrWhiteSpace(_persianFontFamily) && !PersianFontOptions.Contains(_persianFontFamily))
            PersianFontOptions.Add(_persianFontFamily);
        if (!string.IsNullOrWhiteSpace(_englishFontFamily) && !EnglishFontOptions.Contains(_englishFontFamily))
            EnglishFontOptions.Add(_englishFontFamily);
        if (!string.IsNullOrWhiteSpace(_preferredScreenName) && !AvailableScreens.Contains(_preferredScreenName))
            AvailableScreens.Add(_preferredScreenName);
        OnPropertyChanged(nameof(PreferredScreenName));
        OnPropertyChanged(nameof(HitTargetSizePx));
        OnPropertyChanged(nameof(HoverDelayMs));
        OnPropertyChanged(nameof(DwellToClick));
        OnPropertyChanged(nameof(EnableGamepad));
        OnPropertyChanged(nameof(OpenMenuWithController));
        OnPropertyChanged(nameof(EnableTriggerWizard));
        OnPropertyChanged(nameof(ReduceAnimation));
        OnPropertyChanged(nameof(ShowPowerMenu));
        OnPropertyChanged(nameof(AutoCloseSeconds));
        OnPropertyChanged(nameof(EnableSoundFeedback));
        OnPropertyChanged(nameof(SnapCursorToCenter));
        OnPropertyChanged(nameof(UiScalePercent));
        OnPropertyChanged(nameof(ShowRecentMenu));
        OnPropertyChanged(nameof(ShowMediaControls));
        OnPropertyChanged(nameof(ShowRunningApps));
        OnPropertyChanged(nameof(ShowTimerMenu));
        OnPropertyChanged(nameof(ShowFocusMenu));
        OnPropertyChanged(nameof(ShowDeviceSwitcherMenu));
        OnPropertyChanged(nameof(AccentColorHex));
        OnPropertyChanged(nameof(ShowCornerDocks));
        OnPropertyChanged(nameof(RunInBackground));
        OnPropertyChanged(nameof(OpenMenuShortcut));
        OnPropertyChanged(nameof(SelectedLanguage));
        OnPropertyChanged(nameof(EnableSmartProfiles));
        OnPropertyChanged(nameof(EnableCustomRingGeometry));
        OnPropertyChanged(nameof(RingThicknessScalePercent));
        OnPropertyChanged(nameof(RingGapPx));
        OnPropertyChanged(nameof(SliceSpacingDegrees));
        OnPropertyChanged(nameof(UseGlassGradientStyle));
        OnPropertyChanged(nameof(ShrinkDeepRings));
        OnPropertyChanged(nameof(SaveScalePerScreen));
        OnPropertyChanged(nameof(HasScreenScale));
        OnPropertyChanged(nameof(RadialIconScalePercent));
        OnPropertyChanged(nameof(RadialLabelsOnHoverOnly));
        OnPropertyChanged(nameof(TileOpenFoldersInNewPage));
        OnPropertyChanged(nameof(TileScalePercent));
        OnPropertyChanged(nameof(ClassicCardWidthPx));
        OnPropertyChanged(nameof(ClassicSearchSubfolders));
        OnPropertyChanged(nameof(SpotlightMaxResults));
        OnPropertyChanged(nameof(SpotlightShowPath));
        OnPropertyChanged(nameof(DockAtTop));
        OnPropertyChanged(nameof(DockIconSizePx));
        OnPropertyChanged(nameof(CornerDockSizePx));
        OnPropertyChanged(nameof(RadialShowCenterTitle));
        OnPropertyChanged(nameof(RadialHoverEmphasisPercent));
        OnPropertyChanged(nameof(RadialShowShortcutPills));
        OnPropertyChanged(nameof(ClassicCardHeightPx));
        OnPropertyChanged(nameof(ClassicShowFolderBadge));
        OnPropertyChanged(nameof(ClassicShowShortcutBadges));
        OnPropertyChanged(nameof(TileRandomColors));
        OnPropertyChanged(nameof(TileShowItemCount));
        OnPropertyChanged(nameof(TileSpacingPx));
        OnPropertyChanged(nameof(SpotlightWidthPx));
        OnPropertyChanged(nameof(SpotlightShowBadges));
        OnPropertyChanged(nameof(SpotlightSearchAllFolders));
        OnPropertyChanged(nameof(DockShowHints));
        OnPropertyChanged(nameof(DockSpacingPx));
        OnPropertyChanged(nameof(DockShowUtilityButtons));
        OnPropertyChanged(nameof(CornerDockOpacityPercent));
        OnPropertyChanged(nameof(CornerDockHoverGrowPx));
        OnPropertyChanged(nameof(CornerDockShowLabel));
        OnPropertyChanged(nameof(RadialHubSizePercent));
        OnPropertyChanged(nameof(RadialBorderWidthPercent));
        OnPropertyChanged(nameof(ClassicShowBreadcrumbs));
        OnPropertyChanged(nameof(ClassicCardCornerRadiusPx));
        OnPropertyChanged(nameof(ClassicLabelFontSize));
        OnPropertyChanged(nameof(TileCornerRadiusPx));
        OnPropertyChanged(nameof(TileShowShortcutKeys));
        OnPropertyChanged(nameof(TileLabelFontSize));
        OnPropertyChanged(nameof(SpotlightSearchFontSize));
        OnPropertyChanged(nameof(SpotlightResultFontSize));
        OnPropertyChanged(nameof(SpotlightUpperPosition));
        OnPropertyChanged(nameof(DockCornerRadiusPx));
        OnPropertyChanged(nameof(DockEdgeMarginPx));
        OnPropertyChanged(nameof(CornerDockBorderPercent));
        OnPropertyChanged(nameof(CornerDockIconSizePx));
        OnPropertyChanged(nameof(RadialSliceOpacityPercent));
        OnPropertyChanged(nameof(RadialLabelFontScalePercent));
        OnPropertyChanged(nameof(RadialShowPagination));
        OnPropertyChanged(nameof(RadialLabelMaxChars));
        OnPropertyChanged(nameof(ClassicCardSpacingPx));
        OnPropertyChanged(nameof(ClassicIconSizePx));
        OnPropertyChanged(nameof(ClassicShowSearchBox));
        OnPropertyChanged(nameof(ClassicLabelMaxLines));
        OnPropertyChanged(nameof(TileIconSizePx));
        OnPropertyChanged(nameof(TileShowSearchBox));
        OnPropertyChanged(nameof(TileShowTitle));
        OnPropertyChanged(nameof(TileBrightnessPercent));
        OnPropertyChanged(nameof(SpotlightRowPaddingPx));
        OnPropertyChanged(nameof(SpotlightIconSizePx));
        OnPropertyChanged(nameof(SpotlightShowHints));
        OnPropertyChanged(nameof(SpotlightCornerRadiusPx));
        OnPropertyChanged(nameof(SpotlightShowUtilityButtons));
        OnPropertyChanged(nameof(DockShowTooltips));
        OnPropertyChanged(nameof(DockPaddingPx));
        OnPropertyChanged(nameof(DockBorderWidthPercent));
        OnPropertyChanged(nameof(DockShowSeparator));
        OnPropertyChanged(nameof(CornerDockOffsetPx));
        OnPropertyChanged(nameof(CornerDockLabelMaxChars));
        OnPropertyChanged(nameof(CornerDockHideUntilHover));
        OnPropertyChanged(nameof(RadialIconTintOnHover));
        OnPropertyChanged(nameof(RadialLabelBackingPercent));
        OnPropertyChanged(nameof(ClassicHeaderCornerRadiusPx));
        OnPropertyChanged(nameof(ClassicShowHeaderButtons));
        OnPropertyChanged(nameof(ClassicCardBorderWidthPx));
        OnPropertyChanged(nameof(TileHeaderFontSize));
        OnPropertyChanged(nameof(TileShowHeaderButtons));
        OnPropertyChanged(nameof(SpotlightMaxListHeightPx));
        OnPropertyChanged(nameof(SpotlightBorderWidthPx));
        OnPropertyChanged(nameof(SpotlightShowSearchIcon));
        OnPropertyChanged(nameof(SpotlightPaddingPx));
        OnPropertyChanged(nameof(DockItemCornerRadiusPx));
        OnPropertyChanged(nameof(DockUtilitySizePx));
        OnPropertyChanged(nameof(CornerDockShowBorder));
        OnPropertyChanged(nameof(CornerDockFillColorHex));
        OnPropertyChanged(nameof(RememberLastFolder));
        OnPropertyChanged(nameof(ShowLaunchToast));
        OnPropertyChanged(nameof(UseNativeNotifications));
        OnPropertyChanged(nameof(BlockMenuInFullscreen));
        OnPropertyChanged(nameof(CloseOnFocusLoss));
        OnPropertyChanged(nameof(BackgroundColorHex));
        OnPropertyChanged(nameof(CarouselCardWidthPx));
        OnPropertyChanged(nameof(CarouselCardHeightPx));
        OnPropertyChanged(nameof(CarouselVisibleCards));
        OnPropertyChanged(nameof(CarouselCenterScalePercent));
        OnPropertyChanged(nameof(CarouselSpacingPx));
        OnPropertyChanged(nameof(CarouselCardCornerRadiusPx));
        OnPropertyChanged(nameof(CarouselSideOpacityPercent));
        OnPropertyChanged(nameof(CarouselAnimationMs));
        OnPropertyChanged(nameof(CarouselVerticalPositionPercent));
        OnPropertyChanged(nameof(CarouselShowLabels));
        OnPropertyChanged(nameof(CarouselUseTileColors));
        OnPropertyChanged(nameof(CarouselShowItemCount));
        OnPropertyChanged(nameof(RadialHubBorderWidthPercent));
        OnPropertyChanged(nameof(RadialHubOpacityPercent));
        OnPropertyChanged(nameof(ClassicContentMarginPx));
        OnPropertyChanged(nameof(TileContentMarginPx));
        OnPropertyChanged(nameof(SpotlightPlaceholderText));
        OnPropertyChanged(nameof(SpotlightAutoSelectFirst));
        OnPropertyChanged(nameof(DockShowScrollbar));
        OnPropertyChanged(nameof(CarouselFocusBorderPx));
        OnPropertyChanged(nameof(CarouselWrapAround));
        OnPropertyChanged(nameof(CarouselShowPosition));
        OnPropertyChanged(nameof(ToastDurationSeconds));
        OnPropertyChanged(nameof(ToastPosition));
        OnPropertyChanged(nameof(ToastWidthPx));
        OnPropertyChanged(nameof(ConfirmBeforeQuit));
        OnPropertyChanged(nameof(MenuOpenDelayMs));
        OnPropertyChanged(nameof(CornerDockFontSize));
        OnScaleEditScreenChanged(ScaleEditScreen);
        OnPropertyChanged(nameof(EnableFlickToLaunch));
        OnPropertyChanged(nameof(EnableCustomLayoutSizing));
        OnPropertyChanged(nameof(EnableTrackpadScrubbing));
        OnPropertyChanged(nameof(EnableGamepadRumble));
        OnPropertyChanged(nameof(EnableSplashImage));
        OnPropertyChanged(nameof(EnableSplashSound));
        OnPropertyChanged(nameof(EnableSplashAnimation));
        OnPropertyChanged(nameof(EnableSplashVideo));
        OnPropertyChanged(nameof(EnableMenuBackgroundSound));
        OnPropertyChanged(nameof(MenuBackgroundSoundPath));
        OnPropertyChanged(nameof(SplashVideoPath));
        OnPropertyChanged(nameof(ShowLoadingScreen));
        OnPropertyChanged(nameof(SelectedLoadingScreen));
        OnPropertyChanged(nameof(LoadingScreenSeconds));
        OnPropertyChanged(nameof(SelectedSplashAnimation));
        OnPropertyChanged(nameof(NavRightKey));
        OnPropertyChanged(nameof(NavLeftKey));
        OnPropertyChanged(nameof(NavDownKey));
        OnPropertyChanged(nameof(NavUpKey));
        OnPropertyChanged(nameof(NavConfirmKey));
        OnPropertyChanged(nameof(NavBackKey));
        OnPropertyChanged(nameof(NavCloseKey));
        OnPropertyChanged(nameof(NavTabKey));
        OnPropertyChanged(nameof(ShowDateAndTime));
        OnPropertyChanged(nameof(EnableOnScreenKeyboard));
        OnPropertyChanged(nameof(SelectedClockFormat));
        OnPropertyChanged(nameof(ClockScalePercent));
        OnPropertyChanged(nameof(HideTaskbarWhileMenuOpen));
        NotifyExtrasLoaded();
        OnPropertyChanged(nameof(InputHintsScalePercent));
        OnPropertyChanged(nameof(BatteryScalePercent));
        OnPropertyChanged(nameof(ChordButtonOptions));
        OnPropertyChanged(nameof(MouseChordFirstOptions));
        OnPropertyChanged(nameof(ControllerMenuChord));
        RefreshChordPickers();
        RefreshMouseChordPickers();
        NotifyLocalizedLabels();
        OnPropertyChanged(nameof(EffectivePreviewStyle));
        OnPropertyChanged(nameof(IsClassicPreview));
        OnPropertyChanged(nameof(IsRadialPreview));
        OnPropertyChanged(nameof(IsTilePreview));
        OnPropertyChanged(nameof(IsSpotlightPreview));
        OnPropertyChanged(nameof(IsDockPreview));
        OnPropertyChanged(nameof(LivePreviewHint));
        OnPropertyChanged(nameof(IsSpecificScreenSelected));
    }

    partial void OnSelectedNodeChanged(MenuNodeViewModel? value)
    {
        UpdateSelectedNodeErrors(ValidateCurrentTree());
        RefreshBuiltInItems();
        OnPropertyChanged(nameof(IsRootSelected));
        OnPropertyChanged(nameof(AddTargetLabel));
    }

    public string PredefinedShortcutsTitle => PredefinedShortcutCatalog.Title;
    private readonly IReadOnlyList<PredefinedShortcutGroup> _allShortcutGroups = PredefinedShortcutCatalog.Groups(Program.IsDevLaunch);

    [ObservableProperty]
    private string _shortcutSearchText = string.Empty;

    partial void OnShortcutSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(PredefinedShortcutGroups));
        OnPropertyChanged(nameof(HasNoShortcutMatches));
    }

    public IReadOnlyList<PredefinedShortcutGroup> PredefinedShortcutGroups
    {
        get
        {
            var q = ShortcutSearchText?.Trim();
            if (string.IsNullOrEmpty(q))
                return _allShortcutGroups;

            return _allShortcutGroups
                .Select(g => new PredefinedShortcutGroup(g.Title, g.Items.Where(i =>
                    i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    i.Keys.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    i.Description.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList()))
                .Where(g => g.Items.Count > 0)
                .ToList();
        }
    }

    public bool HasNoShortcutMatches => PredefinedShortcutGroups.Count == 0;

    [RelayCommand]
    private void UseMenuStyle(string? style)
    {
        if (Enum.TryParse<MenuStyleMode>(style, out var mode))
            MenuStyle = mode;
    }

    // ── I/O tab ──────────────────────────────────────────────────────────
    private IReadOnlyList<DeviceInfo> _displayInfos = Array.Empty<DeviceInfo>();

    public ObservableCollection<DeviceSectionViewModel> DeviceSections { get; } = new();
    public ObservableCollection<SystemInfoGroupViewModel> SystemInfoGroups { get; } = new();

    /// <summary>Plain-text copy of the system information (for bug reports).</summary>
    public string BuildSystemInfoText() =>
        string.Join(Environment.NewLine + Environment.NewLine, SystemInfoGroups.Select(g =>
            g.Title + Environment.NewLine + string.Join(Environment.NewLine, g.Items.Select(i => $"  {i.Label}: {i.Value}"))));

    private async Task LoadSystemInfoAsync()
    {
        if (_systemInfo is null)
            return;

        try
        {
            var entries = (await _systemInfo.GetInfoAsync()).ToList();
            if (_displayInfos.Count > 0)
            {
                entries.Insert(Math.Min(entries.Count, entries.FindLastIndex(e => e.Group == "Hardware") + 1),
                    new SystemInfoEntry("Hardware", "Displays", string.Join(" • ", _displayInfos.Select(d => $"{d.Name} ({d.Detail})"))));
            }

            SystemInfoGroups.Clear();
            foreach (var g in entries.GroupBy(e => e.Group))
                SystemInfoGroups.Add(new SystemInfoGroupViewModel(g.Key, g.ToList()));
        }
        catch (Exception ex)
        {
            DeviceStatus = $"System info failed: {ex.Message}";
        }
    }

    [ObservableProperty]
    private bool _isScanningDevices;

    [ObservableProperty]
    private string? _deviceStatus;

    [ObservableProperty]
    private int _outputVolumePercent = 50;

    private bool _suppressVolumeWrite;

    public bool SupportsVolumeControl => _devices?.SupportsVolumeControl == true;

    /// <summary>Called by the window with the screens Avalonia can see.</summary>
    public void SetDisplays(IEnumerable<DeviceInfo> displays)
    {
        _displayInfos = displays.ToList();
        RebuildSections(_lastScan);
    }

    private IReadOnlyList<DeviceInfo> _lastScan = Array.Empty<DeviceInfo>();

    private void RebuildSections(IReadOnlyList<DeviceInfo> scan)
    {
        _lastScan = scan;
        DeviceSections.Clear();

        DeviceSectionViewModel Section(string title, string empty, DeviceKind kind, IEnumerable<DeviceInfo> items) =>
            new(title, empty, kind, items.Where(d => d.Kind == kind).Select(d => new DeviceRowViewModel(d)).ToList());

        DeviceSections.Add(Section("Displays (output)", "No displays detected.", DeviceKind.Display, _displayInfos));
        DeviceSections.Add(Section("Audio outputs", "No audio output devices found.", DeviceKind.AudioOutput, scan));
        DeviceSections.Add(Section("Audio inputs", "No audio input devices found.", DeviceKind.AudioInput, scan));
        DeviceSections.Add(Section("Keyboards", "No keyboards found.", DeviceKind.Keyboard, scan));
        DeviceSections.Add(Section("Mice & pointing devices", "No mice found.", DeviceKind.Mouse, scan));
        DeviceSections.Add(Section("Game controllers", "No controllers connected.", DeviceKind.Controller, scan));
    }

    [RelayCommand]
    private async Task RefreshDevicesAsync()
    {
        if (_devices is null)
        {
            DeviceStatus = "Device detection is not available.";
            return;
        }

        IsScanningDevices = true;
        DeviceStatus = "Scanning devices…";
        try
        {
            await LoadSystemInfoAsync();
            var scan = await _devices.GetDevicesAsync();
            RebuildSections(scan);
            DeviceStatus = $"Found {scan.Count + _displayInfos.Count} devices.";

            if (_devices.SupportsVolumeControl && await _devices.GetOutputVolumeAsync() is { } vol)
            {
                _suppressVolumeWrite = true;
                OutputVolumePercent = vol;
                _suppressVolumeWrite = false;
            }
            OnPropertyChanged(nameof(SupportsVolumeControl));
        }
        catch (Exception ex)
        {
            DeviceStatus = $"Scan failed: {ex.Message}";
        }
        finally
        {
            IsScanningDevices = false;
        }
    }

    partial void OnOutputVolumePercentChanged(int value)
    {
        if (_suppressVolumeWrite || _devices is null)
            return;
        _ = _devices.SetOutputVolumeAsync(value);
    }

    [RelayCommand]
    private async Task SetDefaultAudioAsync(DeviceRowViewModel? row)
    {
        if (row is null || _devices is null)
            return;

        var result = await _devices.SetDefaultAudioDeviceAsync(row.Kind, row.Info.Id);
        DeviceStatus = result.Success ? $"Default set to {row.Name}." : result.ErrorMessage;
        if (result.Success)
            await RefreshDevicesAsync();
    }

    [RelayCommand]
    private async Task ToggleMicMuteAsync()
    {
        if (_devices is null)
            return;
        var result = await _devices.ToggleMicMuteAsync();
        DeviceStatus = result.Success ? "Microphone mute toggled." : result.ErrorMessage;
    }

    [RelayCommand]
    private void OpenOsSettingsFor(DeviceSectionViewModel? section)
    {
        if (section is null || _devices is null)
            return;
        var result = _devices.OpenOsSettings(section.Kind);
        DeviceStatus = result.Success ? "Opened the system settings." : result.ErrorMessage;
    }

    [RelayCommand]
    private void TestRumble()
    {
        if (_gamepadService is null)
            return;
        _gamepadService.Rumble(0.7f, 350);
        DeviceStatus = "Sent a rumble pulse to the active controller.";
    }

    [RelayCommand]
    private void UseDisplayAsTarget(DeviceRowViewModel? row)
    {
        if (row is null)
            return;
        ScreenMode = ScreenPreference.SpecificScreen;
        if (!AvailableScreens.Contains(row.Name))
            AvailableScreens.Add(row.Name);
        PreferredScreenName = row.Name;
        DeviceStatus = $"Menus will open on {row.Name}. Remember to Save.";
    }

    [RelayCommand]
    private void EditScaleForDisplay(DeviceRowViewModel? row)
    {
        if (row is null)
            return;
        SaveScalePerScreen = true;
        if (!AvailableScreens.Contains(row.Name))
            AvailableScreens.Add(row.Name);
        ScaleEditScreen = row.Name;
        DeviceStatus = $"Edit the scale for {row.Name} in Appearance & Fonts → UI scale.";
    }

    public bool IsRootSelected => SelectedNode is null;

    /// <summary>Where the next Add button will create its item.</summary>
    public string AddTargetLabel => SelectedNode is null
        ? "New items are added to: Root"
        : SelectedNode.IsCategory
            ? $"New items are added inside: {SelectedNode.Name}"
            : $"New items are added next to: {SelectedNode.Name}";

    [RelayCommand]
    private void SelectRoot() => SelectedNode = null;
    partial void OnMenuStyleChanged(MenuStyleMode value)
    {
        foreach (var t in SystemCategoryToggles)
            t.RefreshThemeState();
        OnPropertyChanged(nameof(SelectedThemeName));
        if (MenuOrderPerTheme)
            RescopeOrder();
        MarkDirty();
        RefreshValidationAndPreview();
    }

    partial void OnMenuOrderPerThemeChanged(bool value)
    {
        RescopeOrder();
        MarkDirty();
        RefreshValidationAndPreview();
    }

    /// <summary>Stores the order currently shown under its scope, then shows the order of the new scope (global or the chosen theme).</summary>
    private void RescopeOrder()
    {
        if (TopLevelNodes.Count == 0)
            return;

        var committed = MenuOrderService.Extract(BuildTreeRoot());
        if (_orderScopeKey is null)
            _globalOrders = committed;
        else
            _styleOrders[_orderScopeKey] = committed;

        _orderScopeKey = MenuOrderPerTheme ? MenuOrderService.StyleKey(MenuStyle) : null;
        var model = BuildCurrentConfig();
        var order = _orderScopeKey is null
            ? _globalOrders
            : (_styleOrders.TryGetValue(_orderScopeKey, out var own) ? own : _globalOrders);
        MenuOrderService.Apply(model.Root, order);
        foreach (var profile in model.Profiles)
            MenuOrderService.Apply(profile.Root, order);
        ReloadKeepingSelection(model, SelectedNode?.Id);
    }
    partial void OnThemeChanged(ThemePreference value) { ThemeService.ApplyTheme(value, AccentColorHex); ApplyLiveAccessibilityAndFonts(); MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnAccentColorHexChanged(string? value) { ThemeService.ApplyAccentColor(value); ApplyLiveAccessibilityAndFonts(); MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowCornerDocksChanged(bool value) => MarkDirty();
    partial void OnTopLeftNodeChanged(CornerNodeOption? value) => MarkDirty();
    partial void OnTopRightNodeChanged(CornerNodeOption? value) => MarkDirty();
    partial void OnBottomLeftNodeChanged(CornerNodeOption? value) => MarkDirty();
    partial void OnBottomRightNodeChanged(CornerNodeOption? value) => MarkDirty();
    partial void OnRunInBackgroundChanged(bool value) => MarkDirty();
    partial void OnOpenMenuShortcutChanged(string? value) => MarkDirty();
    partial void OnEnableSmartProfilesChanged(bool value) => MarkDirty();
    partial void OnSelectedLanguageChanged(LanguageOption? value)
    {
        if (value is null)
            return;
        AppStrings.SetLanguage(value.Code);
        NotifyLocalizedLabels();
        ApplyLiveAccessibilityAndFonts();
        MarkDirty();
        RefreshValidationAndPreview();
    }

    partial void OnActiveEditingProfileChanging(ProfileSlot? oldValue, ProfileSlot? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.Root = BuildTreeRoot();
        }
    }

    partial void OnActiveEditingProfileChanged(ProfileSlot? value)
    {
        if (value is not null)
            LoadNodesIntoTree(value.Root);
    }

    private void NotifyLocalizedLabels()
    {
        OnPropertyChanged(nameof(MenuEditorTabTitle));
        OnPropertyChanged(nameof(SettingsTabTitle));
        OnPropertyChanged(nameof(SaveChangesLabel));
        OnPropertyChanged(nameof(CancelLabel));
        OnPropertyChanged(nameof(HelpLabel));
        OnPropertyChanged(nameof(LivePreviewTitle));
        OnPropertyChanged(nameof(SmartProfilesTitle));
    }
    partial void OnOpacityPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnBlurStrengthPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnStartWithSystemChanged(bool value) => MarkDirty();
    partial void OnScreenModeChanged(ScreenPreference value) => MarkDirty();
    partial void OnPreferredScreenNameChanged(string? value) { if (!_rebuildingOptions) MarkDirty(); }
    partial void OnHitTargetSizePxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnHoverDelayMsChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDwellToClickChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnEnableGamepadChanged(bool value) => MarkDirty();
    partial void OnOpenMenuWithControllerChanged(bool value) => MarkDirty();
    partial void OnEnableTriggerWizardChanged(bool value) => MarkDirty();
    partial void OnReduceAnimationChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowPowerMenuChanged(bool value) { MarkDirty(); SyncSystemPlaceholder("power", value); RefreshValidationAndPreview(); }
    partial void OnAutoCloseSecondsChanged(int value) => MarkDirty();
    partial void OnEnableSoundFeedbackChanged(bool value) => MarkDirty();
    partial void OnSnapCursorToCenterChanged(bool value) => MarkDirty();
    partial void OnUiScalePercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowRecentMenuChanged(bool value) { MarkDirty(); SyncSystemPlaceholder("recent", value); RefreshValidationAndPreview(); }
    partial void OnShowMediaControlsChanged(bool value) { MarkDirty(); SyncSystemPlaceholder("media", value); RefreshValidationAndPreview(); }
    partial void OnShowRunningAppsChanged(bool value) { MarkDirty(); SyncSystemPlaceholder("running", value); RefreshValidationAndPreview(); }
    partial void OnShowTimerMenuChanged(bool value) { MarkDirty(); SyncSystemPlaceholder("timer", value); RefreshValidationAndPreview(); }
    partial void OnShowFocusMenuChanged(bool value) { MarkDirty(); SyncSystemPlaceholder("focus", value); RefreshValidationAndPreview(); }
    partial void OnShowDeviceSwitcherMenuChanged(bool value) { MarkDirty(); SyncSystemPlaceholder("devices", value); RefreshValidationAndPreview(); }
    partial void OnEnableCustomRingGeometryChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnEnglishFontFamilyChanged(string value) { MarkDirty(); ApplyLiveAccessibilityAndFonts(); }
    partial void OnPersianFontFamilyChanged(string value) { MarkDirty(); ApplyLiveAccessibilityAndFonts(); }
    partial void OnAlwaysOnTopChanged(bool value) => MarkDirty();
    partial void OnActivationFallbackChanged(ActivationFallbackMode value) => MarkDirty();
    partial void OnWarnOnFullscreenGameChanged(bool value) => MarkDirty();
    partial void OnEnableGamepadMouseChanged(bool value) => MarkDirty();
    partial void OnGamepadMouseToggleChordChanged(string value)
    {
        MarkDirty();
        if (!_syncingMouseChordPickers)
            RefreshMouseChordPickers();
    }

    // Gamepad-mouse toggle chord: same picker idea as the menu chord (button names follow the controller profile).
    private bool _syncingMouseChordPickers;
    public IReadOnlyList<string> MouseChordFirstOptions => ControllerButtonLabels.OptionsFor(ActiveControllerProfileKey).Skip(1).ToList();
    [ObservableProperty] private string _mouseChordButton1 = ControllerButtonLabels.LabelOfKey("Back", "Xbox");
    [ObservableProperty] private string _mouseChordButton2 = ControllerButtonLabels.LabelOfKey("Start", "Xbox");

    partial void OnMouseChordButton1Changed(string value) => ApplyMouseChordPickers();
    partial void OnMouseChordButton2Changed(string value) => ApplyMouseChordPickers();

    private void ApplyMouseChordPickers()
    {
        if (_syncingMouseChordPickers)
            return;
        _syncingMouseChordPickers = true;
        try
        {
            var first = ControllerButtonLabels.KeyFor(MouseChordButton1, ActiveControllerProfileKey);
            var second = ControllerButtonLabels.KeyFor(MouseChordButton2, ActiveControllerProfileKey);
            var joined = ControllerButtonLabels.JoinChord(first, second);
            // The toggle chord can never be empty, otherwise gamepad mouse mode could not be entered or left.
            GamepadMouseToggleChord = string.IsNullOrWhiteSpace(joined) ? "Back+Start" : joined;
        }
        finally
        {
            _syncingMouseChordPickers = false;
        }
    }

    private void RefreshMouseChordPickers()
    {
        _syncingMouseChordPickers = true;
        try
        {
            var (first, second) = ControllerButtonLabels.SplitChord(GamepadMouseToggleChord);
            if (string.IsNullOrWhiteSpace(first))
                first = "Back";
            MouseChordButton1 = ControllerButtonLabels.LabelOfKey(first, ActiveControllerProfileKey);
            MouseChordButton2 = ControllerButtonLabels.LabelOfKey(second, ActiveControllerProfileKey);
        }
        finally
        {
            _syncingMouseChordPickers = false;
        }
    }
    partial void OnGamepadMouseStickChanged(GamepadStickChoice value) => MarkDirty();
    partial void OnGamepadMouseSensitivityChanged(double value) => MarkDirty();
    partial void OnGamepadMouseDeadZoneChanged(double value) => MarkDirty();
    partial void OnGamepadMouseAccelerationChanged(double value) => MarkDirty();
    partial void OnGamepadMouseScrollSpeedChanged(int value) => MarkDirty();
    partial void OnGamepadMouseInvertYChanged(bool value) => MarkDirty();
    partial void OnGamepadMouseDpadArrowsChanged(bool value) => MarkDirty();
    partial void OnGamepadMouseAlwaysOnChanged(bool value) => MarkDirty();
    partial void OnShowProtonDbBadgesChanged(bool value) => MarkDirty();
    partial void OnEnableTouchpadMouseChanged(bool value) => MarkDirty();
    partial void OnTouchpadMouseSensitivityChanged(double value) => MarkDirty();
    partial void OnTouchpadTapToClickChanged(bool value) => MarkDirty();
    partial void OnTouchpadTwoFingerRightClickChanged(bool value) => MarkDirty();
    partial void OnTouchpadPressRightSideChanged(bool value) => MarkDirty();
    partial void OnGamepadMouseExceptProgramsChanged(string value) => MarkDirty();
    partial void OnOskLayoutChanged(string value) => MarkDirty();
    partial void OnHighContrastThemeChanged(bool value) { MarkDirty(); ApplyLiveAccessibilityAndFonts(); }
    partial void OnColorBlindAccentChanged(ColorBlindAccentPreset value) { MarkDirty(); ApplyLiveAccessibilityAndFonts(); }
    partial void OnFontScalePercentChanged(int value) { MarkDirty(); ApplyLiveAccessibilityAndFonts(); }

    private void ApplyLiveAccessibilityAndFonts() =>
        ThemeService.ApplyAccessibilityAndFonts(
            SelectedLanguage?.Code,
            EnglishFontFamily,
            PersianFontFamily,
            FontScalePercent,
            HighContrastTheme,
            ColorBlindAccent,
            AccentColorHex,
            BackgroundColorHex);
    partial void OnSoundVolumePercentChanged(int value) => MarkDirty();
    partial void OnEnableNarrationChanged(bool value) => MarkDirty();
    [ObservableProperty] private bool _autoInstallUpdates;
    partial void OnAutoInstallUpdatesChanged(bool value) => MarkDirty();
    partial void OnCheckUpdatesOnStartupChanged(bool value) => MarkDirty();
    partial void OnUpdateCheckUrlChanged(string value) => MarkDirty();
    partial void OnLogLevelChanged(DiagnosticLogLevel value) => MarkDirty();
    partial void OnDevModeEnabledChanged(bool value) { MarkDirty(); OnPropertyChanged(nameof(IsDevLogsVisible)); }
    partial void OnPublishOsChanged(string value) => MarkDirty();
    partial void OnPublishCpuChanged(string value) => MarkDirty();
    partial void OnPublishOutputFolderChanged(string value) => MarkDirty();
    partial void OnPublishSelfContainedChanged(bool value) => MarkDirty();
    partial void OnConfirmationImageAssetChanged(string value) { if (!_rebuildingOptions) MarkDirty(); }
    partial void OnConfirmationSoundAssetChanged(string value) { if (!_rebuildingOptions) MarkDirty(); }
    partial void OnShowInTaskbarChanged(bool value)
    {
        MarkDirty();
        var windows = (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)
            ?.Windows
            .Where(w => w is Views.ManageWindow or Views.HelpWindow or Views.ClassicMenuWindow)
            .ToArray() ?? [];
        WindowFocusHelper.ApplyTaskbarVisibility(value, windows);
    }
    partial void OnShowInStatusBarChanged(bool value)
    {
        MarkDirty();
        TrayIconService.Current?.SetVisible(Avalonia.Application.Current, value);
    }

    [RelayCommand]
    public void RefreshDevLogs()
    {
        DevLogsText = _crashLog?.ReadLogTail(250) ?? "No log service attached.";
    }

    [RelayCommand]
    public void RefreshPermissions()
    {
        PermissionItems.Clear();
        if (_permissions is not null)
        {
            foreach (var item in _permissions.CheckAll())
                PermissionItems.Add(item);
        }
        _ = RefreshOverlayStatusAsync();
    }

    public void OpenPermissionSettings(string? target) => _permissions?.OpenSystemSettings(target);

    [RelayCommand]
    public async Task RefreshOverlayStatusAsync()
    {
        if (_overlaySetup is null)
        {
            OverlayStateLabel = "Unavailable";
            OverlaySummary = "Overlay service is not registered.";
            return;
        }

        var status = await Task.Run(() => _overlaySetup.GetStatusAsync());
        OverlayStateLabel = status.StateLabel;
        OverlaySummary = status.Summary;
        OverlayPlatformDetail = status.PlatformDetail;
        OverlayNextStep = status.NextStep;
        OverlayFlatpakOverrideCommand = status.FlatpakOverrideCommand;
        OverlayErrorCause = null;
    }

    public Task<OverlayConsentPreview?> GetOverlayApplyConsentAsync() =>
        _overlaySetup is null
            ? Task.FromResult<OverlayConsentPreview?>(null)
            : Task.Run<OverlayConsentPreview?>(() => _overlaySetup.GetApplyConsentPreviewAsync());

    public async Task ApplyOverlayWithSelfTestAsync()
    {
        if (_overlaySetup is null || IsOverlayBusy)
            return;

        IsOverlayBusy = true;
        OverlayErrorCause = null;
        OverlayProgressText = "Backing up and applying overlay setup...";
        try
        {
            var res = await Task.Run(() => _overlaySetup.ApplyAsync());
            if (!res.Success)
            {
                OverlayStateLabel = res.NewState.ToString();
                OverlaySummary = res.Message;
                OverlayErrorCause = res.ErrorCause;
                OverlayNextStep = res.NextStep;
                return;
            }

            OverlayProgressText = "Running automatic fullscreen overlay self-test...";
            var report = await _overlaySetup.SelfTestAsync(_overlayTestHost);
            await RefreshOverlayStatusAsync();

            if (!report.OverallPassed)
            {
                OverlayErrorCause = "Self-test did not pass all checks. Open 'View log' or the self-test report for details.";
            }
        }
        catch (Exception ex)
        {
            OverlayErrorCause = ex.Message;
            OverlayNextStep = "Open 'View log' for details and try again.";
        }
        finally
        {
            IsOverlayBusy = false;
            OverlayProgressText = string.Empty;
        }
    }

    [RelayCommand]
    public async Task RemoveOverlayAsync()
    {
        if (_overlaySetup is null || IsOverlayBusy)
            return;

        IsOverlayBusy = true;
        OverlayErrorCause = null;
        OverlayProgressText = "Restoring backups and removing overlay setup...";
        try
        {
            var res = await Task.Run(() => _overlaySetup.RemoveAsync());
            if (!res.Success)
            {
                OverlayErrorCause = res.ErrorCause;
                OverlayNextStep = res.NextStep;
            }
            await RefreshOverlayStatusAsync();
        }
        catch (Exception ex)
        {
            OverlayErrorCause = ex.Message;
            OverlayNextStep = "Open 'View log' for details.";
        }
        finally
        {
            IsOverlayBusy = false;
            OverlayProgressText = string.Empty;
        }
    }

    [RelayCommand]
    public async Task RunOverlaySelfTestAsync()
    {
        if (_overlaySetup is null || IsOverlayBusy)
            return;

        IsOverlayBusy = true;
        OverlayErrorCause = null;
        OverlayProgressText = "Running fullscreen overlay self-test...";
        try
        {
            var report = await _overlaySetup.SelfTestAsync(_overlayTestHost);
            await RefreshOverlayStatusAsync();
            OverlaySummary = report.OverallPassed
                ? $"Self-test passed ({report.Checks.Count} checks, {report.TotalDurationMs} ms)."
                : $"Self-test found issues ({report.Checks.Count(c => !c.Passed)} failed).";
        }
        catch (Exception ex)
        {
            OverlayErrorCause = ex.Message;
        }
        finally
        {
            IsOverlayBusy = false;
            OverlayProgressText = string.Empty;
        }
    }

    public Task<string> ReadOverlayScriptAsync() =>
        _overlaySetup is null ? Task.FromResult("Overlay service unavailable.") : Task.Run(() => _overlaySetup.ReadScriptAsync());

    public Task<string> ReadOverlayLogAsync() =>
        _overlaySetup is null ? Task.FromResult("Overlay service unavailable.") : Task.Run(() => _overlaySetup.ReadLogAsync());

    public async Task CheckGameExeAsync(string exePath)
    {
        if (_overlaySetup is null) return;
        var res = await Task.Run(() => _overlaySetup.CheckGameExeAsync(exePath));
        if (res is null)
        {
            OverlayGameCheckSummary = "No game compatibility check available on this OS.";
            OverlayCanRemoveGameCompatFlags = false;
            OverlayCheckedGameExePath = null;
            return;
        }
        OverlayCheckedGameExePath = res.ExePath;
        OverlayGameCheckSummary = res.Summary;
        OverlayCanRemoveGameCompatFlags = res.CanRemoveWithConsent;
    }

    public async Task RemoveCheckedGameCompatFlagsAsync()
    {
        if (_overlaySetup is null || string.IsNullOrWhiteSpace(OverlayCheckedGameExePath))
            return;
        var res = await Task.Run(() => _overlaySetup.RemoveGameCompatFlagsAsync(OverlayCheckedGameExePath));
        OverlayGameCheckSummary = res.Message;
        OverlayCanRemoveGameCompatFlags = false;
    }

    [RelayCommand]
    public async Task RunFocusSelfTestAsync()
    {
        if (_focusManager is null)
        {
            FocusLastTestSummary = "Focus manager unavailable.";
            return;
        }
        var report = await Task.Run(() => FocusSelfTestService.RunHeadless(_focusManager, _platform.GetAppDataDirectory()));
        FocusLastTestSummary = report.OverallPassed
            ? $"Passed ({report.Scenarios.Count} scenarios, {report.TotalDurationMs} ms)"
            : $"Failed ({report.Scenarios.Count(s => !s.Passed)} failed, {report.TotalDurationMs} ms)";
    }

    public OverlayConsentPreview? GetKwinFocusHelperConsent() =>
        _kwinHelper?.GetInstallConsentPreview();

    public async Task InstallKwinFocusHelperAsync()
    {
        if (_kwinHelper is null) return;
        var res = await Task.Run(() => _kwinHelper.InstallAsync());
        IsKwinFocusHelperInstalled = _kwinHelper.IsInstalled();
        FocusLastTestSummary = res.Message;
    }

    [RelayCommand]
    public async Task UninstallKwinFocusHelperAsync()
    {
        if (_kwinHelper is null) return;
        var res = await Task.Run(() => _kwinHelper.UninstallAsync());
        IsKwinFocusHelperInstalled = _kwinHelper.IsInstalled();
        FocusLastTestSummary = res.Message;
    }

    public string CurrentVersionText => "Current version: " + UpdateCheckService.GetCurrentVersion();

    private UpdateCheckResult? _lastUpdate;

    [ObservableProperty] private bool _hasInstallableUpdate;

    [RelayCommand]
    private async Task InstallUpdateAsync()
    {
        if (_lastUpdate is not null && Services.AppCoordinator.UpdateInstallHandler is { } handler)
            await handler(_lastUpdate);
    }

    public string ConfigFilePath => _platform.GetConfigFilePath();

    private static readonly TimeSpan UpdateCheckCooldown = TimeSpan.FromHours(1);

    private string UpdateStampPath => Path.Combine(Path.GetDirectoryName(_platform.GetConfigFilePath()) ?? Path.GetTempPath(), "last-update-check.txt");

    /// <summary>False for an hour after a check found the app up to date.</summary>
    [ObservableProperty] private bool _canCheckUpdates = true;

    private DateTime? ReadUpToDateStamp()
    {
        try
        {
            if (File.Exists(UpdateStampPath) && long.TryParse(File.ReadAllText(UpdateStampPath).Trim(), out var ticks))
                return new DateTime(ticks, DateTimeKind.Utc);
        }
        catch { }
        return null;
    }

    private void RefreshUpdateCooldown()
    {
        var stamp = ReadUpToDateStamp();
        var remaining = stamp is null ? TimeSpan.Zero : stamp.Value + UpdateCheckCooldown - DateTime.UtcNow;
        CanCheckUpdates = remaining <= TimeSpan.Zero;
        if (remaining > TimeSpan.Zero)
        {
            UpdateStatusText = $"Up to date ({UpdateCheckService.GetCurrentVersion()}). You can check again in {Math.Ceiling(remaining.TotalMinutes)} min.";
            _ = Task.Delay(remaining + TimeSpan.FromSeconds(1)).ContinueWith(_ =>
                Avalonia.Threading.Dispatcher.UIThread.Post(() => { CanCheckUpdates = true; }));
        }
    }

    [RelayCommand]
    private async Task CheckUpdatesNowAsync()
    {
        if (ReadUpToDateStamp() is { } last && DateTime.UtcNow - last < UpdateCheckCooldown)
        {
            RefreshUpdateCooldown();
            return;
        }

        if (_updateCheck is null)
        {
            UpdateStatusText = "Update service unavailable.";
            return;
        }
        UpdateStatusText = "Checking for updates...";
        var res = await _updateCheck.CheckForUpdatesAsync(UpdateCheckUrl);
        if (!string.IsNullOrWhiteSpace(res.ErrorMessage))
        {
            UpdateStatusText = $"Check failed: {res.ErrorMessage}";
            UpdateReleaseUrl = null;
        }
        else if (res.IsUpdateAvailable)
        {
            UpdateStatusText = $"Update available: {res.LatestVersion} (current: {res.CurrentVersion})";
            UpdateReleaseUrl = res.ReleaseUrl;
            _lastUpdate = res;
            HasInstallableUpdate = true;
        }
        else
        {
            UpdateReleaseUrl = res.ReleaseUrl;
            try { File.WriteAllText(UpdateStampPath, DateTime.UtcNow.Ticks.ToString()); } catch { }
            RefreshUpdateCooldown();
        }
    }

    [RelayCommand]
    private void ClearLogs()
    {
        _crashLog?.ClearLogs();
    }

    public string? ExportDiagnostics(string zipPath) => _crashLog?.ExportDiagnosticsZip(zipPath);
    public ICrashLogService? CrashLogService => _crashLog;
    partial void OnRingThicknessScalePercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRingGapPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSliceSpacingDegreesChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnUseGlassGradientStyleChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnBackgroundColorHexChanged(string? value)
    {
        ApplyLiveAccessibilityAndFonts();
        OnPropertyChanged(nameof(BackgroundColorValue));
        OnPropertyChanged(nameof(BackgroundSwatchBrush));
        OnPropertyChanged(nameof(HasBackgroundColor));
        OnPropertyChanged(nameof(BackgroundRed));
        OnPropertyChanged(nameof(BackgroundGreen));
        OnPropertyChanged(nameof(BackgroundBlue));
        MarkDirty();
        RefreshValidationAndPreview();
    }

    /// <summary>Bridge between the hex text box and the color picker.</summary>
    public Avalonia.Media.Color BackgroundColorValue
    {
        get => Avalonia.Media.Color.TryParse(BackgroundColorHex?.Trim() ?? string.Empty, out var c) ? c : Avalonia.Media.Color.Parse("#23262B");
        set
        {
            var hex = $"#{value.R:X2}{value.G:X2}{value.B:X2}";
            if (!string.Equals(BackgroundColorHex, hex, StringComparison.OrdinalIgnoreCase))
                BackgroundColorHex = hex;
        }
    }

    [RelayCommand]
    private void ResetBackgroundColor() => BackgroundColorHex = null;

    public IReadOnlyList<string> BackgroundPresets { get; } =
    [
        "#000000", "#101418", "#1E2128", "#23262B", "#2B2B2B", "#1B2A41", "#16324F", "#0F3D3E",
        "#2D1B3D", "#3B1F2B", "#3E2F1C", "#1F3A2A", "#F5F3EE", "#FFFFFF", "#E8EEF7", "#EAF4EA",
        "#FFF4E5", "#F3E8FF", "#FDE8EC", "#E3E8EC"
    ];

    [RelayCommand]
    private void SelectBackgroundPreset(string? hex)
    {
        if (!string.IsNullOrWhiteSpace(hex))
            BackgroundColorHex = hex;
    }

    public Avalonia.Media.IBrush BackgroundSwatchBrush => string.IsNullOrWhiteSpace(BackgroundColorHex)
        ? new Avalonia.Media.SolidColorBrush(Avalonia.Media.Colors.Transparent)
        : new Avalonia.Media.SolidColorBrush(BackgroundColorValue);

    public bool HasBackgroundColor => !string.IsNullOrWhiteSpace(BackgroundColorHex);

    public int BackgroundRed
    {
        get => BackgroundColorValue.R;
        set => SetBackgroundChannel(r: (byte)Math.Clamp(value, 0, 255));
    }

    public int BackgroundGreen
    {
        get => BackgroundColorValue.G;
        set => SetBackgroundChannel(g: (byte)Math.Clamp(value, 0, 255));
    }

    public int BackgroundBlue
    {
        get => BackgroundColorValue.B;
        set => SetBackgroundChannel(b: (byte)Math.Clamp(value, 0, 255));
    }

    private void SetBackgroundChannel(byte? r = null, byte? g = null, byte? b = null)
    {
        var c = BackgroundColorValue;
        BackgroundColorValue = Avalonia.Media.Color.FromRgb(r ?? c.R, g ?? c.G, b ?? c.B);
    }

    partial void OnShrinkDeepRingsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialIconScalePercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialLabelsOnHoverOnlyChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileOpenFoldersInNewPageChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileScalePercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicCardWidthPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicSearchSubfoldersChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightMaxResultsChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightShowPathChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockAtTopChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockIconSizePxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockSizePxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialShowCenterTitleChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialHoverEmphasisPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialShowShortcutPillsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicCardHeightPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicShowFolderBadgeChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicShowShortcutBadgesChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileRandomColorsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileShowItemCountChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileSpacingPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightWidthPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightShowBadgesChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightSearchAllFoldersChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockShowHintsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockSpacingPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockShowUtilityButtonsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockOpacityPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockHoverGrowPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockShowLabelChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialHubSizePercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialBorderWidthPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicShowBreadcrumbsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicCardCornerRadiusPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicLabelFontSizeChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileCornerRadiusPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileShowShortcutKeysChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileLabelFontSizeChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightSearchFontSizeChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightResultFontSizeChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightUpperPositionChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockCornerRadiusPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockEdgeMarginPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockBorderPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockIconSizePxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialSliceOpacityPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialLabelFontScalePercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialShowPaginationChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialLabelMaxCharsChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicCardSpacingPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicIconSizePxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicShowSearchBoxChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicLabelMaxLinesChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileIconSizePxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileShowSearchBoxChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileShowTitleChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileBrightnessPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightRowPaddingPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightIconSizePxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightShowHintsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightCornerRadiusPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightShowUtilityButtonsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockShowTooltipsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockPaddingPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockBorderWidthPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockShowSeparatorChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockOffsetPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockLabelMaxCharsChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockHideUntilHoverChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialIconTintOnHoverChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialLabelBackingPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicHeaderCornerRadiusPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicShowHeaderButtonsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicCardBorderWidthPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileHeaderFontSizeChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileShowHeaderButtonsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightMaxListHeightPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightBorderWidthPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightShowSearchIconChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightPaddingPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockItemCornerRadiusPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockUtilitySizePxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockShowBorderChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockFillColorHexChanged(string? value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRememberLastFolderChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowLaunchToastChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnUseNativeNotificationsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnBlockMenuInFullscreenChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCloseOnFocusLossChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselCardWidthPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselCardHeightPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselVisibleCardsChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselCenterScalePercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselSpacingPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselCardCornerRadiusPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselSideOpacityPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselAnimationMsChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselVerticalPositionPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselShowLabelsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselUseTileColorsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselShowItemCountChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialHubBorderWidthPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRadialHubOpacityPercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnClassicContentMarginPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnTileContentMarginPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightPlaceholderTextChanged(string? value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSpotlightAutoSelectFirstChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDockShowScrollbarChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselFocusBorderPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselWrapAroundChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCarouselShowPositionChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnToastDurationSecondsChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnToastPositionChanged(ScreenCorner value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnToastWidthPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnConfirmBeforeQuitChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnMenuOpenDelayMsChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnCornerDockFontSizeChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnEnableFlickToLaunchChanged(bool value) => MarkDirty();
    partial void OnEnableCustomLayoutSizingChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnEnableTrackpadScrubbingChanged(bool value) => MarkDirty();
    partial void OnEnableGamepadRumbleChanged(bool value) => MarkDirty();
    partial void OnEnableSplashImageChanged(bool value) => MarkDirty();
    partial void OnEnableSplashSoundChanged(bool value) => MarkDirty();
    partial void OnEnableSplashAnimationChanged(bool value) => MarkDirty();
    partial void OnSelectedSplashAnimationChanged(SplashAnimationInfo value) => MarkDirty();
    partial void OnNavRightKeyChanged(string value) => MarkDirty();
    partial void OnNavLeftKeyChanged(string value) => MarkDirty();
    partial void OnNavDownKeyChanged(string value) => MarkDirty();
    partial void OnNavUpKeyChanged(string value) => MarkDirty();
    partial void OnNavConfirmKeyChanged(string value) => MarkDirty();
    partial void OnNavBackKeyChanged(string value) => MarkDirty();
    partial void OnNavCloseKeyChanged(string value) => MarkDirty();
    partial void OnNavTabKeyChanged(string value) => MarkDirty();
    partial void OnShowDateAndTimeChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); RefreshPreviewClock(); }
    [ObservableProperty] private bool _enableOnScreenKeyboard = true;
    partial void OnEnableOnScreenKeyboardChanged(bool value) => MarkDirty();
    public IReadOnlyList<ClockFormatItem> ClockFormatItems => ClockFormats.All;
    [ObservableProperty] private ClockFormatItem _selectedClockFormat = ClockFormats.All[0];
    partial void OnSelectedClockFormatChanged(ClockFormatItem value) { MarkDirty(); RefreshPreviewClock(); }

    // The Live preview shows the date and time badge the way the chosen style will write it (when it is on for the theme in use).
    public bool PreviewClockVisible => ShowDateAndTime && !IsHiddenInTheme("clock");
    public string PreviewClockText => ClockFormats.Format(DateTime.Now, SelectedClockFormat?.Value ?? ClockFormat.Full, compact: false);
    public double PreviewClockFontSize => Math.Round(11 * Math.Clamp(ClockScalePercent, 50, 250) / 100.0, 1);

    public void RefreshPreviewClock()
    {
        OnPropertyChanged(nameof(PreviewClockVisible));
        OnPropertyChanged(nameof(PreviewClockText));
        OnPropertyChanged(nameof(PreviewClockFontSize));
    }
    partial void OnClockScalePercentChanged(int value) { MarkDirty(); RefreshPreviewClock(); }

    [RelayCommand]
    private void ResetNavigationKeys()
    {
        NavUpKey = "Up";
        NavDownKey = "Down";
        NavLeftKey = "Left";
        NavRightKey = "Right";
        NavConfirmKey = "Enter";
        NavBackKey = "Backspace";
        NavCloseKey = "Escape";
        NavTabKey = "Tab";
    }

    private void SubscribeTree(MenuNodeViewModel node)
    {
        node.PropertyChanged += OnNodePropertyChanged;
        foreach (var child in node.Children)
            SubscribeTree(child);
    }

    private void UnsubscribeAll(IEnumerable<MenuNodeViewModel> nodes)
    {
        foreach (var node in nodes)
        {
            node.PropertyChanged -= OnNodePropertyChanged;
            UnsubscribeAll(node.Children);
        }
    }

    private void OnNodePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MenuNodeViewModel.IsExpanded) or nameof(MenuNodeViewModel.HasValidationError))
            return;

        MarkDirty();
        RefreshValidationAndPreview();
    }

    private string? _savedSnapshot;

    private string? SnapshotNow()
    {
        try { return System.Text.Json.JsonSerializer.Serialize(BuildCurrentConfig()); }
        catch { return null; }
    }

    private void TakeSavedSnapshot() => _savedSnapshot = SnapshotNow();

    /// <summary>
    /// True only when what is on screen differs from what was last saved. Controls that tidy their own value after the page opens
    /// (clamping a slider, filling a list) flag a change without the person editing anything; those do not count.
    /// </summary>
    public bool HasRealUnsavedChanges()
    {
        if (!HasUnsavedChanges)
            return false;
        var now = SnapshotNow();
        return now is null || _savedSnapshot is null || !string.Equals(now, _savedSnapshot, StringComparison.Ordinal);
    }

    private void MarkDirty()
    {
        HasUnsavedChanges = true;
        StatusMessage = null;
    }

    private MenuNode BuildTreeRoot() => new()
    {
        Id = Guid.Empty,
        Name = "Home",
        Type = MenuNodeType.Category,
        Children = TopLevelNodes.Select(n => n.ToModel()).ToList()
    };

    public MenuConfig BuildCurrentConfig()
    {
        if (ActiveEditingProfile is not null)
            ActiveEditingProfile.Root = BuildTreeRoot();

        var defaultRoot = EditingProfiles.FirstOrDefault(p => p.IsDefault)?.Root.Clone() ?? BuildTreeRoot();
        var profiles = SmartProfilesOnly
            .Select(p => new MenuProfile
            {
                Id = p.Id,
                Name = p.Name,
                Trigger = p.Trigger,
                TriggerValue = p.TriggerValue,
                ThemeOverride = p.ThemeOverride,
                AccentColorHexOverride = p.AccentColorHexOverride,
                ActivationImageName = p.ActivationImageName,
                ActivationSoundName = p.ActivationSoundName,
                ChangeMenu = p.ChangeMenu,
                ChangeTheme = p.ChangeTheme,
                MenuStyleOverride = p.MenuStyleOverride,
                ImagePath = p.ImagePath,
                Root = p.Root.Clone()
            })
            .ToList();

        var settings = new AppSettings
        {
            MenuStyle = MenuStyle,
            Theme = Theme,
            OpacityPercent = OpacityPercent,
            BlurStrengthPercent = IsBlurSupported ? BlurStrengthPercent : 0,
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
            SnapCursorToCenter = SnapCursorToCenter && IsCursorSnapSupported,
            UiScalePercent = UiScalePercent,
            ShowRecentMenu = ShowRecentMenu,
            ShowMediaControls = ShowMediaControls,
            ShowRunningApps = ShowRunningApps,
            ShowTimerMenu = ShowTimerMenu,
            ShowFocusMenu = ShowFocusMenu,
            ShowDeviceSwitcherMenu = ShowDeviceSwitcherMenu,
            AccentColorHex = AccentColorHex,
            ShowCornerDocks = ShowCornerDocks,
            CornerAssignments = new Dictionary<ScreenCorner, Guid?>
            {
                [ScreenCorner.TopLeft] = TopLeftNode?.Id,
                [ScreenCorner.TopRight] = TopRightNode?.Id,
                [ScreenCorner.BottomLeft] = BottomLeftNode?.Id,
                [ScreenCorner.BottomRight] = BottomRightNode?.Id
            },
            RunInBackground = RunInBackground,
            OpenMenuShortcut = OpenMenuShortcut,
            LanguageCode = SelectedLanguage?.Code ?? "auto",
            EnableSmartProfiles = EnableSmartProfiles,
            EnableCustomRingGeometry = EnableCustomRingGeometry,
            RingThicknessScalePercent = RingThicknessScalePercent,
            RingGapPx = RingGapPx,
            SliceSpacingDegrees = SliceSpacingDegrees,
            UseGlassGradientStyle = UseGlassGradientStyle,
            ShrinkDeepRings = ShrinkDeepRings,
            SaveScalePerScreen = SaveScalePerScreen,
            UiScaleByScreen = new Dictionary<string, int>(_uiScaleByScreen),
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
            EnableSplashVideo = EnableSplashVideo,
            EnableMenuBackgroundSound = EnableMenuBackgroundSound,
            MenuBackgroundSoundPath = MenuBackgroundSoundPath ?? string.Empty,
            SplashVideoPath = SplashVideoPath ?? string.Empty,
            ShowLoadingScreen = ShowLoadingScreen,
            LoadingScreenAnimationId = SelectedLoadingScreen?.Id ?? SplashAnimations.ThemeId,
            LoadingScreenSeconds = LoadingScreenSeconds,
            SplashAnimationId = SelectedSplashAnimation?.Id ?? SplashAnimations.ThemeId,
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
            EnableOnScreenKeyboard = EnableOnScreenKeyboard,
            ClockFormat = SelectedClockFormat?.Value ?? ClockFormat.Full,
            ClockScalePercent = ClockScalePercent,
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
            GamepadMouseExceptPrograms = GamepadMouseExceptPrograms ?? string.Empty,
            OskLayout = OskLayout,
            OskToggleChord = OskToggleChord,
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
            MenuFocusBehavior = MenuFocusBehavior,
            MenuBackgroundOpacityPercent = Math.Clamp(MenuBackgroundOpacityPercent, 0, 100),
            ControllerMenuChord = ControllerMenuChord?.Trim() ?? string.Empty,
            HideTaskbarWhileMenuOpen = HideTaskbarWhileMenuOpen,
            InputHintsScalePercent = InputHintsScalePercent,
            BatteryScalePercent = BatteryScalePercent,
            StatusLineScalePercent = StatusLineScalePercent,
            GameSafeExecutables = GameSafeExecutables.ToList()
        };
        ApplyExtrasToSettings(settings);
        settings.MenuOrderPerTheme = MenuOrderPerTheme;
        settings.ControllerRemap = ControllerRemap.Clone();
        settings.ScreenSaver = ScreenSaver.Clone();
        settings.HiddenSystemCategoriesByStyle = _hiddenByStyle.Where(k => k.Value.Count > 0).ToDictionary(k => k.Key, k => new List<string>(k.Value));
        settings.BuiltInItemOrder = _builtInItemOrder.Where(k => k.Value.Count > 0).ToDictionary(k => k.Key, k => new List<string>(k.Value));
        settings.ThemeMedia = ThemeMedia.Where(k => !k.Value.IsDefault).ToDictionary(k => k.Key, k => k.Value.Clone());
        settings.ControllerChords = ControllerChords.ToDictionary(k => k.Key, k => k.Value.Clone());
        settings.ControllerShortcuts = ControllerShortcutList.Select(x => x.Clone()).ToList();
        settings.Controllers = Controllers.Select(c => c.Clone()).ToList();
        settings.ShowControllerStatusInMenus = ShowControllerStatusInMenus;
        settings.ActiveProfileOverrideId = profiles.Any(p => p.Id == _activeProfileOverrideId) ? _activeProfileOverrideId : null;
        settings.Normalize();

        var styleOrders = MenuOrderService.CloneAll(_styleOrders);
        if (MenuOrderPerTheme && MenuOrderService.StyleKey(MenuStyle) is { } styleKey)
            styleOrders[styleKey] = MenuOrderService.Extract(defaultRoot);

        return new MenuConfig
        {
            SchemaVersion = MenuConfig.CurrentSchemaVersion,
            Version = _loadedConfig.Version,
            Settings = settings,
            Root = defaultRoot,
            Profiles = profiles,
            GameLibrary = GameLibrarySnapshot(),
            StyleMenuOrders = styleOrders
        };
    }

    private ValidationSummary ValidateCurrentTree() =>
        _treeService.ValidateTree(BuildCurrentConfig().Root, _commandChecker);

    private void RefreshValidationAndPreview()
    {
        var currentConfig = BuildCurrentConfig();
        var summary = _treeService.ValidateTree(currentConfig.Root, _commandChecker);

        ApplyValidationFlags(TopLevelNodes, summary);
        UpdateSelectedNodeErrors(summary);
        ApplyPreviewSamples();
        PreviewViewModel.LoadConfig(currentConfig, resetNavigation: false);
        RefreshBuiltInItems();
        RefreshPreviewClock();
    }

    // ── Order of the items inside a built-in category ──
    public ObservableCollection<string> BuiltInItems { get; } = new();

    [ObservableProperty]
    private string? _selectedBuiltInItem;

    public bool HasBuiltInItems => BuiltInItems.Count > 1;

    private string? SelectedBuiltInKey => SelectedNode is { IsSystemPlaceholder: true } n ? SystemCategoryCatalog.Find(n.Id)?.Key : null;

    private void RefreshBuiltInItems()
    {
        var keep = SelectedBuiltInItem;
        BuiltInItems.Clear();
        if (SelectedBuiltInKey is { } key && SystemCategoryCatalog.Find(SelectedNode!.Id) is { } entry &&
            PreviewViewModel.OpenRingCategories.Count > 0 &&
            new MenuTreeService().FindNode(PreviewViewModel.OpenRingCategories[0], entry.Id) is { } live)
        {
            foreach (var c in live.Children)
                BuiltInItems.Add(c.Name);
        }

        SelectedBuiltInItem = keep is not null && BuiltInItems.Contains(keep) ? keep : null;
        OnPropertyChanged(nameof(HasBuiltInItems));
    }

    [RelayCommand]
    private void MoveBuiltInItemUp() => MoveBuiltInItem(-1);

    [RelayCommand]
    private void MoveBuiltInItemDown() => MoveBuiltInItem(1);

    private void MoveBuiltInItem(int delta)
    {
        if (SelectedBuiltInKey is not { } key || SelectedBuiltInItem is null)
            return;
        var names = BuiltInItems.ToList();
        var i = names.IndexOf(SelectedBuiltInItem);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= names.Count)
            return;
        (names[i], names[j]) = (names[j], names[i]);
        _builtInItemOrder[key] = names;
        MarkDirty();
        RefreshValidationAndPreview();
    }

    private static void ApplyValidationFlags(IEnumerable<MenuNodeViewModel> nodes, ValidationSummary summary)
    {
        foreach (var node in nodes)
        {
            node.HasValidationError = summary.GetIssuesForNode(node.Id).Count > 0;
            ApplyValidationFlags(node.Children, summary);
        }
    }

    private void UpdateSelectedNodeErrors(ValidationSummary summary)
    {
        if (SelectedNode is null)
        {
            NameError = null;
            CommandError = null;
            ShortcutError = null;
            return;
        }

        var issues = summary.GetIssuesForNode(SelectedNode.Id);
        NameError = issues.FirstOrDefault(i => i.Field == nameof(MenuNode.Name))?.Message;
        CommandError = issues.FirstOrDefault(i => i.Field == nameof(AppItemDetails.Command))?.Message;
        ShortcutError = issues.FirstOrDefault(i => i.Field == nameof(MenuNode.ShortcutKey))?.Message;
    }

    [RelayCommand]
    private void AddCategory()
    {
        var model = BuildCurrentConfig();
        var parent = GetTargetParentForSibling(model.Root);
        var added = _treeService.AddCategory(parent, "New Category");
        ReloadKeepingSelection(model, added.Id);
    }

    [RelayCommand]
    private void AddApp()
    {
        var model = BuildCurrentConfig();
        var parent = GetTargetParentForSibling(model.Root);
        var added = _treeService.AddApp(parent, "New App", string.Empty);
        ReloadKeepingSelection(model, added.Id);
    }

    public void AddScript(string title, string filePath, string? workingDir)
    {
        var model = BuildCurrentConfig();
        var parent = GetTargetParentForSibling(model.Root);
        var added = _treeService.AddApp(parent, string.IsNullOrWhiteSpace(title) ? "New Script" : title, filePath);
        added.IconPath = "builtin:script";
        if (added.AppDetails is not null)
        {
            added.AppDetails.LaunchType = LaunchType.Executable;
            added.AppDetails.WorkingDirectory = workingDir;
        }
        ReloadKeepingSelection(model, added.Id);
    }

    /// <summary>"Web page": an item that opens an address in the built-in browser (or the browser chosen in Features &amp; System).</summary>
    [RelayCommand]
    private void AddWebPage()
    {
        var model = BuildCurrentConfig();
        var parent = GetTargetParentForSibling(model.Root);
        var added = _treeService.AddApp(parent, "New web page", "https://");
        added.IconPath = "builtin:globe";
        added.AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenBrowser, Command = "https://" };
        ReloadKeepingSelection(model, added.Id);
    }

    [RelayCommand]
    private void AddShortcut()
    {
        var model = BuildCurrentConfig();
        var parent = GetTargetParentForSibling(model.Root);
        var added = _treeService.AddApp(parent, "New Shortcut", string.Empty);
        added.IconPath = "builtin:keyboard";
        added.AppDetails = new AppItemDetails
        {
            LaunchType = LaunchType.KeyboardShortcut,
            Command = string.Empty
        };
        ReloadKeepingSelection(model, added.Id);
    }

    [RelayCommand]
    private void AddSubCategory()
    {
        var model = BuildCurrentConfig();
        var parent = SelectedNode is { IsCategory: true }
            ? _treeService.FindNode(model.Root, SelectedNode.Id) ?? model.Root
            : GetTargetParentForSibling(model.Root);

        var added = _treeService.AddCategory(parent, "New Sub-category");
        ReloadKeepingSelection(model, added.Id);
    }

    public void AddInstalledApp(InstalledAppEntry entry)
    {
        var model = BuildCurrentConfig();
        var parent = GetTargetParentForSibling(model.Root);
        var added = _treeService.AddApp(parent, entry.Name, entry.Command);
        added.IconPath = entry.IconPath;
        added.AppDetails = new AppItemDetails
        {
            LaunchType = entry.LaunchType,
            Command = entry.Command,
            Arguments = entry.Arguments
        };
        ReloadKeepingSelection(model, added.Id);
    }

    public Task<IReadOnlyList<InstalledAppEntry>> LoadInstalledAppsAsync() =>
        _installedAppsProvider.GetInstalledAppsAsync();

    public Task<MenuConfig> PreviewImportAsync(string filePath) =>
        _configStore.ImportFromFileAsync(filePath);

    public void ApplyImportedConfig(MenuConfig imported)
    {
        LoadFromConfig(imported);
        HasUnsavedChanges = true;
        IsStatusError = false;
        StatusMessage = "Imported menu. Review and click Save to keep changes.";
    }

    public async Task ExportAsync(string filePath)
    {
        await _configStore.ExportToFileAsync(BuildCurrentConfig(), filePath);
        IsStatusError = false;
        StatusMessage = "Exported menu configuration.";
    }

    [RelayCommand]
    private void Duplicate()
    {
        if (SelectedNode is null)
            return;

        if (SelectedNode.IsSystemPlaceholder)
            return; // built-in categories exist once

        var model = BuildCurrentConfig();
        var copy = _treeService.DuplicateNode(model.Root, SelectedNode.Id);
        if (copy is not null)
            ReloadKeepingSelection(model, copy.Id);
    }

    [RelayCommand]
    private void Delete()
    {
        if (SelectedNode is null)
            return;

        if (SelectedNode.IsSystemPlaceholder)
        {
            // Removing a built-in category from the menu = switching it off in Settings → Features.
            if (SystemCategoryCatalog.Find(SelectedNode.Id) is { } sys)
                SetSystemCategoryEnabled(sys.Key, false);
            SelectedNode = TopLevelNodes.FirstOrDefault();
            return;
        }

        var model = BuildCurrentConfig();
        if (_treeService.DeleteNode(model.Root, SelectedNode.Id))
            ReloadKeepingSelection(model, null);
    }

    [RelayCommand]
    private void MoveUp()
    {
        if (SelectedNode is null)
            return;

        var model = BuildCurrentConfig();
        var id = SelectedNode.Id;
        if (_treeService.MoveUp(model.Root, id))
            ReloadKeepingSelection(model, id);
    }

    [RelayCommand]
    private void MoveDown()
    {
        if (SelectedNode is null)
            return;

        var model = BuildCurrentConfig();
        var id = SelectedNode.Id;
        if (_treeService.MoveDown(model.Root, id))
            ReloadKeepingSelection(model, id);
    }

    public void MoveNodeByDrag(Guid sourceId, Guid targetId, bool dropInsideCategory)
    {
        if (sourceId == targetId)
            return;

        var model = BuildCurrentConfig();
        var targetNode = _treeService.FindNode(model.Root, targetId);
        if (targetNode is null)
            return;

        Guid targetParentId;
        int targetIndex;
        if (targetNode.IsSystemPlaceholder)
            dropInsideCategory = false; // a built-in category is generated, nothing can be dropped into it
        if (dropInsideCategory && targetNode.Type == MenuNodeType.Category)
        {
            targetParentId = targetNode.Id;
            targetIndex = targetNode.Children.Count;
        }
        else
        {
            var targetParent = _treeService.FindParent(model.Root, targetId) ?? model.Root;
            targetParentId = targetParent.Id;
            targetIndex = targetParent.Children.FindIndex(c => c.Id == targetId);
            if (targetIndex < 0)
                targetIndex = targetParent.Children.Count;
        }

        if (_treeService.MoveNode(model.Root, sourceId, targetParentId, targetIndex))
            ReloadKeepingSelection(model, sourceId);
    }

    private MenuNode GetTargetParentForSibling(MenuNode root)
    {
        if (SelectedNode is null)
            return root;

        if (SelectedNode.IsCategory)
            return _treeService.FindNode(root, SelectedNode.Id) ?? root;

        return _treeService.FindParent(root, SelectedNode.Id) ?? root;
    }

    private void ReloadKeepingSelection(MenuConfig model, Guid? selectId)
    {
        _keepOrderOnReload = true;
        try { LoadFromConfig(model); }
        finally { _keepOrderOnReload = false; }
        HasUnsavedChanges = true;

        if (selectId is not null)
        {
            var match = FindViewModelById(TopLevelNodes, selectId.Value);
            if (match is not null)
            {
                ExpandAncestors(TopLevelNodes, match.Id);
                SelectedNode = match;
            }
        }
    }

    private static bool ExpandAncestors(IEnumerable<MenuNodeViewModel> nodes, Guid id)
    {
        foreach (var n in nodes)
        {
            if (n.Id == id)
                return true;
            if (ExpandAncestors(n.Children, id))
            {
                n.IsExpanded = true;
                return true;
            }
        }
        return false;
    }

    private static MenuNodeViewModel? FindViewModelById(IEnumerable<MenuNodeViewModel> nodes, Guid id)
    {
        foreach (var node in nodes)
        {
            if (node.Id == id)
                return node;

            var child = FindViewModelById(node.Children, id);
            if (child is not null)
                return child;
        }
        return null;
    }

    [RelayCommand]
    private void SelectAccentColor(string hex)
    {
        AccentColorHex = hex;
    }

    [RelayCommand]
    private void ResetAccentColor()
    {
        AccentColorHex = null;
    }

    [RelayCommand]
    private async Task CreateMenuShortcutAsync()
    {
        try
        {
            var exePath = Environment.ProcessPath ?? AppContext.BaseDirectory;
            var createdPath = await _menuShortcutService.CreateShowMenuShortcutAsync(exePath, OpenMenuShortcut);
            IsStatusError = false;
            StatusMessage = $"Created menu shortcut: {createdPath}";
        }
        catch (Exception ex)
        {
            IsStatusError = true;
            StatusMessage = $"Could not create shortcut: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task CreateSelectedNodeShortcutAsync()
    {
        if (SelectedNode is null)
            return;

        try
        {
            var exePath = Environment.ProcessPath ?? AppContext.BaseDirectory;
            var createdPath = await _menuShortcutService.CreateItemShortcutAsync(
                exePath,
                SelectedNode.ToModel(),
                SelectedNode.ShortcutKey);
            IsStatusError = false;
            StatusMessage = $"Created item shortcut: {createdPath}";
        }
        catch (Exception ex)
        {
            IsStatusError = true;
            StatusMessage = $"Could not create item shortcut: {ex.Message}";
        }
    }

    private void RebuildCornerOptions(Dictionary<ScreenCorner, Guid?> assignments)
    {
        CornerNodeOptions.Clear();
        var none = new CornerNodeOption(null, "(None)");
        CornerNodeOptions.Add(none);

        void Collect(IEnumerable<MenuNodeViewModel> nodes, string prefix)
        {
            foreach (var n in nodes)
            {
                var label = string.IsNullOrEmpty(prefix) ? n.Name : $"{prefix} / {n.Name}";
                CornerNodeOptions.Add(new CornerNodeOption(n.Id, label));
                if (n.Children.Count > 0)
                    Collect(n.Children, label);
            }
        }
        Collect(TopLevelNodes, string.Empty);

        CornerNodeOption Pick(ScreenCorner c)
        {
            if (assignments.TryGetValue(c, out var id) && id is not null)
                return CornerNodeOptions.FirstOrDefault(o => o.Id == id) ?? none;
            return none;
        }

        _topLeftNode = Pick(ScreenCorner.TopLeft);
        _topRightNode = Pick(ScreenCorner.TopRight);
        _bottomLeftNode = Pick(ScreenCorner.BottomLeft);
        _bottomRightNode = Pick(ScreenCorner.BottomRight);
        OnPropertyChanged(nameof(TopLeftNode));
        OnPropertyChanged(nameof(TopRightNode));
        OnPropertyChanged(nameof(BottomLeftNode));
        OnPropertyChanged(nameof(BottomRightNode));
    }

    [RelayCommand]
    private void SelectCategoryColor(string hex)
    {
        if (SelectedNode is { IsSystemPlaceholder: false })
            SelectedNode.CustomColorHex = hex;
    }

    [RelayCommand]
    private void ClearCategoryColor()
    {
        if (SelectedNode is { IsSystemPlaceholder: false })
            SelectedNode.CustomColorHex = null;
    }

    [RelayCommand]
    private void AddCustomProfile()
    {
        var index = SmartProfilesOnly.Count + 1;
        var slot = new ProfileSlot
        {
            Id = Guid.NewGuid(),
            Name = $"Custom Profile {index}",
            Trigger = ProfileTriggerType.Manual,
            Root = BuildTreeRoot()
        };
        EditingProfiles.Add(slot);
        SmartProfilesOnly.Add(slot);
        ActiveEditingProfile = slot;
        MarkDirty();
    }

    [RelayCommand]
    private void AddGamingProfile()
    {
        var slot = new ProfileSlot
        {
            Id = Guid.NewGuid(),
            Name = "Gaming",
            Trigger = ProfileTriggerType.GamepadConnected,
            Root = BuildTreeRoot()
        };
        EditingProfiles.Add(slot);
        SmartProfilesOnly.Add(slot);
        ActiveEditingProfile = slot;
        MarkDirty();
    }

    [RelayCommand]
    private void AddWorkProfile()
    {
        var slot = new ProfileSlot
        {
            Id = Guid.NewGuid(),
            Name = "Work",
            Trigger = ProfileTriggerType.TimeRange,
            TriggerValue = "09:00-17:00",
            Root = BuildTreeRoot()
        };
        EditingProfiles.Add(slot);
        SmartProfilesOnly.Add(slot);
        ActiveEditingProfile = slot;
        MarkDirty();
    }

    [RelayCommand]
    private void ClearProfileColor(ProfileSlot? slot)
    {
        if (slot is null)
            return;

        slot.AccentColorHexOverride = null;
        MarkDirty();
    }

    [RelayCommand]
    private void TestProfilePopup()
    {
        var profileName = ActiveEditingProfile?.Name ?? "Default";
        TestPopupRequested?.Invoke("Profile Active", $"{profileName} (Test Popup)");
        IsStatusError = false;
        StatusMessage = $"Displayed test popup for '{profileName}'.";
    }

    [RelayCommand]
    private void DeleteProfile(ProfileSlot? slot)
    {
        if (slot is null || slot.IsDefault)
            return;

        if (ReferenceEquals(ActiveEditingProfile, slot))
            ActiveEditingProfile = EditingProfiles.FirstOrDefault();

        EditingProfiles.Remove(slot);
        SmartProfilesOnly.Remove(slot);
        MarkDirty();
    }

    public void ReorderPreviewSlice(int ringIndex, int fromSliceIndex, int toSliceIndex)
    {
        if (ringIndex < 0 || ringIndex >= PreviewViewModel.OpenRingCategories.Count)
            return;

        var ringCat = PreviewViewModel.OpenRingCategories[ringIndex];
        var pageOffset = ringIndex == PreviewViewModel.OpenRingCategories.Count - 1
            ? PreviewViewModel.CurrentPageIndex * RadialLayoutCalculator.MaxItemsPerPage
            : 0;

        var fromIdx = pageOffset + fromSliceIndex;
        var toIdx = pageOffset + toSliceIndex;
        if (fromIdx == toIdx || fromIdx < 0 || toIdx < 0)
            return;

        if (ringIndex == 0)
        {
            if (fromIdx >= TopLevelNodes.Count || toIdx >= TopLevelNodes.Count)
                return;
            TopLevelNodes.Move(fromIdx, toIdx);
            MarkDirty();
            RefreshValidationAndPreview();
        }
        else
        {
            var vmCat = FindViewModelById(TopLevelNodes, ringCat.Id);
            if (vmCat is null || fromIdx >= vmCat.Children.Count || toIdx >= vmCat.Children.Count)
                return;
            vmCat.Children.Move(fromIdx, toIdx);
            MarkDirty();
            RefreshValidationAndPreview();
        }
    }

    [RelayCommand]
    private void SelectBuiltInIcon(string key)
    {
        if (SelectedNode is not null)
            SelectedNode.IconPath = key;
    }

    [RelayCommand]
    private async Task DetectIconAsync()
    {
        if (SelectedNode is null || !SelectedNode.IsApp || string.IsNullOrWhiteSpace(SelectedNode.Command))
            return;

        var detected = await _iconDetector.DetectIconAsync(SelectedNode.Command);
        if (!string.IsNullOrWhiteSpace(detected))
        {
            SelectedNode.IconPath = detected;
            IsStatusError = false;
            StatusMessage = "Icon detected.";
        }
        else
        {
            IsStatusError = false;
            StatusMessage = "No icon could be detected automatically. You can pick an image file.";
        }
    }

    [RelayCommand]
    private async Task TestLaunchAsync()
    {
        if (SelectedNode is null || !SelectedNode.IsApp)
            return;

        var details = SelectedNode.ToModel().AppDetails ?? new AppItemDetails();
        var result = details.LaunchType == LaunchType.KeyboardShortcut
            ? await _keyboardShortcutService.SendShortcutAsync(details.Command)
            : await _processLauncher.LaunchAsync(details);
        if (result.Success)
        {
            IsStatusError = false;
            StatusMessage = $"Launched '{SelectedNode.Name}'.";
        }
        else
        {
            IsStatusError = true;
            StatusMessage = result.ErrorMessage ?? "Launch failed.";
            LaunchFailed?.Invoke(SelectedNode.Name, StatusMessage);
        }
    }

    public Task<bool> SaveChangesAsync() => SaveAsync();

    [RelayCommand]
    private async Task<bool> SaveAsync()
    {
        var config = BuildCurrentConfig();
        var summary = _treeService.ValidateTree(config.Root, _commandChecker);
        ApplyValidationFlags(TopLevelNodes, summary);
        UpdateSelectedNodeErrors(summary);

        if (config.Settings.MenuOrderPerTheme)
        {
            // The saved tree always carries the global order; each theme's own order lives in StyleMenuOrders.
            MenuOrderService.Apply(config.Root, _globalOrders);
            foreach (var profile in config.Profiles)
                MenuOrderService.Apply(profile.Root, _globalOrders);
        }

        if (!summary.IsValid)
        {
            var first = summary.Issues[0];
            var invalidVm = FindViewModelById(TopLevelNodes, first.NodeId);
            if (invalidVm is not null)
                SelectedNode = invalidVm;

            IsStatusError = true;
            StatusMessage = $"Please fix {summary.Issues.Count} validation error(s) before saving.";
            return false;
        }

        var exePath = Environment.ProcessPath ?? AppContext.BaseDirectory;
        var autostartError = (string?)null;
        try
        {
            await _autostart.SetEnabledAsync(config.Settings.StartWithSystem, exePath);
        }
        catch (Exception ex)
        {
            // Don't lose the user's other settings if the OS refuses the autostart change.
            autostartError = ex.Message;
        }
        await PopulateMissingAppIconsAsync(config.Root);
        await _configStore.SaveAsync(config);

        _loadedConfig = config;
        LoadFromConfig(config);
        HasUnsavedChanges = false;
        TakeSavedSnapshot();
        IsStatusError = autostartError is not null;
        StatusMessage = autostartError is null
            ? "Saved. Menu and settings updated."
            : $"Saved, but 'Start with system' could not be applied: {autostartError}";
        ConfigSaved?.Invoke(config);
        return true;
    }

    private async Task PopulateMissingAppIconsAsync(MenuNode node)
    {
        if (node.Type == MenuNodeType.App &&
            string.IsNullOrWhiteSpace(node.IconPath) &&
            !string.IsNullOrWhiteSpace(node.AppDetails?.Command))
        {
            var detected = await _iconDetector.DetectIconAsync(node.AppDetails.Command);
            if (!string.IsNullOrWhiteSpace(detected))
                node.IconPath = detected;
        }

        foreach (var child in node.Children)
            await PopulateMissingAppIconsAsync(child);
    }

    [RelayCommand]
    private void Cancel() => RequestClose?.Invoke();

    [RelayCommand]
    private void OpenHelp() => RequestOpenHelp?.Invoke();
}


/// <summary>A built-in menu category (Power, Media, ...) with its two switches in the Menu editor.</summary>
public sealed partial class SystemCategoryToggle : ObservableObject
{
    private readonly ManageViewModel _owner;
    private bool _syncing;

    public SystemCategoryToggle(ManageViewModel owner, string key, string name, bool enabled, bool inTheme)
    {
        _owner = owner;
        Key = key;
        Name = name;
        _enabled = enabled;
        _inTheme = inTheme;
    }

    public string Key { get; }
    public string Name { get; }

    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private bool _inTheme;

    partial void OnEnabledChanged(bool value)
    {
        if (!_syncing)
            _owner.SetSystemCategoryGlobally(Key, value);
    }

    partial void OnInThemeChanged(bool value)
    {
        if (!_syncing)
            _owner.SetHiddenInTheme(Key, !value);
    }

    public void RefreshThemeState()
    {
        _syncing = true;
        InTheme = !_owner.IsHiddenInTheme(Key);
        _syncing = false;
    }
}
