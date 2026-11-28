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

public sealed record ControllerBatteryInfo(string Name, int? BatteryPercent, bool IsCharging);

public sealed record SystemBatterySnapshot(
    int? LaptopBatteryPercent,
    bool LaptopIsCharging,
    IReadOnlyList<ControllerBatteryInfo> Controllers);

public interface IBatteryStatusService
{
    SystemBatterySnapshot GetStatus();
}

public interface IGamepadInputService : IAsyncDisposable
{
    bool IsEnabled { get; }
    event Action<double, double>? StickMoved;
    event Action? ConfirmPressed;
    event Action? BackPressed;
    event Action<string>? ButtonPressed;
    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync();
    void Rumble(float strength = 0.4f, int durationMs = 45);
    void SetLightbarColor(byte r, byte g, byte b);
    IReadOnlyList<ControllerBatteryInfo> GetConnectedControllers();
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
