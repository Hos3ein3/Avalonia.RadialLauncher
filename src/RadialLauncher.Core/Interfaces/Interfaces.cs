using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Interfaces;

public interface IPlatformService
{
    bool IsWindows { get; }
    bool IsLinux { get; }
    bool IsMacOS { get; }
    bool IsRunningInFlatpak { get; }

    string GetAppDataDirectory();
    string GetConfigFilePath();
    string GetLogsDirectory();
    string GetRuntimeDirectory();
    (int X, int Y)? TryGetCursorPosition();
    bool TrySnapCursorTo(int x, int y);
}

public interface IConfigStore
{
    Task<MenuConfig> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(MenuConfig config, CancellationToken cancellationToken = default);
    Task<MenuConfig> ImportFromFileAsync(string filePath, CancellationToken cancellationToken = default);
    Task ExportToFileAsync(MenuConfig config, string filePath, CancellationToken cancellationToken = default);
}

public interface IProcessLauncher
{
    Task<LaunchResult> LaunchAsync(AppItemDetails app, CancellationToken cancellationToken = default);
}

public interface ICommandAvailabilityChecker
{
    bool IsCommandAvailable(string command, string? workingDirectory = null);
    bool IsAppAvailable(AppItemDetails? app);
}

public interface IIconDetector
{
    Task<string?> DetectIconAsync(string command, CancellationToken cancellationToken = default);
}

public interface ISingleInstanceService : IAsyncDisposable, IDisposable
{
    Task<bool> TryAcquirePrimaryAsync(Func<AppCommand, Task> onCommandReceived, CancellationToken cancellationToken = default, Func<Guid, Task>? onLaunchNodeReceived = null);
    Task<bool> SendCommandToPrimaryAsync(AppCommand command, CancellationToken cancellationToken = default);
    Task<bool> SendLaunchNodeToPrimaryAsync(Guid nodeId, CancellationToken cancellationToken = default);
}

public interface IHelpPageProvider
{
    HelpOsKind GetTargetOs();
    Type GetHelpViewType();
    object CreateHelpView();
}

public interface ICapabilityService
{
    bool IsTransparencySupported();
    bool IsBlurSupported();
    MenuStyleMode ResolveEffectiveStyle(MenuStyleMode requested, bool? runtimeTransparencyOk = null);
}

public interface IAutostartService
{
    bool IsEnabled();
    Task SetEnabledAsync(bool enabled, string executablePath, CancellationToken cancellationToken = default);
}

public interface IInstalledAppsProvider
{
    Task<IReadOnlyList<InstalledAppEntry>> GetInstalledAppsAsync(CancellationToken cancellationToken = default);
}

public sealed record ControllerBatteryInfo(string Name, int? BatteryPercent, bool IsCharging)
{
    /// <summary>Tells two controllers of the same model apart: the device serial when the OS gives one, otherwise "slot:name:number".</summary>
    public string Id { get; init; } = string.Empty;
}

public sealed record SystemBatterySnapshot(
    int? LaptopBatteryPercent,
    bool LaptopIsCharging,
    IReadOnlyList<ControllerBatteryInfo> Controllers)
{
    /// <summary>Other connected devices that report a battery (wireless mouse, keyboard, headset...). Only read where the OS exposes them (Linux).</summary>
    public IReadOnlyList<ControllerBatteryInfo> Peripherals { get; init; } = Array.Empty<ControllerBatteryInfo>();
}

public interface IBatteryStatusService
{
    SystemBatterySnapshot GetStatus();
}

