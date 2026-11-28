using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Resources;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Services;

public sealed class AppCoordinator
{
    private readonly IServiceProvider _services;
    private readonly IConfigStore _configStore;
    private readonly IProcessLauncher _processLauncher;
    private readonly IPlatformService _platform;
    private readonly ICapabilityService _capabilities;
    private readonly IIconDetector _iconDetector;
    private readonly ISoundFeedbackService _soundFeedback;
    private readonly ILaunchHistoryService _launchHistory;
    private readonly IMediaControlService _mediaControl;
    private readonly IRunningAppsService _runningApps;
    private readonly IGamepadInputService _gamepad;
    private readonly IProfileSelectorService _profileSelector;
    private readonly IKeyboardShortcutService _keyboardShortcutService;
    private readonly ISessionTimerService _timerService;
    private readonly IPresentationModeService _presentationService;
    private readonly IAudioDisplayService _audioDisplayService;
    private readonly IHelpPageProvider _helpPageProvider;
    private readonly ILogger<AppCoordinator> _logger;
    private readonly RadialMenuViewModel _radialMenuViewModel;

    private MenuConfig _currentConfig = new();
    public AppSettings CurrentSettings => _currentConfig.Settings;
    private readonly Dictionary<ScreenCorner, CornerDockWindow> _cornerWindows = new();
    private RadialMenuWindow? _radialWindow;
    private ClassicMenuWindow? _classicWindow;
    private TileMenuWindow? _tileWindow;
    private SpotlightMenuWindow? _spotlightWindow;
    private DockMenuWindow? _dockWindow;
    private ManageWindow? _manageWindow;
    private HelpWindow? _helpWindow;
    private Guid? _lastActiveProfileId;
    private DispatcherTimer? _profileMonitorTimer;

