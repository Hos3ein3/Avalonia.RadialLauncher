using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Resources;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.ViewModels;

public sealed partial class ProfileSlot : ObservableObject
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [ObservableProperty]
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
    public IReadOnlyList<string> EnglishFontOptions { get; } = ["Inter", "Segoe UI", "SF Pro Text", "Noto Sans", "Roboto", "JetBrains Mono", "Arial"];
    public IReadOnlyList<string> PersianFontOptions { get; } = ["Vazirmatn", "Tahoma", "Geeza Pro", "Noto Naskh Arabic", "IRANSans", "Arial"];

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
    [ObservableProperty] private string _oskLayout = "EN";
    public IReadOnlyList<GamepadStickChoice> GamepadMouseStickOptions { get; } = Enum.GetValues<GamepadStickChoice>();
    public IReadOnlyList<string> OskLayoutOptions { get; } = ["EN", "NL", "IT", "FA"];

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
    [ObservableProperty] private string _updateCheckUrl = "https://api.github.com/repos/Hos3ein3/Avalonia.RadialLauncher/releases/latest";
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

    public void RefreshProfileAssetOptions()
    {
        ProfileImageAssetOptions.Clear();
        ProfileImageAssetOptions.Add("(None)");
        foreach (var img in SplashAssetsService.GetAssets(isImage: true, RemovedSplashAssets, _platform))
            ProfileImageAssetOptions.Add(img.Name);

        ProfileSoundAssetOptions.Clear();
        ProfileSoundAssetOptions.Add("(None)");
        foreach (var snd in SplashAssetsService.GetAssets(isImage: false, RemovedSplashAssets, _platform))
            ProfileSoundAssetOptions.Add(snd.Name);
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
    public bool IsSelectedApp => SelectedNode?.IsApp == true;
    public bool IsSelectedRegularApp => SelectedNode?.IsRegularApp == true;
    public bool IsSelectedShortcut => SelectedNode?.IsShortcut == true;
    public bool IsSelectedCategory => SelectedNode?.IsCategory == true;
    public bool IsSelectedIconPickerVisible => HasSelection;
    public bool IsBlurSupported => _capabilities.IsBlurSupported();
    public ICapabilityService Capabilities => _capabilities;
    public bool IsCursorSnapSupported => !_platform.IsLinux;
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
        MenuStyleMode.Classic => "Classic UI preview • Click folders to browse",
        _ => "Drag slices to reorder • Click categories to test"
    };

    public event Action<MenuConfig>? ConfigSaved;
    public event Action? RequestClose;
    public event Action? RequestOpenHelp;
    public event Action<string, string>? LaunchFailed;
    public event Action<string, string>? TestPopupRequested;

    private readonly IPermissionService? _permissions;
    private readonly INarrationService? _narration;
    private readonly IUpdateCheckService? _updateCheck;
    private readonly ICrashLogService? _crashLog;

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
        ICrashLogService? crashLog = null)
    {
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
        PreviewViewModel = new RadialMenuViewModel(commandChecker, powerMenuProvider, mediaControlService);
    }

    public void SetAvailableScreens(IEnumerable<string> screenNames)
    {
        AvailableScreens.Clear();
        foreach (var name in screenNames.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase))
            AvailableScreens.Add(name);

        if (!string.IsNullOrWhiteSpace(PreferredScreenName) && !AvailableScreens.Contains(PreferredScreenName))
            AvailableScreens.Add(PreferredScreenName);
    }

    public async Task LoadAsync()
    {
        _loadedConfig = await _configStore.LoadAsync();
        LoadFromConfig(_loadedConfig);
        HasUnsavedChanges = false;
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

    private void LoadFromConfig(MenuConfig config)
    {
        UnsubscribeAll(TopLevelNodes);
        TopLevelNodes.Clear();

        var s = config.Settings;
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
        _enableFlickToLaunch = s.EnableFlickToLaunch;
        _enableCustomLayoutSizing = s.EnableCustomLayoutSizing;
        _enableTrackpadScrubbing = s.EnableTrackpadScrubbing;
        _enableGamepadRumble = s.EnableGamepadRumble;
        _enableSplashImage = s.EnableSplashImage;
        _enableSplashSound = s.EnableSplashSound;
        _navRightKey = s.NavRightKey;
        _navLeftKey = s.NavLeftKey;
        _navDownKey = s.NavDownKey;
        _navUpKey = s.NavUpKey;
        _navConfirmKey = s.NavConfirmKey;
        _navBackKey = s.NavBackKey;
        _navCloseKey = s.NavCloseKey;
        _navTabKey = s.NavTabKey;
        _showDateAndTime = s.ShowDateAndTime;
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
        _oskLayout = s.OskLayout;
        _highContrastTheme = s.HighContrastTheme;
        _colorBlindAccent = s.ColorBlindAccent;
        _fontScalePercent = s.FontScalePercent;
        _soundVolumePercent = s.SoundVolumePercent;
        _enableNarration = s.EnableNarration;
        _checkUpdatesOnStartup = s.CheckUpdatesOnStartup;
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
    }

    private void LoadNodesIntoTree(MenuNode root)
    {
        UnsubscribeAll(TopLevelNodes);
        TopLevelNodes.Clear();
        foreach (var child in root.Children)
        {
            var vm = new MenuNodeViewModel(child);
            SubscribeTree(vm);
            TopLevelNodes.Add(vm);
        }

        SelectedNode = TopLevelNodes.FirstOrDefault();
        RefreshValidationAndPreview();
    }

    private void NotifySettingsProperties()
    {
        OnPropertyChanged(nameof(MenuStyle));
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(OpacityPercent));
        OnPropertyChanged(nameof(BlurStrengthPercent));
        OnPropertyChanged(nameof(StartWithSystem));
        OnPropertyChanged(nameof(ScreenMode));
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
        OnPropertyChanged(nameof(EnableFlickToLaunch));
        OnPropertyChanged(nameof(EnableCustomLayoutSizing));
        OnPropertyChanged(nameof(EnableTrackpadScrubbing));
        OnPropertyChanged(nameof(EnableGamepadRumble));
        OnPropertyChanged(nameof(EnableSplashImage));
        OnPropertyChanged(nameof(EnableSplashSound));
        OnPropertyChanged(nameof(NavRightKey));
        OnPropertyChanged(nameof(NavLeftKey));
        OnPropertyChanged(nameof(NavDownKey));
        OnPropertyChanged(nameof(NavUpKey));
        OnPropertyChanged(nameof(NavConfirmKey));
        OnPropertyChanged(nameof(NavBackKey));
        OnPropertyChanged(nameof(NavCloseKey));
        OnPropertyChanged(nameof(NavTabKey));
        OnPropertyChanged(nameof(ShowDateAndTime));
        OnPropertyChanged(nameof(ClockScalePercent));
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

    partial void OnSelectedNodeChanged(MenuNodeViewModel? value) => UpdateSelectedNodeErrors(ValidateCurrentTree());
    partial void OnMenuStyleChanged(MenuStyleMode value) { MarkDirty(); RefreshValidationAndPreview(); }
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
    partial void OnPreferredScreenNameChanged(string? value) => MarkDirty();
    partial void OnHitTargetSizePxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnHoverDelayMsChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnDwellToClickChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnEnableGamepadChanged(bool value) => MarkDirty();
    partial void OnOpenMenuWithControllerChanged(bool value) => MarkDirty();
    partial void OnEnableTriggerWizardChanged(bool value) => MarkDirty();
    partial void OnReduceAnimationChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowPowerMenuChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnAutoCloseSecondsChanged(int value) => MarkDirty();
    partial void OnEnableSoundFeedbackChanged(bool value) => MarkDirty();
    partial void OnSnapCursorToCenterChanged(bool value) => MarkDirty();
    partial void OnUiScalePercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowRecentMenuChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowMediaControlsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowRunningAppsChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowTimerMenuChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowFocusMenuChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnShowDeviceSwitcherMenuChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnEnableCustomRingGeometryChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnEnglishFontFamilyChanged(string value) { MarkDirty(); ApplyLiveAccessibilityAndFonts(); }
    partial void OnPersianFontFamilyChanged(string value) { MarkDirty(); ApplyLiveAccessibilityAndFonts(); }
    partial void OnAlwaysOnTopChanged(bool value) => MarkDirty();
    partial void OnActivationFallbackChanged(ActivationFallbackMode value) => MarkDirty();
    partial void OnWarnOnFullscreenGameChanged(bool value) => MarkDirty();
    partial void OnEnableGamepadMouseChanged(bool value) => MarkDirty();
    partial void OnGamepadMouseToggleChordChanged(string value) => MarkDirty();
    partial void OnGamepadMouseStickChanged(GamepadStickChoice value) => MarkDirty();
    partial void OnGamepadMouseSensitivityChanged(double value) => MarkDirty();
    partial void OnGamepadMouseDeadZoneChanged(double value) => MarkDirty();
    partial void OnGamepadMouseAccelerationChanged(double value) => MarkDirty();
    partial void OnGamepadMouseScrollSpeedChanged(int value) => MarkDirty();
    partial void OnGamepadMouseInvertYChanged(bool value) => MarkDirty();
    partial void OnGamepadMouseDpadArrowsChanged(bool value) => MarkDirty();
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
            AccentColorHex);
    partial void OnSoundVolumePercentChanged(int value) => MarkDirty();
    partial void OnEnableNarrationChanged(bool value) => MarkDirty();
    partial void OnCheckUpdatesOnStartupChanged(bool value) => MarkDirty();
    partial void OnUpdateCheckUrlChanged(string value) => MarkDirty();
    partial void OnLogLevelChanged(DiagnosticLogLevel value) => MarkDirty();
    partial void OnDevModeEnabledChanged(bool value) { MarkDirty(); OnPropertyChanged(nameof(IsDevLogsVisible)); }
    partial void OnPublishOsChanged(string value) => MarkDirty();
    partial void OnPublishCpuChanged(string value) => MarkDirty();
    partial void OnPublishOutputFolderChanged(string value) => MarkDirty();
    partial void OnPublishSelfContainedChanged(bool value) => MarkDirty();
    partial void OnConfirmationImageAssetChanged(string value) => MarkDirty();
    partial void OnConfirmationSoundAssetChanged(string value) => MarkDirty();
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
        if (_permissions is null)
            return;
        foreach (var item in _permissions.CheckAll())
            PermissionItems.Add(item);
    }

    public void OpenPermissionSettings(string? target) => _permissions?.OpenSystemSettings(target);

    [RelayCommand]
    private async Task CheckUpdatesNowAsync()
    {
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
        }
        else
        {
            UpdateStatusText = $"Up to date ({res.CurrentVersion}).";
            UpdateReleaseUrl = res.ReleaseUrl;
        }
    }

    [RelayCommand]
    private void ClearLogs()
    {
        _crashLog?.ClearLogs();
    }

    public string? ExportDiagnostics(string zipPath) => _crashLog?.ExportDiagnosticsZip(zipPath);
    partial void OnRingThicknessScalePercentChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnRingGapPxChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnSliceSpacingDegreesChanged(int value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnUseGlassGradientStyleChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnEnableFlickToLaunchChanged(bool value) => MarkDirty();
    partial void OnEnableCustomLayoutSizingChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    partial void OnEnableTrackpadScrubbingChanged(bool value) => MarkDirty();
    partial void OnEnableGamepadRumbleChanged(bool value) => MarkDirty();
    partial void OnEnableSplashImageChanged(bool value) => MarkDirty();
    partial void OnEnableSplashSoundChanged(bool value) => MarkDirty();
    partial void OnNavRightKeyChanged(string value) => MarkDirty();
    partial void OnNavLeftKeyChanged(string value) => MarkDirty();
    partial void OnNavDownKeyChanged(string value) => MarkDirty();
    partial void OnNavUpKeyChanged(string value) => MarkDirty();
    partial void OnNavConfirmKeyChanged(string value) => MarkDirty();
    partial void OnNavBackKeyChanged(string value) => MarkDirty();
    partial void OnNavCloseKeyChanged(string value) => MarkDirty();
    partial void OnNavTabKeyChanged(string value) => MarkDirty();
    partial void OnShowDateAndTimeChanged(bool value) => MarkDirty();
    partial void OnClockScalePercentChanged(int value) => MarkDirty();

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
            OskLayout = OskLayout,
            HighContrastTheme = HighContrastTheme,
            ColorBlindAccent = ColorBlindAccent,
            FontScalePercent = FontScalePercent,
            SoundVolumePercent = SoundVolumePercent,
            EnableNarration = EnableNarration,
            CheckUpdatesOnStartup = CheckUpdatesOnStartup,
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
            ShowInStatusBar = ShowInStatusBar
        };
        settings.Normalize();

        return new MenuConfig
        {
            SchemaVersion = MenuConfig.CurrentSchemaVersion,
            Version = _loadedConfig.Version,
            Settings = settings,
            Root = defaultRoot,
            Profiles = profiles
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
        PreviewViewModel.LoadConfig(currentConfig, resetNavigation: false);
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
        LoadFromConfig(model);
        HasUnsavedChanges = true;

        if (selectId is not null)
        {
            var match = FindViewModelById(TopLevelNodes, selectId.Value);
            if (match is not null)
                SelectedNode = match;
        }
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
        if (SelectedNode is { IsCategory: true })
            SelectedNode.CustomColorHex = hex;
    }

    [RelayCommand]
    private void ClearCategoryColor()
    {
        if (SelectedNode is { IsCategory: true })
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

    [RelayCommand]
    private async Task<bool> SaveAsync()
    {
        var config = BuildCurrentConfig();
        var summary = _treeService.ValidateTree(config.Root, _commandChecker);
        ApplyValidationFlags(TopLevelNodes, summary);
        UpdateSelectedNodeErrors(summary);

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