public interface IGamepadInputService : IAsyncDisposable
{
    bool IsEnabled { get; }
    event Action<double, double>? StickMoved;
    event Action<double, double>? RightStickMoved;
    event Action? ConfirmPressed;
    event Action? BackPressed;
    event Action<string>? ButtonPressed;
    event Action<string>? ButtonReleased;
    /// <summary>Raised on every poll while a controller is connected, with the raw (analog) state. Used by the controller mapper.</summary>
    event Action<GamepadSnapshot>? SnapshotUpdated;
    /// <summary>PlayStation touchpad: finger movement since the last poll, in touchpad units (about 1920 x 1080 for the whole pad).</summary>
    event Action<double, double>? TouchpadMoved { add { } remove { } }
    /// <summary>A short touch on the PlayStation touchpad without moving (a tap); the number is how many fingers touched (2 = a two-finger tap).</summary>
    event Action<int>? TouchpadTapped { add { } remove { } }
    /// <summary>Horizontal position (0 = left edge, 1 = right edge) of the finger on the touchpad, 0.5 when unknown.</summary>
    double TouchpadX => 0.5;
    /// <summary>How often the controller is read, in ms (default 33). The mapper lowers it for smooth mouse movement.</summary>
    int PollIntervalMs { get; set; }
    /// <summary>True while at least one controller is connected (also when it was plugged in after the launcher started).</summary>
    bool HasConnectedController { get; }
    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync();
    void Rumble(float strength = 0.4f, int durationMs = 45);
    void SetLightbarColor(byte r, byte g, byte b);
    /// <summary>Colours the light bar of one controller and buzzes it, so you can tell which one it is. False when not supported.</summary>
    bool IdentifyController(string controllerId, byte r, byte g, byte b) => false;
    /// <summary>Colours the light bar of one controller (the others are left alone). False when it is not connected or cannot be lit.</summary>
    bool SetControllerLightbar(string controllerId, byte r, byte g, byte b) => false;
    /// <summary>Buzzes one controller for a moment (the Test button). False when it is not connected or cannot vibrate.</summary>
    bool RumbleController(string controllerId, float strength = 0.6f, int durationMs = 400) => false;
    IReadOnlyList<ControllerBatteryInfo> GetConnectedControllers();
    string ActiveBackendName { get; }
}

public interface IPermissionService
{
    IReadOnlyList<PermissionItem> CheckAll();
    void OpenSystemSettings(string? target);
}

public interface ISyntheticInputService
{
    void MoveMouseRelative(int dx, int dy);
    void MouseButton(bool isRightButton, bool isDown);
    void MouseWheel(int delta);
    void SendKeyTap(string keyName);
    void SendText(string text);
    /// <summary>Presses or releases one key (no combinations) so it can be held.</summary>
    void KeyEvent(string keyName, bool isDown);
    /// <summary>0 = left, 1 = right, 2 = middle.</summary>
    void MouseButtonEx(int button, bool isDown);
}

public interface INarrationService
{
    bool IsAvailable { get; }
    string AvailabilityReason { get; }
    void Speak(string text, string? languageCode = null);
}

public interface IUpdateCheckService
{
    Task<UpdateCheckResult> CheckForUpdatesAsync(string? feedUrl, CancellationToken cancellationToken = default);
}

public interface ICrashLogService
{
    string LogDirectory { get; }
    bool HasPendingCrashReport { get; }
    void ClearPendingCrashFlag();
    void Log(DiagnosticLogLevel level, string message, Exception? exception = null);
    void WriteCrashReport(string source, Exception exception, string inputBackend, IReadOnlyList<PermissionItem> permissions);
    string ExportDiagnosticsZip(string outputZipPath);
    string ReadLogTail(int maxLines = 250);
    void ClearLogs();
    /// <summary>Deletes logs older than 10 days, keeps the newest crash reports and the folder under its size cap.</summary>
    int PruneOldLogs();
    /// <summary>Text of the newest crash report, or null.</summary>
    string? ReadLatestCrashReport();
}

public interface IPowerMenuProvider
{
    MenuNode CreatePowerCategory();
}

public interface ISoundFeedbackService
{
    void PlayHover();
    void PlayClick();
    void PlayAlarm();
    /// <summary>The navigation sound profile in use (a NavigationSounds id); set to the current theme's choice whenever a menu opens.</summary>
    string Profile { get; set; }
    /// <summary>Plays the hover and then the click sound of a profile, even when sound feedback is switched off (for the preview button).</summary>
    void Preview(string profileId);
}

public interface ILaunchHistoryService
{
    Task<IReadOnlyList<MenuNode>> GetRecentAsync(CancellationToken cancellationToken = default);
    Task RecordLaunchAsync(MenuNode node, CancellationToken cancellationToken = default);
}