    public AppCoordinator(
        IServiceProvider services,
        IConfigStore configStore,
        IProcessLauncher processLauncher,
        IPlatformService platform,
        ICapabilityService capabilities,
        IIconDetector iconDetector,
        ISoundFeedbackService soundFeedback,
        ILaunchHistoryService launchHistory,
        IMediaControlService mediaControl,
        IRunningAppsService runningApps,
        IGamepadInputService gamepad,
        IBatteryStatusService batteryStatusService,
        IProfileSelectorService profileSelector,
        IKeyboardShortcutService keyboardShortcutService,
        ISessionTimerService timerService,
        IPresentationModeService presentationService,
        IAudioDisplayService audioDisplayService,
        IHelpPageProvider helpPageProvider,
        RadialMenuViewModel radialMenuViewModel,
        ILogger<AppCoordinator> logger)
    {
        _services = services;
        _configStore = configStore;
        _processLauncher = processLauncher;
        _platform = platform;
        _capabilities = capabilities;
        _iconDetector = iconDetector;
        _soundFeedback = soundFeedback;
        _launchHistory = launchHistory;
        _mediaControl = mediaControl;
        _runningApps = runningApps;
        _gamepad = gamepad;
        InputDeviceTracker.BatteryService = batteryStatusService;
        _profileSelector = profileSelector;
        _keyboardShortcutService = keyboardShortcutService;
        _timerService = timerService;
        _presentationService = presentationService;
        _audioDisplayService = audioDisplayService;
        _helpPageProvider = helpPageProvider;
        _radialMenuViewModel = radialMenuViewModel;
        _logger = logger;

        _timerService.TimerCompleted += label =>
        {
            if (_currentConfig.Settings.EnableGamepadRumble)
                _gamepad.Rumble(0.75f, 220);
            Dispatcher.UIThread.Post(() => ShowToast("Timer Finished", $"{label} completed!"));
        };

        _presentationService.StateChanged += active =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (active)
                {
                    foreach (var win in _cornerWindows.Values)
                        win.Hide();
                }
                else
                {
                    SyncCornerDocks();
                }
            });
        };

        WireGamepadEvents();
    }

    private void WireGamepadEvents()
    {
        _gamepad.StickMoved += (dx, dy) =>
        {
            InputDeviceTracker.NotifyGamepad(_currentConfig.Settings.ActiveControllerProfileKey, _gamepad.GetConnectedControllers());
            Dispatcher.UIThread.Post(() => _radialWindow?.HighlightByDirection(dx, dy));
        };
        _gamepad.ButtonPressed += buttonKey =>
        {
            InputDeviceTracker.NotifyGamepad(_currentConfig.Settings.ActiveControllerProfileKey, _gamepad.GetConnectedControllers());
            Dispatcher.UIThread.Post(() => HandleGamepadButton(buttonKey));
        };
    }

    private void HandleGamepadButton(string buttonKey)
    {
        var settings = _currentConfig.Settings;
        var profileKey = string.IsNullOrWhiteSpace(settings.ActiveControllerProfileKey)
            ? "Xbox"
            : settings.ActiveControllerProfileKey;

        var map = settings.ControllerProfiles.TryGetValue(profileKey, out var custom) && custom is not null
            ? custom
            : ControllerProfileDefaults.CreateDefaultMappings();

        if (!map.TryGetValue(buttonKey, out var action) || action == ControllerAction.None)
            return;

        switch (action)
        {
            case ControllerAction.OpenMenu:
                if (settings.OpenMenuWithController)
                    ShowRadialMenu();
                break;

            case ControllerAction.CloseMenu:
                HideAllMenus();
                break;

            case ControllerAction.Confirm:
                _radialWindow?.ActivateHoveredOrExpand();
                break;

            case ControllerAction.Back:
                if (_radialWindow is null)
                    return;
                if (_radialMenuViewModel.CanGoBack)
                    _radialMenuViewModel.GoBack();
                else
                    _radialWindow.Close();
                break;

            case ControllerAction.NavigateUp:
                _radialWindow?.HighlightByDirection(0, -1);
                break;
            case ControllerAction.NavigateDown:
                _radialWindow?.HighlightByDirection(0, 1);
                break;
            case ControllerAction.NavigateLeft:
                _radialWindow?.HighlightByDirection(-1, 0);
                break;
            case ControllerAction.NavigateRight:
                _radialWindow?.HighlightByDirection(1, 0);
                break;
            case ControllerAction.NextPage:
                _radialMenuViewModel.NextPage();
                break;
            case ControllerAction.PreviousPage:
                _radialMenuViewModel.PreviousPage();
                break;
        }
    }

    private void HideAllMenus()
    {
        _radialWindow?.Close();
        _tileWindow?.Close();
        _dockWindow?.Close();
        _spotlightWindow?.Close();
        _classicWindow?.Close();
    }

    public async Task InitializeAsync()
    {
        _currentConfig = await _configStore.LoadAsync();
        AppStrings.SetLanguage(_currentConfig.Settings.LanguageCode);
        ResolveAndApplyActiveProfile(showPopupIfChanged: false);
        SyncBackgroundShutdownMode(_currentConfig.Settings.RunInBackground);
        _radialMenuViewModel.RecentItems = await _launchHistory.GetRecentAsync();
        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true);
        await SyncGamepadStateAsync(_currentConfig.Settings.EnableGamepad);
        SyncCornerDocks();
        StartProfileMonitorTimer();
        _ = PopulateMissingAppIconsAsync(_currentConfig);
    }

    private void StartProfileMonitorTimer()
    {
        _profileMonitorTimer?.Stop();
        _profileMonitorTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _profileMonitorTimer.Tick += (_, _) =>
        {
            if (_currentConfig.Settings.EnableSmartProfiles)
                ResolveAndApplyActiveProfile(showPopupIfChanged: true);
        };
        _profileMonitorTimer.Start();
    }

    private MenuNode ResolveAndApplyActiveProfile(bool showPopupIfChanged)
    {
        var screenCount = _radialWindow?.Screens.ScreenCount
            ?? _manageWindow?.Screens.ScreenCount
            ?? 1;

        var activeProfile = _profileSelector.ResolveActiveProfile(_currentConfig, screenCount);
        var theme = activeProfile?.ThemeOverride ?? _currentConfig.Settings.Theme;
        var accent = !string.IsNullOrWhiteSpace(activeProfile?.AccentColorHexOverride)
            ? activeProfile.AccentColorHexOverride
            : _currentConfig.Settings.AccentColorHex;
        ThemeService.ApplyTheme(theme, accent);

        var activeId = activeProfile?.Id;
        if (activeId != _lastActiveProfileId)
        {
            _lastActiveProfileId = activeId;
            if (showPopupIfChanged && activeProfile is not null)
            {
                ShowToast("Profile Active", $"{activeProfile.Name} ({activeProfile.Trigger})");
                StartupSplashWindow.ShowSpecificAsset(
                    activeProfile.ActivationImageName,
                    activeProfile.ActivationSoundName,
                    _currentConfig.Settings.RemovedSplashAssets,
                    _platform);
            }
        }

        return activeProfile?.Root ?? _currentConfig.Root;
    }

    private static void SyncBackgroundShutdownMode(bool runInBackground)
    {
        // Lifetime is always explicit: hidden/persistent windows (corner docks, splash) make OnLastWindowClose
        // unreliable, and it would also kill an auto-started instance right after its splash closes.
        // "Run in background = off" is implemented by CheckBackgroundExit() instead.
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
    }

    /// <summary>
    /// When "Run in background" is off, the app exits once the user has used a menu/settings window and
    /// every one of them is closed again. When it is on, the app stays resident in the tray / menu bar.
    /// </summary>
    private void OnTrackedWindowClosed()
    {
        // A tracked window only closes after the user opened it, so the splash / auto-start instance never exits here.
        _ = Task.Run(async () =>
        {
            await Task.Delay(1500); // let a follow-up window (e.g. Manage after menu) or a launch finish
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_currentConfig.Settings.RunInBackground)
                    return;
                if (_radialWindow is not null || _classicWindow is not null || _tileWindow is not null ||
                    _spotlightWindow is not null || _dockWindow is not null || _manageWindow is not null ||
                    _helpWindow is not null)
                    return;
                if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
                {
                    _logger.LogInformation("Run in background is off and no window is open; exiting.");
                    Quit(desktop);
                }
            });
        });
    }

    private void SyncCornerDocks()
    {
        if (!_currentConfig.Settings.ShowCornerDocks)
        {
            foreach (var win in _cornerWindows.Values)
                win.Close();
            _cornerWindows.Clear();
            return;
        }

        var tree = new MenuTreeService();
        foreach (var corner in Enum.GetValues<ScreenCorner>())
        {
            _currentConfig.Settings.CornerAssignments.TryGetValue(corner, out var nodeId);
            var node = nodeId is { } id ? tree.FindNode(_currentConfig.Root, id) : null;

            if (node is null)
            {
                if (_cornerWindows.Remove(corner, out var existing))
                    existing.Close();
                continue;
            }

            if (_cornerWindows.TryGetValue(corner, out var dock))
            {
                dock.UpdateNode(node, _currentConfig.Settings);
            }
            else
            {
                var newDock = new CornerDockWindow(corner, node, _currentConfig.Settings);
                newDock.NodeActivated += activated =>
                {
                    if (activated.Type == MenuNodeType.Category)
                        ShowRadialMenu();
                    else
                        _ = LaunchNodeAsync(activated);
                };
                newDock.Closed += (_, _) => _cornerWindows.Remove(corner);
                _cornerWindows[corner] = newDock;
                newDock.Show();
            }
        }
    }

    private async Task SyncGamepadStateAsync(bool enabled)
    {
        if (enabled && !_gamepad.IsEnabled)
            await _gamepad.StartAsync();
        else if (!enabled && _gamepad.IsEnabled)
            await _gamepad.StopAsync();
    }

    private async Task PopulateMissingAppIconsAsync(MenuConfig config)
    {
        var updated = await PopulateIconsRecursiveAsync(config.Root);
        if (updated)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
                _radialMenuViewModel.LoadConfig(config, resetNavigation: false));
        }
    }

    private async Task<bool> PopulateIconsRecursiveAsync(MenuNode node)
    {
        var changed = false;
        if (node.Type == MenuNodeType.App &&
            string.IsNullOrWhiteSpace(node.IconPath) &&
            !string.IsNullOrWhiteSpace(node.AppDetails?.Command))
        {
            var detected = await _iconDetector.DetectIconAsync(node.AppDetails.Command).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(detected))
            {
                node.IconPath = detected;
                changed = true;
            }
        }

        foreach (var child in node.Children)
        {
            if (await PopulateIconsRecursiveAsync(child).ConfigureAwait(false))
                changed = true;
        }

        return changed;
    }

    public Task HandleCommandAsync(AppCommand command)
    {
        return Dispatcher.UIThread.InvokeAsync(() =>
        {
            switch (command)
            {
                case AppCommand.Show:
                    ShowRadialMenu();
                    break;
                case AppCommand.Manage:
                    ShowManageWindow(0);
                    break;
                case AppCommand.Help:
                    ShowHelpWindow();
                    break;
            }
        }).GetTask();
    }

    public Task HandleLaunchNodeByIdAsync(Guid nodeId)
    {
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var tree = new MenuTreeService();
            var node = tree.FindNode(_currentConfig.Root, nodeId);
            if (node is null)
            {
                foreach (var profile in _currentConfig.Profiles)
                {
                    node = tree.FindNode(profile.Root, nodeId);
                    if (node is not null)
                        break;
                }
            }

            if (node is null)
            {
                _logger.LogWarning("Requested launch node {NodeId} was not found in configuration.", nodeId);
                return;
            }

            if (node.Type == MenuNodeType.Category)
            {
                ShowRadialMenu();
                _radialMenuViewModel.OpenCategory(node);
                return;
            }

            await LaunchNodeAsync(node);
        });
    }

    public async void SwitchMenuStyle(MenuStyleMode mode)
    {
        _currentConfig.Settings.MenuStyle = mode;
        await _configStore.SaveAsync(_currentConfig);
        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: false);
        _logger.LogInformation("Switched menu style preference to {Mode}.", mode);
    }

    public async void ShowRadialMenu()
    {
        _radialMenuViewModel.RecentItems = await _launchHistory.GetRecentAsync();
        if (_currentConfig.Settings.ShowRunningApps)
            _radialMenuViewModel.RunningAppsCategory = await _runningApps.CreateRunningAppsCategoryAsync();
        else
            _radialMenuViewModel.RunningAppsCategory = null;

        if (_currentConfig.Settings.ShowDeviceSwitcherMenu)
        {
            var screens = (_radialWindow?.Screens.All ?? _manageWindow?.Screens.All)
                ?.Select(s => s.DisplayName)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .ToList() ?? new List<string>();
            _radialMenuViewModel.DevicesCategory = await _audioDisplayService.CreateDevicesCategoryAsync(screens);
        }
        else
        {
            _radialMenuViewModel.DevicesCategory = null;
        }

        InputDeviceTracker.LatestSettings = _currentConfig.Settings;
        if (_currentConfig.Settings.EnableGamepad)
        {
            if (_currentConfig.Settings.EnableGamepadRumble)
                _gamepad.Rumble(0.35f, 65);
            if (Avalonia.Media.Color.TryParse(_currentConfig.Settings.AccentColorHex, out var accent))
                _gamepad.SetLightbarColor(accent.R, accent.G, accent.B);
        }

        var effectiveStyle = _capabilities.ResolveEffectiveStyle(_currentConfig.Settings.MenuStyle);

        if (effectiveStyle == MenuStyleMode.Windows8Tiles)
        {
            ShowTileMenu();
            return;
        }

        if (effectiveStyle == MenuStyleMode.Spotlight)
        {
            ShowSpotlightMenu();
            return;
        }

        if (effectiveStyle == MenuStyleMode.DockBar)
        {
            ShowDockMenu();
            return;
        }

        if (effectiveStyle == MenuStyleMode.Classic)
        {
            var reason = _currentConfig.Settings.MenuStyle == MenuStyleMode.Auto && !_capabilities.IsTransparencySupported()
                ? "Transparency is not supported on this desktop; using Classic UI."
                : null;
            ShowClassicMenu(reason);
            return;
        }

        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);

        if (_radialWindow is not null)
        {
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true, effectiveRoot: activeRoot);
            _radialWindow.PrepareAndShow();
            return;
        }

        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true, effectiveRoot: activeRoot);
        _radialWindow = new RadialMenuWindow(_radialMenuViewModel, _platform, _capabilities, _soundFeedback);
        _radialWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _radialWindow.ManageRequested += () => ShowManageWindow(0);
        _radialWindow.SettingsRequested += () => ShowManageWindow(1);
        _radialWindow.SliceCrossed += () =>
        {
            if (_currentConfig.Settings.EnableGamepadRumble)
                _gamepad.Rumble(0.25f, 30);
        };
        _radialWindow.TransparencyFallbackRequested += reason =>
        {
            _logger.LogWarning("Transparency fallback triggered: {Reason}", reason);
            ShowClassicMenu(reason);
        };
        _radialWindow.Closed += (_, _) => { _radialWindow = null; OnTrackedWindowClosed(); };
        _radialWindow.PrepareAndShow();
    }

    private void ShowClassicMenu(string? fallbackReason = null)
    {
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);

        if (_classicWindow is not null)
        {
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true, effectiveRoot: activeRoot);
            _classicWindow.PrepareAndShow(fallbackReason);
            return;
        }

        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true, effectiveRoot: activeRoot);
        _classicWindow = new ClassicMenuWindow(_radialMenuViewModel, _soundFeedback);
        _classicWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _classicWindow.ManageRequested += () => ShowManageWindow(0);
        _classicWindow.SettingsRequested += () => ShowManageWindow(1);
        _classicWindow.Closed += (_, _) => { _classicWindow = null; OnTrackedWindowClosed(); };
        _classicWindow.PrepareAndShow(fallbackReason);
    }

    private void ShowTileMenu()
    {
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);

        if (_tileWindow is not null)
        {
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true, effectiveRoot: activeRoot);
            _tileWindow.PrepareAndShow();
            return;
        }

        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true, effectiveRoot: activeRoot);
        _tileWindow = new TileMenuWindow(_radialMenuViewModel, _capabilities, _soundFeedback);
        _tileWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _tileWindow.ManageRequested += () => ShowManageWindow(0);
        _tileWindow.SettingsRequested += () => ShowManageWindow(1);
        _tileWindow.Closed += (_, _) => { _tileWindow = null; OnTrackedWindowClosed(); };
        _tileWindow.PrepareAndShow();
    }

    private void ShowSpotlightMenu()
    {
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);
        if (_spotlightWindow is not null)
        {
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true, effectiveRoot: activeRoot);
            _spotlightWindow.PrepareAndShow();
            return;
        }

        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true, effectiveRoot: activeRoot);
        _spotlightWindow = new SpotlightMenuWindow(_radialMenuViewModel, _capabilities, _soundFeedback);
        _spotlightWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _spotlightWindow.ManageRequested += () => ShowManageWindow(0);
        _spotlightWindow.SettingsRequested += () => ShowManageWindow(1);
        _spotlightWindow.Closed += (_, _) => { _spotlightWindow = null; OnTrackedWindowClosed(); };
        _spotlightWindow.PrepareAndShow();
    }

    private void ShowDockMenu()
    {
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);
        if (_dockWindow is not null)
        {
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true, effectiveRoot: activeRoot);
            _dockWindow.PrepareAndShow();
            return;
        }

        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: true, effectiveRoot: activeRoot);
        _dockWindow = new DockMenuWindow(_radialMenuViewModel, _capabilities, _soundFeedback);
        _dockWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _dockWindow.ManageRequested += () => ShowManageWindow(0);
        _dockWindow.SettingsRequested += () => ShowManageWindow(1);
        _dockWindow.Closed += (_, _) => { _dockWindow = null; OnTrackedWindowClosed(); };
        _dockWindow.PrepareAndShow();
    }

    public async void ShowManageWindow(int initialTabIndex = 0)
    {
        if (_manageWindow is not null)
        {
            _manageWindow.SelectTab(initialTabIndex);
            WindowFocusHelper.BringToFront(_manageWindow);
            return;
        }

        var vm = _services.GetRequiredService<ManageViewModel>();
        await vm.LoadAsync();

        vm.ConfigSaved += async updatedConfig =>
        {
            _currentConfig = updatedConfig;
            AppStrings.SetLanguage(updatedConfig.Settings.LanguageCode);
            ThemeService.ApplyTheme(updatedConfig.Settings.Theme, updatedConfig.Settings.AccentColorHex);
            SyncBackgroundShutdownMode(updatedConfig.Settings.RunInBackground);
            _radialMenuViewModel.LoadConfig(updatedConfig, resetNavigation: false);
            ResetCachedMenuWindows();
            await SyncGamepadStateAsync(updatedConfig.Settings.EnableGamepad);
            SyncCornerDocks();
        };
        vm.RequestOpenHelp += ShowHelpWindow;
        vm.LaunchFailed += (appName, msg) => ShowToast($"Failed to launch {appName}", msg);
        vm.TestPopupRequested += (title, msg) => ShowToast(title, msg);

        _manageWindow = new ManageWindow(vm, initialTabIndex);
        _manageWindow.Closed += (_, _) => { _manageWindow = null; OnTrackedWindowClosed(); };
        _manageWindow.Show();
        WindowFocusHelper.BringToFront(_manageWindow);
    }

    private void ResetCachedMenuWindows()
    {
        _radialWindow?.Close();
        _radialWindow = null;
        _classicWindow?.Close();
        _classicWindow = null;
        _tileWindow?.Close();
        _tileWindow = null;
        _spotlightWindow?.Close();
        _spotlightWindow = null;
        _dockWindow?.Close();
        _dockWindow = null;
    }

    public void ShowHelpWindow()
    {
        if (_helpWindow is not null)
        {
            WindowFocusHelper.BringToFront(_helpWindow);
            return;
        }

        _helpWindow = new HelpWindow(_helpPageProvider);
        _helpWindow.Closed += (_, _) => { _helpWindow = null; OnTrackedWindowClosed(); };
        _helpWindow.Show();
        WindowFocusHelper.BringToFront(_helpWindow);
    }

    public void Quit(IClassicDesktopStyleApplicationLifetime lifetime)
    {
        foreach (var win in _cornerWindows.Values)
            win.Close();
        _cornerWindows.Clear();
        _radialWindow?.Close();
        _classicWindow?.Close();
        _tileWindow?.Close();
        _spotlightWindow?.Close();
        _dockWindow?.Close();
        _manageWindow?.Close();
        _helpWindow?.Close();
        lifetime.Shutdown();
    }

    private async Task LaunchNodeAsync(MenuNode node)
    {
        if (node.AppDetails is null)
            return;

        if (node.AppDetails.RequireConfirmation)
        {
            var confirmed = await ShowLaunchConfirmationAsync(node.Name);
            if (!confirmed)
                return;
        }

        LaunchResult result;
        if (node.AppDetails.LaunchType == LaunchType.MediaAction &&
            Enum.TryParse<MediaAction>(node.AppDetails.Command, out var mediaAction))
        {
            result = await _mediaControl.ExecuteAsync(mediaAction);
        }
        else if (node.AppDetails.LaunchType == LaunchType.RunningApp)
        {
            result = await _runningApps.ActivateAsync(node.AppDetails.Command);
        }
        else if (node.AppDetails.LaunchType == LaunchType.KeyboardShortcut)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _radialWindow?.Hide();
                _classicWindow?.Hide();
                _tileWindow?.Hide();
            });
            await Task.Delay(80);
            result = await _keyboardShortcutService.SendShortcutAsync(node.AppDetails.Command);
        }
        else if (node.AppDetails.LaunchType == LaunchType.TimerAction)
        {
            result = await HandleTimerActionAsync(node.AppDetails.Command);
        }
        else if (node.AppDetails.LaunchType == LaunchType.FocusAction)
        {
            var cmd = node.AppDetails.Command.Trim().ToLowerInvariant();
            result = cmd switch
            {
                "on" => await _presentationService.SetActiveAsync(true),
                "off" => await _presentationService.SetActiveAsync(false),
                _ => await _presentationService.ToggleAsync()
            };
            if (result.Success)
                ShowToast("Presentation Mode", _presentationService.IsActive ? "Presentation Mode ON (Docks hidden)" : "Presentation Mode OFF");
        }
        else if (node.AppDetails.LaunchType == LaunchType.AudioDeviceAction)
        {
            result = await _audioDisplayService.ExecuteAudioActionAsync(node.AppDetails.Command);
            if (result.Success)
                ShowToast("Audio", node.Name);
        }
        else if (node.AppDetails.LaunchType == LaunchType.DisplayAction)
        {
            var cmd = node.AppDetails.Command.Trim();
            if (cmd.StartsWith("screen:", StringComparison.OrdinalIgnoreCase))
            {
                var screenName = cmd["screen:".Length..].Trim();
                _currentConfig.Settings.ScreenMode = ScreenPreference.SpecificScreen;
                _currentConfig.Settings.PreferredScreenName = screenName;
                await _configStore.SaveAsync(_currentConfig);
                ShowToast("Target Display", $"Menu output switched to {screenName}");
                result = LaunchResult.Ok();
            }
            else
            {
                result = await _audioDisplayService.ExecuteDisplayActionAsync(cmd);
            }
        }
        else
        {
            result = await _processLauncher.LaunchAsync(node.AppDetails);
            if (result.Success)
                await _launchHistory.RecordLaunchAsync(node);
        }

        if (!result.Success)
        {
            _logger.LogWarning("Launch failed for {AppName}: {Error}", node.Name, result.ErrorMessage);
            await Dispatcher.UIThread.InvokeAsync(() =>
                ShowToast($"Could not launch {node.Name}", result.ErrorMessage ?? "Unknown error."));
        }
    }

    private async Task<LaunchResult> HandleTimerActionAsync(string command)
    {
        var cmd = command.Trim().ToLowerInvariant();
        if (cmd == "stop")
        {
            _timerService.Stop();
            ShowToast("Timer", "Timer stopped.");
            return LaunchResult.Ok();
        }

        if (cmd == "custom")
        {
            var minutes = await ShowCustomTimerDialogAsync();
            if (minutes is > 0)
            {
                _timerService.Start(TimeSpan.FromMinutes(minutes.Value), "Custom");
                ShowToast("Timer Started", $"Counting down {minutes.Value} min");
            }
            return LaunchResult.Ok();
        }

        if (cmd.StartsWith("start:", StringComparison.Ordinal) &&
            int.TryParse(cmd["start:".Length..], out var mins) && mins > 0)
        {
            _timerService.Start(TimeSpan.FromMinutes(mins), mins <= 10 ? "Break" : "Focus");
            ShowToast("Timer Started", $"Counting down {mins} min");
            return LaunchResult.Ok();
        }

        if (cmd.StartsWith("add:", StringComparison.Ordinal) &&
            int.TryParse(cmd["add:".Length..], out var addMins) && addMins > 0)
        {
            _timerService.AddTime(TimeSpan.FromMinutes(addMins));
            ShowToast("Timer Updated", $"Added {addMins} min ({_timerService.FormattedRemaining})");
            return LaunchResult.Ok();
        }

        return LaunchResult.Fail($"Unknown timer command: {command}");
    }

    private static Task<int?> ShowCustomTimerDialogAsync()
    {
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var tcs = new TaskCompletionSource<int?>();
            var numBox = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 240,
                Value = 15,
                Increment = 1,
                FormatString = "0",
                MinWidth = 140,
                MinHeight = 40
            };

            var startBtn = new Button { Content = "Start Timer", MinWidth = 110, MinHeight = 42 };
            var cancelBtn = new Button { Content = "Cancel", MinWidth = 90, MinHeight = 42 };
            var dialog = new Window
            {
                Title = "Custom Timer (minutes)",
                Width = 340,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                Topmost = true,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Content = new StackPanel
                {
                    Margin = new Thickness(18),
                    Spacing = 12,
                    Children =
                    {
                        new TextBlock { Text = "Enter timer duration in minutes:", FontWeight = FontWeight.Medium },
                        numBox,
                        new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right,
                            Spacing = 8,
                            Children = { cancelBtn, startBtn }
                        }
                    }
                }
            };

            startBtn.Click += (_, _) => { tcs.TrySetResult((int)Math.Round(numBox.Value ?? 15)); dialog.Close(); };
            cancelBtn.Click += (_, _) => { tcs.TrySetResult(null); dialog.Close(); };
            dialog.Closed += (_, _) => tcs.TrySetResult(null);
            dialog.Show();
            WindowFocusHelper.BringToFront(dialog, numBox);
            return await tcs.Task;
        });
    }

    private Task<bool> ShowLaunchConfirmationAsync(string appName)
    {
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var blurPercent = Math.Clamp(_currentConfig.Settings.BlurStrengthPercent, 0, 100);
            var useBlur = blurPercent > 0 && _capabilities.IsBlurSupported();

            var tcs = new TaskCompletionSource<bool>();
            var dialog = new Window
            {
                Title = "Confirm Action",
                Width = 420,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                SystemDecorations = SystemDecorations.None,
                ExtendClientAreaToDecorationsHint = true,
                ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome,
                ExtendClientAreaTitleBarHeightHint = -1,
                TransparencyLevelHint = useBlur
                    ? new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent }
                    : new[] { WindowTransparencyLevel.Transparent },
                Background = Brushes.Transparent,
                Topmost = true,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterScreen
            };

            var app = Application.Current;
            var theme = app?.ActualThemeVariant ?? ThemeVariant.Dark;
            var isDark = theme == ThemeVariant.Dark;

            IBrush GetBrush(string key, Color fallback)
            {
                if (app is not null && app.TryGetResource(key, theme, out var val) && val is IBrush b)
                    return b;
                return new SolidColorBrush(fallback);
            }

            var accentBrush = GetBrush("ThemeAccentBrush", isDark ? Color.Parse("#F59E0B") : Color.Parse("#B45309"));
            var baseSurfaceColor = isDark ? Color.Parse("#23262B") : Color.Parse("#F5F3EE");
            var surfaceBrush = useBlur
                ? new SolidColorBrush(Color.FromArgb(
                    (byte)Math.Clamp(Math.Round(245 - (blurPercent / 100.0) * 165), 75, 245),
                    baseSurfaceColor.R,
                    baseSurfaceColor.G,
                    baseSurfaceColor.B))
                : GetBrush("ThemeSurfaceBrush", baseSurfaceColor);
            var cardBrush = GetBrush("ThemeCardBrush", isDark ? Color.Parse("#2F343C") : Color.Parse("#E4E0D8"));
            var borderBrush = GetBrush("ThemeBorderBrush", isDark ? Color.Parse("#4E5561") : Color.Parse("#B9B3A7"));
            var textBrush = GetBrush("ThemeTextBrush", isDark ? Color.Parse("#E8EAED") : Color.Parse("#26292E"));
            var mutedBrush = GetBrush("ThemeMutedTextBrush", isDark ? Color.Parse("#A8B0BC") : Color.Parse("#525760"));
            IBrush confirmTextBrush = isDark ? new SolidColorBrush(Color.Parse("#1E2126")) : Brushes.White;

            var iconBadge = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(22),
                Background = cardBrush,
                BorderBrush = accentBrush,
                BorderThickness = new Thickness(1.5),
                Child = new PathIcon
                {
                    Data = BuiltInIcons.GetGeometry("builtin:power"),
                    Width = 20,
                    Height = 20,
                    Foreground = accentBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };

            var headerStack = new StackPanel
            {
                Spacing = 2,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock
                    {
                        Text = "Confirm Action",
                        FontSize = 17,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = textBrush
                    },
                    new TextBlock
                    {
                        Text = "Please confirm before running this command",
                        FontSize = 12,
                        Foreground = mutedBrush
                    }
                }
            };

            var headerGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                ColumnSpacing = 14,
                Children = { iconBadge, headerStack }
            };
            Grid.SetColumn(headerStack, 1);

            var cancelBtn = new Button
            {
                Content = "Cancel",
                MinHeight = 48,
                CornerRadius = new CornerRadius(10),
                Background = cardBrush,
                Foreground = textBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1),
                FontWeight = FontWeight.Medium,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };

            var confirmBtn = new Button
            {
                Content = "Confirm",
                MinHeight = 48,
                CornerRadius = new CornerRadius(10),
                Background = accentBrush,
                Foreground = confirmTextBrush,
                FontWeight = FontWeight.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };

            var buttonsGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*"),
                ColumnSpacing = 12,
                Children = { cancelBtn, confirmBtn }
            };
            Grid.SetColumn(confirmBtn, 1);

            confirmBtn.Click += (_, _) => { tcs.TrySetResult(true); dialog.Close(); };
            cancelBtn.Click += (_, _) => { tcs.TrySetResult(false); dialog.Close(); };
            dialog.Closed += (_, _) => tcs.TrySetResult(false);
            MenuNavigationKeyHelper.AttachButtonRowNavigation(
                dialog,
                _currentConfig.Settings,
                initialIndex: 1,
                onCancel: () => { tcs.TrySetResult(false); dialog.Close(); },
                cancelBtn,
                confirmBtn);

            dialog.Content = new Border
            {
                Margin = new Thickness(12),
                Padding = new Thickness(24),
                CornerRadius = new CornerRadius(16),
                Background = surfaceBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1.5),
                Child = new StackPanel
                {
                    Spacing = 18,
                    Children =
                    {
                        headerGrid,
                        new Border
                        {
                            Padding = new Thickness(14, 12),
                            CornerRadius = new CornerRadius(10),
                            Background = cardBrush,
                            Child = new TextBlock
                            {
                                Text = $"Are you sure you want to run \"{appName}\"?",
                                FontSize = 14.5,
                                Foreground = textBrush,
                                TextWrapping = TextWrapping.Wrap
                            }
                        },
                        buttonsGrid
                    }
                }
            };

            dialog.Show();
            dialog.Activate();
            return await tcs.Task;
        });
    }

    private void ShowToast(string title, string message)
    {
        var toast = new ToastNotificationWindow();
        toast.ShowToast(title, message);
    }
}