public interface IMediaControlService
{
    MenuNode CreateMediaCategory();
    Task<LaunchResult> ExecuteAsync(MediaAction action, CancellationToken cancellationToken = default);
}

public interface IRunningAppsService
{
    Task<MenuNode> CreateRunningAppsCategoryAsync(CancellationToken cancellationToken = default);
    Task<LaunchResult> ActivateAsync(string identifier, CancellationToken cancellationToken = default);
}

public interface IMenuShortcutService
{
    Task<string> CreateShowMenuShortcutAsync(string executablePath, string? hotkey, CancellationToken cancellationToken = default);
    Task<string> CreateItemShortcutAsync(string executablePath, MenuNode node, string? hotkey, CancellationToken cancellationToken = default);
}

public interface IProfileSelectorService
{
    MenuNode ResolveActiveRoot(MenuConfig config, int screenCount);
    MenuProfile? ResolveActiveProfile(MenuConfig config, int screenCount);
}

public interface IKeyboardShortcutService
{
    Task<LaunchResult> SendShortcutAsync(string shortcut, CancellationToken cancellationToken = default);
}

public interface ISessionTimerService
{
    bool IsRunning { get; }
    TimeSpan Remaining { get; }
    string Label { get; }
    string FormattedRemaining { get; }
    event Action? TimerChanged;
    event Action<string>? TimerCompleted;
    void Start(TimeSpan duration, string label = "Timer");
    void AddTime(TimeSpan delta);
    void Stop();
    MenuNode CreateTimerCategory();
}

public interface IPresentationModeService
{
    bool IsActive { get; }
    event Action<bool>? StateChanged;
    MenuNode CreateFocusCategory();
    Task<LaunchResult> SetActiveAsync(bool active, CancellationToken cancellationToken = default);
    Task<LaunchResult> ToggleAsync(CancellationToken cancellationToken = default);
}

public interface IAudioDisplayService
{
    Task<MenuNode> CreateDevicesCategoryAsync(IReadOnlyList<string> displayNames, CancellationToken cancellationToken = default);
    Task<LaunchResult> ExecuteAudioActionAsync(string action, CancellationToken cancellationToken = default);
    Task<LaunchResult> ExecuteDisplayActionAsync(string action, CancellationToken cancellationToken = default);
}

/// <summary>Enumerates audio, pointing, keyboard and controller hardware and exposes the changes the OS allows.</summary>
public interface IDeviceInventoryService
{
    /// <summary>Audio outputs/inputs, mice, keyboards and controllers (displays come from the UI toolkit).</summary>
    Task<IReadOnlyList<DeviceInfo>> GetDevicesAsync(CancellationToken cancellationToken = default);

    /// <summary>Makes the audio device the system default. Where the OS offers no scripting hook this opens its sound settings.</summary>
    Task<LaunchResult> SetDefaultAudioDeviceAsync(DeviceKind kind, string id, CancellationToken cancellationToken = default);

    Task<int?> GetOutputVolumeAsync(CancellationToken cancellationToken = default);
    Task<LaunchResult> SetOutputVolumeAsync(int percent, CancellationToken cancellationToken = default);
    Task<LaunchResult> ToggleMicMuteAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens the OS settings page that manages this kind of device.</summary>
    LaunchResult OpenOsSettings(DeviceKind kind);

    /// <summary>True when <see cref="SetOutputVolumeAsync"/> can work on this OS.</summary>
    bool SupportsVolumeControl { get; }
}

/// <summary>Collects everything useful about the machine and OS the launcher runs on.</summary>
public interface ISystemInfoService
{
    Task<IReadOnlyList<SystemInfoEntry>> GetInfoAsync(CancellationToken cancellationToken = default);
}

/// <summary>Installs the SDL2 library that gives the launcher full game-controller support.</summary>
public interface ISdl2InstallService
{
    bool IsInstalled();

    /// <summary>What the install button does on this OS, e.g. "Install with Homebrew".</summary>
    string InstallLabel { get; }

    Task<LaunchResult> InstallAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default);
}
