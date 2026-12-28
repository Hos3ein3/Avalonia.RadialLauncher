using System.Diagnostics;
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
using RadialLauncher.App.Views.XboxX;
using RadialLauncher.App.Views.XboxOne;
using RadialLauncher.App.Views.PS4;
using RadialLauncher.App.Views.Xbox360;
using RadialLauncher.App.Views.Switch2;
using RadialLauncher.App.Views.Switch;
using RadialLauncher.App.Views.Ps3;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Services;

public sealed partial class AppCoordinator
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
    private readonly IPermissionService _permissions;
    private readonly ISyntheticInputService _syntheticInput;
    private readonly INarrationService _narration;
    private readonly IUpdateCheckService _updateCheck;
    private readonly ICrashLogService _crashLog;
    private readonly ILogger<AppCoordinator> _logger;
    private readonly RadialMenuViewModel _radialMenuViewModel;

    private MenuConfig _currentConfig = new();
    public AppSettings CurrentSettings => _currentConfig.Settings;
    private readonly Dictionary<ScreenCorner, CornerDockWindow> _cornerWindows = new();
    private readonly HashSet<string> _heldGamepadButtons = new(StringComparer.OrdinalIgnoreCase);
    private bool _isGamepadMouseMode;
    private RadialLauncher.App.Services.Browser.BrowserService? _browserService;

    private bool BrowserExternalActive() => _browserService?.ExternalActive(ForegroundProcess.CurrentName()) == true;

    /// <summary>Opens web pages in the browser chosen in Features &amp; System (built-in, app window or system).</summary>
    public RadialLauncher.App.Services.Browser.BrowserService Browser => _browserService ??= CreateBrowserService();

    private RadialLauncher.App.Services.Browser.BrowserService CreateBrowserService()
    {
        var service = new RadialLauncher.App.Services.Browser.BrowserService(() => _currentConfig.Settings, _platform.GetAppDataDirectory(),
            (title, message) => ShowToast(title, message),
            bookmarks =>
            {
                _currentConfig.Settings.BrowserBookmarks = bookmarks.Select(b => new BrowserBookmark(b.Title, b.Url)).ToList();
                _ = _configStore.SaveAsync(_currentConfig);
            });
        service.MenuHost = () => ActiveNonRadialMenu() as RadialLauncher.App.Services.Browser.IBrowserHost;          // "inside the menu" opens the browser as a page of the menu on screen
        service.AddressBarRequested += () => Dispatcher.UIThread.Post(() => { if (_currentConfig.Settings.EnableOnScreenKeyboard && _oskWindow is not { IsVisible: true }) ToggleOnScreenKeyboard(); });
        return service;
    }
    private bool _touchpadClickHeld;
    private bool _touchpadClickRight;

    /// <summary>The touchpad should move the cursor now: switched on, no launcher window in front, not in an excepted program.</summary>
    private bool TouchpadMouseActive()
    {
        var s = _currentConfig.Settings;
        return s.EnableTouchpadMouse && !IsAnyMenuVisible() && DialogOverlay.Top is null && _oskWindow is not { IsVisible: true }
               && !s.IsGamepadMouseExcepted(ForegroundProcess.CurrentName());
    }

    /// <summary>The stick should move the cursor now: mouse mode was toggled on, or "always on" while no menu is open — never in a program on the exception list.</summary>
    private bool GamepadMouseActive()
    {
        var s = _currentConfig.Settings;
        if (!s.EnableGamepadMouse)
            return false;
        if (s.IsGamepadMouseExcepted(ForegroundProcess.CurrentName()))
            return false;
        return _isGamepadMouseMode || (s.GamepadMouseAlwaysOn && !IsAnyMenuVisible());
    }
    private bool _fullscreenWarningShown;
    private MouseModeIndicatorWindow? _mouseIndicatorWindow;
    private OnScreenKeyboardWindow? _oskWindow;
    private RadialMenuWindow? _radialWindow;
    private ClassicMenuWindow? _classicWindow;
    private TileMenuWindow? _tileWindow;
    private SpotlightMenuWindow? _spotlightWindow;
    private DockMenuWindow? _dockWindow;
    private CarouselMenuWindow? _carouselWindow;
    private ConsoleMenuWindow? _consoleWindow;
    private Views.PS5.Ps5HomeWindow? _ps5Window;
    private ManageWindow? _manageWindow;
    private HelpWindow? _helpWindow;
    private Guid? _lastActiveProfileId;
    private DispatcherTimer? _profileMonitorTimer;
    private IFocusManager? _focusManager;
    private GlobalHotkeyService? _globalHotkey;
    private bool _suppressNextRestore;
    private bool _restoreFailureWarned;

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
        IPermissionService permissions,
        ISyntheticInputService syntheticInput,
        INarrationService narration,
        IUpdateCheckService updateCheck,
        ICrashLogService crashLog,
        RadialMenuViewModel radialMenuViewModel,
        ILogger<AppCoordinator> logger)
    {
        _services = services;
        UpdateInstallHandler = r => PromptInstallUpdateAsync(r);
        _configStore = configStore;
        _processLauncher = processLauncher;
        _platform = platform;
        ScreenScale.CursorProvider = () => _platform.TryGetCursorPosition();
        _capabilities = capabilities;
        _iconDetector = iconDetector;
        _soundFeedback = soundFeedback;
        SoundPreviewHost.Current = soundFeedback;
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
        _permissions = permissions;
        _syntheticInput = syntheticInput;
        _narration = narration;
        _updateCheck = updateCheck;
        _crashLog = crashLog;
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

    private DateTime _lastDeviceNotifyUtc = DateTime.MinValue;

    /// <summary>Detects which controller family is in use. Runs on the UI thread, at most every 1.5 s (it queries the controller).</summary>
    private void NotifyGamepadThrottled()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastDeviceNotifyUtc).TotalSeconds < 1.5)
            return;

        _lastDeviceNotifyUtc = now;
        InputDeviceTracker.NotifyGamepad(_currentConfig.Settings.ActiveControllerProfileKey, _gamepad.GetConnectedControllers());
    }

    // The gamepad service raises these events on its polling thread. Nothing here may touch windows or other UI objects from
    // that thread (Avalonia throws, which used to end the polling loop for good): everything is posted to the UI thread first.
    private void WireGamepadEvents()
    {
        DialogOverlay.TextInputRequested += () => Dispatcher.UIThread.Post(() => { if (_currentConfig.Settings.EnableOnScreenKeyboard && _oskWindow is not { IsVisible: true }) ToggleOnScreenKeyboard(); });
        _gamepad.TouchpadMoved += (dx, dy) => Dispatcher.UIThread.Post(() =>
        {
            if (!TouchpadMouseActive())
                return;
            var k = _currentConfig.Settings.TouchpadMouseSensitivity;
            var mx = (int)Math.Round(dx * k * 0.6);
            var my = (int)Math.Round(dy * k * 0.6);
            if (mx != 0 || my != 0)
                _syntheticInput.MoveMouseRelative(mx, my);
        });
        _gamepad.TouchpadTapped += fingers => Dispatcher.UIThread.Post(() =>
        {
            if (!TouchpadMouseActive())
                return;
            var s = _currentConfig.Settings;
            var right = fingers >= 2;
            if (right ? !s.TouchpadTwoFingerRightClick : !s.TouchpadTapToClick)
                return;
            _syntheticInput.MouseButton(isRightButton: right, isDown: true);
            _syntheticInput.MouseButton(isRightButton: right, isDown: false);
        });
        _gamepad.StickMoved += (dx, dy) =>
        {
            if (Math.Abs(dx) + Math.Abs(dy) > 0.45)
                InputDeviceTracker.LastGamepadActivityUtc = DateTime.UtcNow;       // keys / clicks the stick causes are not the keyboard
            if (Math.Abs(dx) + Math.Abs(dy) > 0.45)
                Dispatcher.UIThread.Post(() => { _screenSaver?.NotifyControllerActivity(); if (_screenSaver?.IsShowing == true) _screenSaver.Stop(); });
            if (_oskWindow is { IsVisible: true })
            {
                Dispatcher.UIThread.Post(() => HandleOskStick(dx, dy, leftStick: true));
                return;
            }

            if (DialogOverlay.Top is not null)
            {
                Dispatcher.UIThread.Post(() => DialogOverlay.HandleStick(dx, dy));
                return;
            }

            if (OpenReadMoreSheet is { } readSheet)
            {
                Dispatcher.UIThread.Post(() => readSheet.ScrollByStick(dy));         // the sticks scroll the Read more page
                return;
            }

            if (_browserService?.ActiveView is not null || BrowserExternalActive())
            {
                Dispatcher.UIThread.Post(() => HandleMouseMoveStick(dx, dy));          // the left stick is the cursor in the browser
                return;
            }

            if (GamepadMouseActive())
            {
                if (_currentConfig.Settings.GamepadMouseStick == GamepadStickChoice.Left)
                    Dispatcher.UIThread.Post(() => HandleMouseMoveStick(dx, dy));
                else
                    Dispatcher.UIThread.Post(() => HandleMouseScrollStick(dy));
                return;
            }

            Dispatcher.UIThread.Post(() => HandleLeftStick(dx, dy));
        };
        _gamepad.RightStickMoved += (dx, dy) =>
        {
            if (Math.Abs(dx) + Math.Abs(dy) > 0.45)
                InputDeviceTracker.LastGamepadActivityUtc = DateTime.UtcNow;
            if (_oskWindow is { IsVisible: true })
            {
                Dispatcher.UIThread.Post(() => HandleOskStick(dx, dy, leftStick: false));
                return;
            }

            if (DialogOverlay.Top is not null)
            {
                Dispatcher.UIThread.Post(() => DialogOverlay.HandleScroll(dy));
                return;
            }

            if (OpenReadMoreSheet is { } readSheetR)
            {
                Dispatcher.UIThread.Post(() => readSheetR.ScrollByStick(dy));
                return;
            }

            if (_browserService?.ActiveView is not null || BrowserExternalActive())
            {
                Dispatcher.UIThread.Post(() => HandleMouseScrollStick(dy));            // the right stick scrolls the page
                return;
            }

            if (GamepadMouseActive())
            {
                if (_currentConfig.Settings.GamepadMouseStick == GamepadStickChoice.Right)
                    Dispatcher.UIThread.Post(() => HandleMouseMoveStick(dx, dy));
                else
                    Dispatcher.UIThread.Post(() => HandleMouseScrollStick(dy));
                return;
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (HasMappedStick(_currentConfig.Settings, "RStick"))
                    EmitMappedStickPress("RStick", dx, dy);
            });
        };
        _gamepad.ButtonPressed += buttonKey =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                _screenSaver?.NotifyControllerActivity();
                InputDeviceTracker.LastGamepadActivityUtc = DateTime.UtcNow;
                _heldGamepadButtons.Add(buttonKey);
                NotifyGamepadThrottled();
                if (buttonKey == "Touchpad" && TouchpadMouseActive())
                {
                    // pressing the pad in = a click held while it is held; the right half is the right button (like a laptop)
                    _touchpadClickRight = _currentConfig.Settings.TouchpadPressRightSide && _gamepad.TouchpadX > 0.5;
                    _touchpadClickHeld = true;
                    _syntheticInput.MouseButton(isRightButton: _touchpadClickRight, isDown: true);
                    return;
                }
                HandleGamepadButton(buttonKey);
            });
        };
        _gamepad.ButtonReleased += buttonKey =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                _heldGamepadButtons.Remove(buttonKey);
                foreach (var e in _shortcuts.Release(buttonKey))
                    if (e.Kind == ShortcutEventKind.Flush)
                        FlushShortcutPress(e.Button);                       // a tap of a button that only has a hold bound: the normal press
                if (_windowSwitcher is { Active: true } && !_heldGamepadButtons.Contains(ControllerButtonLabels.SplitChord(_currentConfig.Settings.SwitchChordFor(_currentConfig.Settings.ActiveControllerProfileKey)).First))
                    _windowSwitcher.End();                                  // the held button of the window-switch chord is let go: the chosen window comes forward
                if (buttonKey == "Touchpad" && _touchpadClickHeld)
                {
                    _touchpadClickHeld = false;
                    _syntheticInput.MouseButton(isRightButton: _touchpadClickRight, isDown: false);
                }
                if ((_browserService?.ActiveView is not null || BrowserExternalActive() || (_currentConfig.Settings.EnableGamepadMouse && (_isGamepadMouseMode || _currentConfig.Settings.GamepadMouseAlwaysOn))) && _oskWindow is null)
                {
                    if (buttonKey is "FaceBottom" or "RT")
                        _syntheticInput.MouseButton(isRightButton: false, isDown: false);
                    else if (buttonKey is "FaceRight" or "FaceLeft" or "LT")
                        _syntheticInput.MouseButton(isRightButton: true, isDown: false);
                }
            });
        };
    }

    /// <summary>Left stick while the launcher is in normal mode (UI thread).</summary>
    private void HandleLeftStick(double dx, double dy)
    {
        NotifyGamepadThrottled();

        if (HasMappedStick(_currentConfig.Settings, "LStick"))
        {
            // The user mapped this stick's directions in Input & Controls: use their mapping instead of the built-in navigation.
            EmitMappedStickPress("LStick", dx, dy);
            return;
        }


        if (_floatingControllerActive && _floatingWindow is not null && !IsAnyMenuVisible())
        {
            if (MenuControllerInput.DirectionFromStick(dx, dy) is { } floatDir)
            {
                var now = DateTime.UtcNow;
                var repeatMs = floatDir == _lastStickDirection ? 230 : 120;
                if ((now - _lastStickNavUtc).TotalMilliseconds >= repeatMs)
                {
                    _lastStickNavUtc = now;
                    _lastStickDirection = floatDir;
                    _floatingWindow.Navigate(floatDir);
                }
            }
            else
            {
                _lastStickDirection = null;
            }
            return;
        }

        if (_radialWindow?.IsVisible == true)
        {
            _radialWindow.HighlightByDirection(dx, dy);
            return;
        }

        // Other menu styles are keyboard driven: turn the stick into repeated arrow presses.
        if (ActiveNonRadialMenu() is { } other && MenuControllerInput.DirectionFromStick(dx, dy) is { } dir)
        {
            var now = DateTime.UtcNow;
            var repeatMs = dir == _lastStickDirection ? 230 : 120;
            if ((now - _lastStickNavUtc).TotalMilliseconds < repeatMs)
                return;
            _lastStickNavUtc = now;
            _lastStickDirection = dir;
            MenuControllerInput.Send(other, _currentConfig.Settings, dir);
        }
        else
        {
            _lastStickDirection = null;
        }
    }

    private DateTime _lastStickNavUtc = DateTime.MinValue;
    private MenuNavAction? _lastStickDirection;

    /// <summary>The visible menu window that is not the Radial menu (Tiles, Carousel, Dock, Spotlight, Classic).</summary>
    private Window? ActiveNonRadialMenu()
    {
        Window?[] candidates = [_tileWindow, _carouselWindow, _consoleWindow, _ps5Window, _xboxWindow, _dockWindow, _spotlightWindow, _classicWindow];
        return candidates.FirstOrDefault(w => w is { IsVisible: true });
    }

    /// <summary>True when every button of the configured open-menu chord is held and <paramref name="buttonKey"/> is one of them.</summary>
    private bool IsOpenChordTriggered(string buttonKey) =>
        IsChordTriggered(_currentConfig.Settings.MenuChordFor(_currentConfig.Settings.ActiveControllerProfileKey), buttonKey);

    private bool IsOskChordTriggered(string buttonKey)
    {
        var s = _currentConfig.Settings;
        return IsChordTriggered(s.OskChordFor(s.ActiveControllerProfileKey), buttonKey);
    }

    private bool IsChordTriggered(string? chord, string buttonKey)
    {
        if (string.IsNullOrWhiteSpace(chord))
            return false;

        var parts = chord.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length > 0
               && parts.Any(p => string.Equals(p, buttonKey, StringComparison.OrdinalIgnoreCase))
               && parts.All(p => _heldGamepadButtons.Contains(p));
    }

    // ── Analog sticks as mappable inputs ──
    private readonly Dictionary<string, (DateTime Utc, MenuNavAction? Dir)> _mappedStickState = new();

    /// <summary>True when the active controller profile maps any direction of this stick ("LStick" / "RStick").</summary>
    private bool HasMappedStick(AppSettings settings, string prefix)
    {
        foreach (var dir in new[] { "Up", "Down", "Left", "Right" })
            if (ResolveControllerAction(settings, prefix + dir) != ControllerAction.None)
                return true;
        return false;
    }

    /// <summary>Turns stick movement into repeated presses of "LStickUp" ... so the mapper's choices apply.</summary>
    private void EmitMappedStickPress(string prefix, double dx, double dy)
    {
        var dir = MenuControllerInput.DirectionFromStick(dx, dy);
        _mappedStickState.TryGetValue(prefix, out var state);
        if (dir is null)
        {
            _mappedStickState[prefix] = (state.Utc, null);
            return;
        }

        var repeatMs = dir == state.Dir ? 230 : 120;
        var now = DateTime.UtcNow;
        if ((now - state.Utc).TotalMilliseconds < repeatMs)
            return;

        _mappedStickState[prefix] = (now, dir);
        var name = dir switch
        {
            MenuNavAction.Up => "Up",
            MenuNavAction.Down => "Down",
            MenuNavAction.Left => "Left",
            _ => "Right"
        };
        HandleGamepadButton(prefix + name);
    }

    // ── Task manager: a folder in the menu listing running programs with their CPU / RAM / GPU / network use ──
    private RadialLauncher.Infrastructure.Monitoring.ResourceMonitorService? _resourceService;
    private RadialLauncher.Infrastructure.Monitoring.ResourceSnapshot? _taskSnapshot;
    private DispatcherTimer? _resourceTimer;
    private bool _resourceSampling;
    private readonly Dictionary<string, string?> _taskIcons = new(StringComparer.OrdinalIgnoreCase);

    private void SyncResourceMonitor(AppSettings s)
    {
        if (!s.ShowResourceMonitor)
        {
            _resourceTimer?.Stop();
            _resourceTimer = null;
            _taskSnapshot = null;
            return;
        }

        _resourceService ??= _services.GetService<RadialLauncher.Infrastructure.Monitoring.ResourceMonitorService>();
        if (_resourceService is null || _resourceTimer is not null)
            return;

        // Sampling only while a menu is on screen keeps the idle cost at zero; the list is primed when the menu opens.
        _radialMenuViewModel.TaskManagerProvider = BuildTaskManagerCategory;
        _resourceTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _resourceTimer.Tick += (_, _) => { if (IsAnyMenuVisible()) SampleResources(); };
        _resourceTimer.Start();
    }

    private void SampleResources()
    {
        var service = _resourceService;
        if (service is null || _resourceSampling)
            return;

        _resourceSampling = true;
        _ = Task.Run(() =>
        {
            try
            {
                var snapshot = service.Sample();
                ResolveTaskIcons(snapshot);
                Dispatcher.UIThread.Post(() =>
                {
                    _taskSnapshot = snapshot;
                    if (IsAnyMenuVisible() && _currentConfig.Settings.ShowResourceMonitor)
                        _radialMenuViewModel.RefreshTaskManager();
                });
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Resource sampling failed.");
            }
            finally
            {
                _resourceSampling = false;
            }
        });
    }

    /// <summary>Looks up each listed program's own icon (from its executable) once; a plain chip icon is used when there is none.</summary>
    private void ResolveTaskIcons(RadialLauncher.Infrastructure.Monitoring.ResourceSnapshot snap)
    {
        foreach (var p in snap.Ram.Concat(snap.Cpu).Concat(snap.Gpu).Concat(snap.Network))
        {
            lock (_taskIcons)
            {
                if (_taskIcons.ContainsKey(p.Name))
                    continue;
                _taskIcons[p.Name] = null;
            }

            try
            {
                string? exe = null;
                foreach (var pid in p.Pids)
                {
                    try { exe = Process.GetProcessById(pid).MainModule?.FileName; } catch { }
                    if (!string.IsNullOrEmpty(exe))
                        break;
                }

                if (!string.IsNullOrEmpty(exe))
                {
                    var icon = _iconDetector.DetectIconAsync(exe).GetAwaiter().GetResult();
                    lock (_taskIcons)
                        _taskIcons[p.Name] = icon;
                }
            }
            catch { }
        }
    }

    private string TaskIcon(string name)
    {
        lock (_taskIcons)
            return _taskIcons.TryGetValue(name, out var icon) && !string.IsNullOrWhiteSpace(icon) ? icon : "builtin:cpu";
    }

    private static string FormatBytes(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes / (double)(1L << 20):0} MB";

    private MenuNode? BuildTaskManagerCategory()
    {
        if (_taskSnapshot is null)
        {
            SampleResources();
            _ = Task.Delay(1200).ContinueWith(_ => Dispatcher.UIThread.Post(SampleResources));
        }

        var node = new MenuNode { Name = "Task manager", IconPath = "builtin:desktop", Type = MenuNodeType.Category, IsEnabled = true };

        // Two separate groups so every theme shows them apart: "Consumption" (the whole machine) and "Applications" (each program).
        var consumption = new MenuNode { Id = TaskConsumptionId, Name = "Consumption", IconPath = "builtin:chart_bar", Type = MenuNodeType.Category, IsEnabled = true };
        var apps = new MenuNode { Id = TaskApplicationsId, Name = "Applications", IconPath = "builtin:apps", Type = MenuNodeType.Category, IsEnabled = true };
        node.Children.Add(consumption);
        node.Children.Add(apps);

        var snap = _taskSnapshot;
        if (snap is null)
        {
            consumption.Children.Add(new MenuNode { Name = "Reading the system…", IconPath = "builtin:cpu", Type = MenuNodeType.App, IsEnabled = false, AppDetails = new AppItemDetails { LaunchType = LaunchType.EndTask, Command = "" } });
            apps.Children.Add(new MenuNode { Name = "Reading running programs…", IconPath = "builtin:cpu", Type = MenuNodeType.App, IsEnabled = false, AppDetails = new AppItemDetails { LaunchType = LaunchType.EndTask, Command = "" } });
            return node;
        }

        // The whole machine: total CPU, RAM, GPU and network use (information rows; they do nothing when chosen).
        if (snap.Totals is { } t)
        {
            MenuNode Total(string text, string icon) => new()
            {
                Name = text,
                IconPath = icon,
                Type = MenuNodeType.App,
                IsEnabled = true,
                AppDetails = new AppItemDetails { LaunchType = LaunchType.EndTask, Command = "" }
            };

            consumption.Children.Add(Total($"CPU — {t.CpuPercent:0}%", "builtin:cpu"));
            consumption.Children.Add(Total(t.RamTotalBytes > 0
                ? $"RAM — {FormatBytes(t.RamUsedBytes)} of {FormatBytes(t.RamTotalBytes)} ({(t.RamUsedBytes * 100.0 / t.RamTotalBytes):0}%)"
                : $"RAM — {FormatBytes(t.RamUsedBytes)}", "builtin:database"));
            consumption.Children.Add(Total(t.GpuPercent is { } g ? $"GPU — {g:0}%" : "GPU — not available on this system", "builtin:games"));
            consumption.Children.Add(Total(t.NetBytesPerSecond is { } nb
                ? $"Network — {(nb >= 1024 * 1024 ? $"{nb / 1048576:0.0} MB/s" : $"{nb / 1024:0} KB/s")}"
                : "Network — not available on this system", "builtin:wifi"));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var list in new[] { snap.Ram, snap.Cpu, snap.Gpu, snap.Network })
        foreach (var p in list)
        {
            if (!seen.Add(p.Name))
                continue;
            var parts = new List<string> { $"CPU {p.CpuPercent:0}%", $"RAM {FormatBytes(p.RamBytes)}" };
            if (p.GpuPercent >= 1)
                parts.Add($"GPU {p.GpuPercent:0}%");
            if (p.NetBytesPerSecond >= 1024)
                parts.Add($"Net {p.NetBytesPerSecond / 1024:0} KB/s");
            apps.Children.Add(new MenuNode
            {
                Name = $"{p.Name} — {string.Join(" · ", parts)}",
                IconPath = TaskIcon(p.Name),
                Type = MenuNodeType.App,
                IsEnabled = true,
                AppDetails = new AppItemDetails { LaunchType = LaunchType.EndTask, Command = p.Name + "|" + string.Join(",", p.Pids) }
            });
        }

        apps.Children = apps.Children.Take(20).ToList();
        return node;
    }

    private static readonly Guid TaskConsumptionId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0101");
    private static readonly Guid TaskApplicationsId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0102");

    private async Task<LaunchResult> EndTaskWithConfirmationAsync(string command, string label)
    {
        var parts = command.Split('|', 2);
        if (parts.Length < 2 || _resourceService is null)
            return LaunchResult.Ok();

        var name = parts[0];
        var pids = parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
        var confirmed = await ConfirmAsync($"End {name}?", "Unsaved work in this program will be lost.", "End task");
        if (confirmed)
        {
            var message = _resourceService.EndTask(name, pids);
            ShowToast("Task manager", message);
            Dispatcher.UIThread.Post(SampleResources, DispatcherPriority.Background);
        }

        return LaunchResult.Ok();
    }

    private Task<bool> ConfirmAsync(string title, string text, string yesLabel) =>
        ConfirmPrompt.ShowAsync(_currentConfig.Settings, _capabilities, title, text, yesLabel);

    // ── Floating control (media / remote / mouse / keyboard panel) ──
    private FloatingControlWindow? _floatingWindow;
    private bool _floatingControllerActive;

    private void SyncFloatingControl(AppSettings s)
    {
        if (!s.EnableFloatingControl)
        {
            _floatingControllerActive = false;
            _floatingWindow?.Close();
            _floatingWindow = null;
            return;
        }

        if (_floatingWindow is null)
        {
            _floatingWindow = new FloatingControlWindow(_syntheticInput, _mediaControl);
            _floatingWindow.Closed += (_, _) =>
            {
                _floatingWindow = null;
                _floatingControllerActive = false;
            };
        }

        _floatingWindow.ApplySettings(s);
        _floatingWindow.ShowFloating();
    }

    private void SetFloatingControllerActive(bool active)
    {
        _floatingControllerActive = active && _floatingWindow is not null;
        _floatingWindow?.SetControllerActive(_floatingControllerActive);
        if (_currentConfig.Settings.EnableGamepadRumble)
            _gamepad.Rumble(0.3f, 50);
    }

    // ── Per-game controller profiles ──
    private GameControllerProfile? _activeGameProfile;
    private DateTime _gameProfileCheckedUtc = DateTime.MinValue;

    /// <summary>The game profile whose game is running right now (process list is re-read at most every 2 seconds).</summary>
    private GameControllerProfile? ActiveGameProfile(AppSettings settings)
    {
        if (settings.GameControllerProfiles.Count == 0)
            return null;

        var now = DateTime.UtcNow;
        if ((now - _gameProfileCheckedUtc).TotalSeconds < 2)
            return _activeGameProfile;

        _gameProfileCheckedUtc = now;
        try
        {
            var names = System.Diagnostics.Process.GetProcesses().Select(p =>
            {
                try { return p.ProcessName; }
                catch { return string.Empty; }
                finally { p.Dispose(); }
            }).Where(n => n.Length > 0).ToList();
            _activeGameProfile = GameControllerProfile.FindActive(settings.GameControllerProfiles, names);
        }
        catch
        {
            _activeGameProfile = null;
        }

        InputDeviceTracker.ActiveGameProfileName = _activeGameProfile?.Name ?? string.Empty;
        return _activeGameProfile;
    }

    private ControllerAction ResolveControllerAction(AppSettings settings, string buttonKey)
    {
        // While a game with its own profile is running and no launcher menu is open, the profile decides what a button does here.
        // With a menu open the normal mapping applies, so the menu can always be navigated.
        if (!IsAnyMenuVisible() && !_floatingControllerActive && ActiveGameProfile(settings) is { } game)
        {
            if (game.Overrides.TryGetValue(buttonKey, out var overridden))
                return overridden;
            if (game.IgnoreAllButtons)
                return ControllerAction.None;
        }

        var profileKey = string.IsNullOrWhiteSpace(settings.ActiveControllerProfileKey) ? "Xbox" : settings.ActiveControllerProfileKey;
        var map = settings.ControllerProfiles.TryGetValue(profileKey, out var custom) && custom is not null
            ? custom
            : ControllerProfileDefaults.CreateDefaultMappings();
        return map.TryGetValue(buttonKey, out var action) ? action : ControllerAction.None;
    }

    /// <summary>While the floating control owns the controller: D-pad moves, confirm presses, bumpers change tab.</summary>
    private void RouteButtonToFloatingControl(string buttonKey, AppSettings settings)
    {
        if (_floatingWindow is null)
            return;

        switch (ResolveControllerAction(settings, buttonKey))
        {
            case ControllerAction.NavigateUp: _floatingWindow.Navigate(MenuNavAction.Up); break;
            case ControllerAction.NavigateDown: _floatingWindow.Navigate(MenuNavAction.Down); break;
            case ControllerAction.NavigateLeft: _floatingWindow.Navigate(MenuNavAction.Left); break;
            case ControllerAction.NavigateRight: _floatingWindow.Navigate(MenuNavAction.Right); break;
            case ControllerAction.Confirm: _floatingWindow.ActivateSelected(); break;
            case ControllerAction.NextPage: _floatingWindow.NextTab(); break;
            case ControllerAction.PreviousPage: _floatingWindow.PreviousTab(); break;
            case ControllerAction.Back:
            case ControllerAction.CloseMenu:
                SetFloatingControllerActive(false);
                break;
        }
    }

    // ── Button combinations (chords): the first button waits for the second ──
    /// <summary>How long a button that starts a combination keeps waiting while it is held down, and the shortest wait for a tap.</summary>
    internal const double ChordHoldMax = 1000, ChordTapMin = 150;
    private string? _pendingChordButton;
    private DispatcherTimer? _pendingChordTimer;

    /// <summary>The combinations (two buttons or more) that are switched on, as lists of button keys; the first one is the "anchor" (e.g. Share in Share + X).</summary>
    private List<string[]> ActiveChords()
    {
        var s = _currentConfig.Settings;
        var result = new List<string[]>();
        void Add(string? chord)
        {
            if (string.IsNullOrWhiteSpace(chord)) return;
            var parts = chord.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length >= 2) result.Add(parts);
        }
        if (s.EnableOnScreenKeyboard) Add(s.OskChordFor(s.ActiveControllerProfileKey));
        if (s.OpenMenuWithController) Add(s.MenuChordFor(s.ActiveControllerProfileKey));
        if (s.EnableGamepadMouse) Add(s.GamepadMouseToggleChord);
        if (s.EnableFloatingControl) Add(s.FloatingControlChord);
        if (s.EnableWindowSwitch) Add(s.SwitchChordFor(s.ActiveControllerProfileKey));
        return result;
    }

    private bool CompletesChord(List<string[]> chords, string key) =>
        chords.Any(c => c.Contains(key, StringComparer.OrdinalIgnoreCase) && c.All(p => _heldGamepadButtons.Contains(p)));

    private void CancelPendingChord()
    {
        _pendingChordTimer?.Stop();
        _pendingChordTimer = null;
        _pendingChordButton = null;
    }

    private void FlushPendingChord()
    {
        var key = _pendingChordButton;
        CancelPendingChord();
        if (key is not null)
            HandleGamepadButtonCore(key);
    }

    /// <summary>
    /// A button that starts a combination does not act on its own straight away: it waits a moment for the others (Share, then X).
    /// Pressed together, in either order, the combination fires and neither button does its normal job.
    /// </summary>
    private void HandleGamepadButton(string buttonKey)
    {
        if (!_bypassShortcuts && TryHandleShortcut(buttonKey))
            return;

        if (SplashSkipHub.IsActive || _oskWindow is { IsVisible: true })
        {
            CancelPendingChord();
            HandleGamepadButtonCore(buttonKey);
            return;
        }

        var chords = ActiveChords();
        if (CompletesChord(chords, buttonKey))
        {
            CancelPendingChord();
            HandleGamepadButtonCore(buttonKey);
            return;
        }

        if (_pendingChordButton is not null)
            FlushPendingChord();         // something else was pressed: the waiting button acts now, in order

        var isAnchor = chords.Any(c => string.Equals(c[0], buttonKey, StringComparison.OrdinalIgnoreCase));
        var isPart = isAnchor || chords.Any(c => c.Contains(buttonKey, StringComparer.OrdinalIgnoreCase));
        if (!isPart)
        {
            HandleGamepadButtonCore(buttonKey);
            return;
        }

        // The button waits for the others for as long as it is HELD (up to ChordHoldMax), so there is time to find the second button of the combination;
        // a quick tap does not wait that long: it acts as soon as it is let go (and never sooner than ChordTapMin, which a combination pressed
        // together needs to arrive).
        _pendingChordButton = buttonKey;
        var started = DateTime.UtcNow;
        _pendingChordTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _pendingChordTimer.Tick += (_, _) =>
        {
            var waited = (DateTime.UtcNow - started).TotalMilliseconds;
            var stillHeld = _pendingChordButton is { } k && _heldGamepadButtons.Contains(k);
            if (waited >= ChordHoldMax || (!stillHeld && waited >= (isAnchor ? ChordTapMin : 90)))
                FlushPendingChord();
        };
        _pendingChordTimer.Start();
    }

    /// <summary>The Read more sheet of the console menu, while it is open (it owns the controller: sticks, D-pad, bumpers, A and B).</summary>
    private RadialLauncher.App.Controls.ReadMoreSheet? OpenReadMoreSheet =>
        _consoleWindow is { IsVisible: true, ReadMoreVisible: true } w ? w.ReadMoreSheetControl : null;

    private bool HandleReadMoreButton(string buttonKey)
    {
        if (OpenReadMoreSheet is not { } sheet)
            return false;
        switch (buttonKey)
        {
            case "DpadUp": sheet.Move(-1); break;
            case "DpadDown": sheet.Move(1); break;
            case "LB": sheet.Move(-1, 320); break;
            case "RB": sheet.Move(1, 320); break;
            case "FaceBottom": sheet.Activate(); break;
            case "FaceRight" or "FaceLeft" or "Start" or "Back" or "Select": _consoleWindow?.HideReadMore(); break;
        }

        return true;                                // nothing else reacts while the page is open
    }

    // ── Shortcuts: a double press or a hold of a button runs an action (Settings → Controller, quick settings → Controllers) ──
    private readonly ControllerShortcutEngine _shortcuts = new();
    private DispatcherTimer? _shortcutTimer;
    private bool _bypassShortcuts;
    private string _shortcutSignature = string.Empty;

    private bool TryHandleShortcut(string buttonKey)
    {
        var s = _currentConfig.Settings;
        if (!s.EnableControllerShortcuts || SplashSkipHub.IsActive || _oskWindow is { IsVisible: true })
            return false;
        var signature = string.Join(";", s.ControllerShortcuts.Select(x => $"{x.Button}|{x.Gesture}|{x.Action}"));
        if (signature != _shortcutSignature)
        {
            _shortcutSignature = signature;
            _shortcuts.Configure(s.ControllerShortcuts);
        }

        if (!_shortcuts.Handles(buttonKey) && !_shortcuts.HasPending)
            return false;
        if (CompletesChord(ActiveChords(), buttonKey))
            _shortcuts.Cancel();                              // the button belongs to a combination with the one that waits: the combination wins

        var handled = false;
        foreach (var e in _shortcuts.Press(buttonKey))
        {
            if (e.Kind == ShortcutEventKind.Fire) { RunShortcut(e.Action); handled |= e.Button == buttonKey; }
            else if (e.Kind == ShortcutEventKind.Defer) handled |= e.Button == buttonKey;
            else if (e.Kind == ShortcutEventKind.Flush) FlushShortcutPress(e.Button);
        }

        if (_shortcuts.HasPending && _shortcutTimer is null)
        {
            _shortcutTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            _shortcutTimer.Tick += (_, _) =>
            {
                foreach (var e in _shortcuts.Tick())
                {
                    if (e.Kind == ShortcutEventKind.Fire) RunShortcut(e.Action);
                    else if (e.Kind == ShortcutEventKind.Flush) FlushShortcutPress(e.Button);
                }

                if (!_shortcuts.HasPending)
                {
                    _shortcutTimer?.Stop();
                    _shortcutTimer = null;
                }
            };
            _shortcutTimer.Start();
        }

        return handled;
    }

    /// <summary>A button that waited for a second press or a hold was neither: it acts as the normal press it was (the chords still apply).</summary>
    private void FlushShortcutPress(string buttonKey)
    {
        _bypassShortcuts = true;
        try { HandleGamepadButton(buttonKey); }
        finally { _bypassShortcuts = false; }
    }

    private void RunShortcut(ShortcutAction action)
    {
        switch (action)
        {
            case ShortcutAction.OpenMenu: ShowRadialMenu(); break;
            case ShortcutAction.ToggleKeyboard: ToggleOnScreenKeyboard(); break;
            case ShortcutAction.ToggleGamepadMouse: ToggleGamepadMouseMode(); break;
            default: ControllerShortcutActions.Run(action, _syntheticInput, OperatingSystem.IsMacOS()); break;
        }
    }

    private WindowSwitcher? _windowSwitcher;

    /// <summary>
    /// Alt+Tab with the controller: while the first button of the window-switch chord is held, the second one steps to the next window, LB / RB or Left / Right
    /// move inside the switcher; letting go of the held button (see the release handler) brings the chosen window forward.
    /// </summary>
    private bool HandleWindowSwitchButton(string buttonKey, AppSettings settings)
    {
        if (!settings.EnableWindowSwitch)
            return false;
        _windowSwitcher ??= new WindowSwitcher(_syntheticInput, OperatingSystem.IsMacOS());
        var (hold, press) = ControllerButtonLabels.SplitChord(settings.SwitchChordFor(settings.ActiveControllerProfileKey));
        if (string.IsNullOrEmpty(hold) || string.IsNullOrEmpty(press))
            return false;
        var held = _heldGamepadButtons.Contains(hold);
        if (_windowSwitcher.Active)
        {
            if (!held) { _windowSwitcher.End(); return false; }      // missed release: never leave Alt pressed
            if (string.Equals(buttonKey, press, StringComparison.OrdinalIgnoreCase)) _windowSwitcher.Next();
            else if (buttonKey is "LB") _windowSwitcher.Previous();
            else if (buttonKey is "RB") _windowSwitcher.Next();
            else if (buttonKey is "DpadLeft") _windowSwitcher.Arrow("Left");
            else if (buttonKey is "DpadRight") _windowSwitcher.Arrow("Right");
            else if (buttonKey is "DpadUp") _windowSwitcher.Arrow("Up");
            else if (buttonKey is "DpadDown") _windowSwitcher.Arrow("Down");
            return true;                                              // nothing else reacts while the switcher is open
        }

        if (held && string.Equals(buttonKey, press, StringComparison.OrdinalIgnoreCase) && !string.Equals(buttonKey, hold, StringComparison.OrdinalIgnoreCase))
        {
            _windowSwitcher.Next();
            return true;
        }

        return false;
    }

    private void HandleGamepadButtonCore(string buttonKey)
    {
        var settings = _currentConfig.Settings;

        if (HandleWindowSwitchButton(buttonKey, settings))
            return;

        if (HandleReadMoreButton(buttonKey))
            return;

        // Any controller button skips a running startup splash (animation / video / image).
        if (SplashSkipHub.IsActive)
        {
            SplashSkipHub.SkipAll();
            return;
        }

        // The virtual keyboard owns the controller while it is open (it types into whatever has the focus, e.g. a Settings text box).
        if (_oskWindow is { IsVisible: true })
        {
            if (IsOskChordTriggered(buttonKey))
                ToggleOnScreenKeyboard();           // the same chord closes it again
            else
                HandleOskButton(buttonKey);
            return;
        }

        // The keyboard chord works anywhere, also on top of an open menu (for typing in Spotlight search and similar).
        if (settings.EnableOnScreenKeyboard && IsOskChordTriggered(buttonKey))
        {
            ToggleOnScreenKeyboard();
            return;
        }

        // A prompt, Settings or Help owns the controller: D-pad / stick move the focus, A presses, B leaves, LB/RB switch tabs.
        if (DialogOverlay.HandleButton(buttonKey))
            return;

        // An app-window browser (Edge, Chrome, Firefox ... started by us) is in front: the same controller buttons
        if (_browserService is { } externalBrowser && externalBrowser.ExternalActive(ForegroundProcess.CurrentName()))
        {
            if (buttonKey == "FaceTop")
                ToggleOnScreenKeyboard();                                              // Y = the built-in keyboard types into the page
            else if (!externalBrowser.HandleExternalButton(buttonKey, _syntheticInput))
                HandleGamepadMouseModeButton(buttonKey);
            return;
        }

        // The built-in browser has the focus: the bumpers change tabs, B goes back ...; A, the triggers and the left stick are the mouse
        if (_browserService?.ActiveView is { } browserWindow)
        {
            if (!browserWindow.HandleButton(buttonKey))
                HandleGamepadMouseModeButton(buttonKey);
            return;
        }

        // The loading screen goes away with the controller's back button.
        if (_loadingWindow?.IsVisible == true)
        {
            if (ResolveControllerAction(settings, buttonKey) is ControllerAction.Back or ControllerAction.CloseMenu)
                Dispatcher.UIThread.Post(HideLoadingScreen);
            return;
        }

        if (settings.EnableFloatingControl && _floatingWindow?.IsVisible == true && !IsAnyMenuVisible() && !_isGamepadMouseMode)
        {
            if (IsChordTriggered(settings.FloatingControlChord, buttonKey))
            {
                SetFloatingControllerActive(!_floatingControllerActive);
                return;
            }

            if (_floatingControllerActive)
            {
                RouteButtonToFloatingControl(buttonKey, settings);
                return;
            }
        }

        if (settings.OpenMenuWithController && !IsAnyMenuVisible() && !_isGamepadMouseMode && IsOpenChordTriggered(buttonKey))
        {
            ShowRadialMenu();
            return;
        }

        if (settings.EnableGamepadMouse && IsToggleChordPressed(settings.GamepadMouseToggleChord))
        {
            ToggleGamepadMouseMode();
            return;
        }

        if (GamepadMouseActive())
        {
            HandleGamepadMouseModeButton(buttonKey);
            return;
        }

        // Start (or Menu) on an item of a menu: the small options menu (Open file location, Change name, Cover art)
        if (buttonKey == "Start" && ActiveNonRadialMenu() is ConsoleMenuWindow optionsWindow && optionsWindow.RequestNodeOptions())
            return;
        if (buttonKey == "Start" && ActiveNonRadialMenu() is Views.PS5.Ps5HomeWindow ps5Options && ps5Options.RequestNodeOptions())
            return;
        if (buttonKey == "Start" && ActiveNonRadialMenu() is XboxXHomeWindow xboxOptions && xboxOptions.RequestNodeOptions())
            return;
        if (buttonKey == "Back" && ActiveNonRadialMenu() is XboxXHomeWindow xboxGuide && xboxGuide.RequestGuide())
            return;                                                    // View: the Guide

        // Y inside the Store: refresh it
        if (buttonKey == "FaceTop" && ActiveNonRadialMenu() is ConsoleMenuWindow refreshWindow && refreshWindow.RequestStoreRefresh())
            return;

        // X on a game: its "Read more" page
        if (buttonKey == "FaceLeft" && ActiveNonRadialMenu() is ConsoleMenuWindow readWindow && readWindow.RequestReadMore())
            return;
        if (buttonKey == "FaceLeft" && ActiveNonRadialMenu() is Views.PS5.Ps5HomeWindow ps5Detail && ps5Detail.RequestDetail())
            return;
        if (buttonKey == "FaceLeft" && ActiveNonRadialMenu() is XboxXHomeWindow xboxDetail && xboxDetail.RequestDetail())
            return;

        var action = ResolveControllerAction(settings, buttonKey);
        if (action == ControllerAction.None)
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

            case ControllerAction.SwitchTab:
                if (ActiveNonRadialMenu() is { } tabWin)
                    MenuControllerInput.Send(tabWin, settings, MenuNavAction.SwitchTab);
                break;

            case ControllerAction.Confirm:
                if (_radialWindow?.IsVisible != true && ActiveNonRadialMenu() is { } confirmWin)
                    MenuControllerInput.Send(confirmWin, settings, MenuNavAction.Confirm);
                else
                    _radialWindow?.ActivateHoveredOrExpand();
                break;

            case ControllerAction.Back:
                if (_radialWindow?.IsVisible != true && ActiveNonRadialMenu() is { } backWin)
                {
                    MenuControllerInput.Send(backWin, settings, MenuNavAction.Back);
                    return;
                }
                if (_radialWindow is null)
                    return;
                if (_radialMenuViewModel.CanGoBack)
                    _radialMenuViewModel.GoBack();
                else
                    _radialWindow.Close();
                break;

            case ControllerAction.NavigateUp:
                if (_radialWindow?.IsVisible != true && ActiveNonRadialMenu() is { } upWin)
                    MenuControllerInput.Send(upWin, settings, MenuNavAction.Up);
                else
                    _radialWindow?.HighlightByDirection(0, -1);
                break;
            case ControllerAction.NavigateDown:
                if (_radialWindow?.IsVisible != true && ActiveNonRadialMenu() is { } downWin)
                    MenuControllerInput.Send(downWin, settings, MenuNavAction.Down);
                else
                    _radialWindow?.HighlightByDirection(0, 1);
                break;
            case ControllerAction.NavigateLeft:
                if (_radialWindow?.IsVisible != true && ActiveNonRadialMenu() is { } leftWin)
                    MenuControllerInput.Send(leftWin, settings, MenuNavAction.Left);
                else
                    _radialWindow?.HighlightByDirection(-1, 0);
                break;
            case ControllerAction.NavigateRight:
                if (_radialWindow?.IsVisible != true && ActiveNonRadialMenu() is { } rightWin)
                    MenuControllerInput.Send(rightWin, settings, MenuNavAction.Right);
                else
                    _radialWindow?.HighlightByDirection(1, 0);
                break;
            case ControllerAction.NextPage:
            case ControllerAction.PreviousPage:
            {
                var step = action == ControllerAction.NextPage ? 1 : -1;
                if (_radialWindow?.IsVisible == true)
                    (step > 0 ? (Action)_radialMenuViewModel.NextPage : _radialMenuViewModel.PreviousPage)();
                else if (ActiveNonRadialMenu() is ConsoleMenuWindow console)
                    console.StepCategory(step);             // LB / RB (L1 / R1): previous / next category
                else if (ActiveNonRadialMenu() is Views.PS5.Ps5HomeWindow ps5)
                    ps5.StepCategory(step);
                else if (ActiveNonRadialMenu() is XboxXHomeWindow xboxHome)
                    xboxHome.StepCategory(step);
                else if (ActiveNonRadialMenu() is { } other)
                    MenuControllerInput.Send(other, settings, MenuNavAction.SwitchTab);
                break;
            }
        }
    }

    private bool IsToggleChordPressed(string? chord)
    {
        if (string.IsNullOrWhiteSpace(chord))
            return false;
        var parts = chord.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length > 0 && parts.All(p => _heldGamepadButtons.Contains(p));
    }

    private void ToggleGamepadMouseMode()
    {
        _isGamepadMouseMode = !_isGamepadMouseMode;
        if (_isGamepadMouseMode)
        {
            if (_currentConfig.Settings.EnableGamepadRumble)
                _gamepad.Rumble(0.45f, 80);
            _mouseIndicatorWindow ??= new MouseModeIndicatorWindow();
            _mouseIndicatorWindow.SetChordHint(_currentConfig.Settings.GamepadMouseToggleChord);
            _mouseIndicatorWindow.ApplyAppearance(_currentConfig.Settings);
            _mouseIndicatorWindow.OpenOskRequested -= ToggleOnScreenKeyboard;
            _mouseIndicatorWindow.OpenOskRequested += ToggleOnScreenKeyboard;
            _mouseIndicatorWindow.ExitMouseModeRequested -= ExitGamepadMouseMode;
            _mouseIndicatorWindow.ExitMouseModeRequested += ExitGamepadMouseMode;
            _mouseIndicatorWindow.Show();
        }
        else
        {
            ExitGamepadMouseMode();
        }
    }

    private void ExitGamepadMouseMode()
    {
        _isGamepadMouseMode = false;
        _oskWindow?.Close();
        _oskWindow = null;
        _mouseIndicatorWindow?.Hide();
    }

    private void ToggleOnScreenKeyboard()
    {
        if (_oskWindow is { IsVisible: true })
        {
            _oskWindow.Close();
            _oskWindow = null;
            return;
        }

        if (!_currentConfig.Settings.EnableOnScreenKeyboard)
            return;          // switched off in Settings → Features & System

        _oskWindow = new OnScreenKeyboardWindow(
            _syntheticInput,
            _currentConfig.Settings.OskLayout,
            _currentConfig.Settings.EffectiveUiScalePercent,
            _currentConfig.Settings.HighContrastTheme);
        _oskWindow.ApplyThemeLook(_currentConfig.Settings, _capabilities.ResolveEffectiveStyle(CurrentMenuStyle));        // the keyboard wears the theme in use
        _oskWindow.Opacity = _currentConfig.Settings.HighContrastTheme ? 1.0 : Math.Clamp(_currentConfig.Settings.OpacityPercent / 100.0, 0.30, 1.0);
        _oskWindow.Closed += (_, _) => _oskWindow = null;
        _oskWindow.Show();
    }

    // ── Virtual keyboard with the controller ──
    private string? _oskHeldDirection;
    private DateTime _oskHeldSince;
    private DispatcherTimer? _oskRepeatTimer;
    private DateTime _oskLastStickUtc;
    private string? _oskLastStickDir;

    private void HandleOskButton(string buttonKey)
    {
        var osk = _oskWindow;
        if (osk is null)
            return;

        switch (buttonKey)
        {
            case "DpadUp": osk.MoveSelection(0, -1); StartOskRepeat(buttonKey); break;
            case "DpadDown": osk.MoveSelection(0, 1); StartOskRepeat(buttonKey); break;
            case "DpadLeft": osk.MoveSelection(-1, 0); StartOskRepeat(buttonKey); break;
            case "DpadRight": osk.MoveSelection(1, 0); StartOskRepeat(buttonKey); break;
            case "FaceBottom": osk.PressSelected(); break;
            case "FaceRight": osk.Backspace(); break;
            case "FaceLeft": osk.Space(); break;
            case "FaceTop": osk.Enter(); break;
            case "LB": osk.ToggleShift(); break;
            case "RB": osk.ToggleSymbols(); break;
            case "L3": osk.ToggleCaps(); break;
            case "LT": osk.CycleLayout(-1); break;
            case "RT": osk.CycleLayout(1); break;
            case "Back":
            case "Start":
            case "Guide":
                ToggleOnScreenKeyboard();
                break;
        }
    }

    /// <summary>D-pad direction held: after a short pause the selection keeps moving, like a keyboard repeat.</summary>
    private void StartOskRepeat(string dpadKey)
    {
        _oskHeldDirection = dpadKey;
        _oskHeldSince = DateTime.UtcNow;
        _oskRepeatTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(85) };
        _oskRepeatTimer.Tick -= OskRepeatTick;
        _oskRepeatTimer.Tick += OskRepeatTick;
        _oskRepeatTimer.Start();
    }

    private void OskRepeatTick(object? sender, EventArgs e)
    {
        if (_oskWindow is not { IsVisible: true } || _oskHeldDirection is null || !_heldGamepadButtons.Contains(_oskHeldDirection))
        {
            _oskHeldDirection = null;
            _oskRepeatTimer?.Stop();
            return;
        }

        if ((DateTime.UtcNow - _oskHeldSince).TotalMilliseconds < 380)
            return;
        switch (_oskHeldDirection)
        {
            case "DpadUp": _oskWindow.MoveSelection(0, -1); break;
            case "DpadDown": _oskWindow.MoveSelection(0, 1); break;
            case "DpadLeft": _oskWindow.MoveSelection(-1, 0); break;
            case "DpadRight": _oskWindow.MoveSelection(1, 0); break;
        }
    }

    /// <summary>Left stick moves the highlight, right stick moves the text cursor (arrow keys), with repeat.</summary>
    private bool HandleOskStick(double dx, double dy, bool leftStick)
    {
        if (_oskWindow is not { IsVisible: true })
            return false;
        var dir = MenuControllerInput.DirectionFromStick(dx, dy);
        if (dir is null)
        {
            _oskLastStickDir = null;
            return true;
        }

        var key = dir.ToString();
        var now = DateTime.UtcNow;
        var repeatMs = key == _oskLastStickDir ? 160 : 70;
        if ((now - _oskLastStickUtc).TotalMilliseconds < repeatMs)
            return true;
        _oskLastStickUtc = now;
        _oskLastStickDir = key;

        if (leftStick)
        {
            switch (dir)
            {
                case MenuNavAction.Up: _oskWindow.MoveSelection(0, -1); break;
                case MenuNavAction.Down: _oskWindow.MoveSelection(0, 1); break;
                case MenuNavAction.Left: _oskWindow.MoveSelection(-1, 0); break;
                case MenuNavAction.Right: _oskWindow.MoveSelection(1, 0); break;
            }
        }
        else
        {
            switch (dir)
            {
                case MenuNavAction.Up: _oskWindow.Cursor("Up"); break;
                case MenuNavAction.Down: _oskWindow.Cursor("Down"); break;
                case MenuNavAction.Left: _oskWindow.Cursor("Left"); break;
                case MenuNavAction.Right: _oskWindow.Cursor("Right"); break;
            }
        }

        return true;
    }

    private void HandleGamepadMouseModeButton(string buttonKey)
    {
        switch (buttonKey)
        {
            case "FaceBottom":
            case "RT":
                _syntheticInput.MouseButton(isRightButton: false, isDown: true);
                break;
            case "FaceRight":
            case "FaceLeft":
            case "LT":
                _syntheticInput.MouseButton(isRightButton: true, isDown: true);
                break;
            case "FaceTop":
                ToggleOnScreenKeyboard();
                break;
            case "DpadUp":
                if (_currentConfig.Settings.GamepadMouseDpadArrows) _syntheticInput.SendKeyTap("Up");
                break;
            case "DpadDown":
                if (_currentConfig.Settings.GamepadMouseDpadArrows) _syntheticInput.SendKeyTap("Down");
                break;
            case "DpadLeft":
                if (_currentConfig.Settings.GamepadMouseDpadArrows) _syntheticInput.SendKeyTap("Left");
                break;
            case "DpadRight":
                if (_currentConfig.Settings.GamepadMouseDpadArrows) _syntheticInput.SendKeyTap("Right");
                break;
        }
    }

    private void HandleMouseMoveStick(double dx, double dy)
    {
        var s = _currentConfig.Settings;
        var mag = Math.Sqrt(dx * dx + dy * dy);
        if (mag < s.GamepadMouseDeadZone)
            return;

        var norm = (mag - s.GamepadMouseDeadZone) / Math.Max(0.01, 1.0 - s.GamepadMouseDeadZone);
        var curved = Math.Pow(Math.Clamp(norm, 0, 1), s.GamepadMouseAcceleration);
        var scale = s.GamepadMouseSensitivity * curved / mag;
        var moveX = (int)Math.Round(dx * scale);
        var moveY = (int)Math.Round((s.GamepadMouseInvertY ? -dy : dy) * scale);
        _syntheticInput.MoveMouseRelative(moveX, moveY);
    }

    private void HandleMouseScrollStick(double dy)
    {
        if (Math.Abs(dy) < 0.30)
            return;
        var delta = (int)Math.Round(-dy * _currentConfig.Settings.GamepadMouseScrollSpeed);
        if (delta != 0)
            _syntheticInput.MouseWheel(delta);
    }

    private void HideAllMenus()
    {
        HideMenuWindow(_radialWindow);
        HideMenuWindow(_tileWindow);
        HideMenuWindow(_dockWindow);
        HideMenuWindow(_carouselWindow);
        HideMenuWindow(_consoleWindow);
        HideMenuWindow(_ps5Window);
        HideMenuWindow(_xboxWindow);
        HideMenuWindow(_spotlightWindow);
        HideMenuWindow(_classicWindow);
        ScheduleMemoryTrim();

        if (_suppressNextRestore)
        {
            _suppressNextRestore = false;
            return;
        }

        _focusManager ??= _services.GetService<IFocusManager>();
        _focusManager?.RestorePreviousFocus();
        NotifyIfRestoreFailed();
    }

    private static void HideMenuWindow(Window? w)
    {
        if (w is null || !w.IsVisible)
            return;
        w.WindowState = WindowState.Normal;
        w.Hide();
    }

    private bool IsAnyMenuVisible() =>
        (_radialWindow?.IsVisible == true) ||
        (_tileWindow?.IsVisible == true) ||
        (_dockWindow?.IsVisible == true) ||
        (_carouselWindow?.IsVisible == true) ||
        (_consoleWindow?.IsVisible == true) ||
        (_ps5Window?.IsVisible == true) ||
        (_xboxWindow?.IsVisible == true) ||
        (_spotlightWindow?.IsVisible == true) ||
        (_classicWindow?.IsVisible == true);

    private FocusMode ResolveFocusMode() => _currentConfig.Settings.MenuFocusBehavior switch
    {
        MenuFocusBehavior.NoActivate => FocusMode.NoActivate,
        MenuFocusBehavior.Activate => FocusMode.Activate,
        _ => FocusMode.Activate
    };

    private void NotifyIfRestoreFailed()
    {
        if (_restoreFailureWarned) return;
        FocusRestoreResult? res = _focusManager switch
        {
            WindowsFocusManager w => w.LastRestoreResult,
            LinuxFocusManager l => l.LastRestoreResult,
            MacFocusManager m => m.LastRestoreResult,
            _ => null
        };
        if (res is { Success: false, TargetClosed: false, SkippedNoTarget: false })
        {
            _restoreFailureWarned = true;
            _logger.LogWarning("Focus restore failed ({Strategy}): {Reason}", res.Strategy, res.FailureReason);
            ShowToast("Focus restore issue", res.FailureReason ?? "Could not return focus to previous window.");
        }
    }

    public async Task InitializeAsync()
    {
        RadialLauncher.Core.Services.ProtonDbCache.Load(System.IO.Path.Combine(_platform.GetAppDataDirectory(), "protondb.json"));
        RadialLauncher.Core.Services.GameInfoCache.Load(System.IO.Path.Combine(_platform.GetAppDataDirectory(), "gameinfo.json"));
        RadialLauncher.Core.Models.StoreSites.IconFolder = System.IO.Path.Combine(_platform.GetAppDataDirectory(), "site-icons");
        RadialLauncher.Core.Services.DealCache.ArtFolder = System.IO.Path.Combine(_platform.GetAppDataDirectory(), "store-art");
        RadialLauncher.Core.Services.DealCache.Load(System.IO.Path.Combine(_platform.GetAppDataDirectory(), "store.json"));
        RadialLauncher.Core.Services.GameDetailsCache.LoadDetails(System.IO.Path.Combine(_platform.GetAppDataDirectory(), "gamedetails.json"));
        RadialLauncher.Core.Services.GameDetailsCache.LoadSimilar(System.IO.Path.Combine(_platform.GetAppDataDirectory(), "similar.json"));
        _currentConfig = await _configStore.LoadAsync();
        StartGameDataRefresh(4000);
        StartControllerStatusWatcher();
        AppStrings.SetLanguage(_currentConfig.Settings.LanguageCode);
        ApplyAccessibilityAndFonts(_currentConfig.Settings);
        ApplyShellVisibility(_currentConfig.Settings);
        ResolveAndApplyActiveProfile(showPopupIfChanged: false);
        SyncBackgroundShutdownMode(_currentConfig.Settings.RunInBackground);
        _globalHotkey ??= _services.GetService<GlobalHotkeyService>();
        _globalHotkey?.Register(_currentConfig.Settings.OpenMenuShortcut, ShowRadialMenu);
        _radialMenuViewModel.RecentItems = await _launchHistory.GetRecentAsync();
        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder);
        await SyncGamepadStateAsync(_currentConfig.Settings.EnableGamepad);
        SyncCornerDocks();
        SyncFloatingControl(_currentConfig.Settings);
        SyncResourceMonitor(_currentConfig.Settings);
        StartBackgroundSoundWatcher();
        SyncControllerRemap(_currentConfig.Settings);
        StartCredentialAutoFill();
        await InitUserProfilesAsync();
        ScheduleMemoryTrim(10);
        StartProfileMonitorTimer();
        _ = PopulateMissingAppIconsAsync(_currentConfig);
        CheckStartupDiagnosticsAndUpdates();
    }

    public void ApplyAccessibilityAndFonts(AppSettings s, string? profileAccentOverride = null) =>
        ThemeService.ApplyAccessibilityAndFonts(s, profileAccentOverride);

    public void ApplyShellVisibility(AppSettings s)
    {
        WindowFocusHelper.ApplyTaskbarVisibility(s.ShowInTaskbar, _manageWindow, _helpWindow, _classicWindow);
        _services.GetService<TrayIconService>()?.SetVisible(Application.Current, s.ShowInStatusBar);
    }

    private void CheckStartupDiagnosticsAndUpdates()
    {
        if (_crashLog.HasPendingCrashReport)
        {
            _crashLog.ClearPendingCrashFlag();
            Dispatcher.UIThread.Post(() =>
            {
                try { ErrorReportWindow.ShowPreviousCrash(_crashLog, _currentConfig.Settings, _platform); }
                catch { ShowToast("Previous Crash Detected", "Open Settings -> Updates & Logs to Export diagnostics."); }
            }, DispatcherPriority.Background);
        }

        var missingPerms = _permissions.CheckAll().Where(p => p.Status == PermissionState.Missing).ToList();
        if (missingPerms.Count > 0)
            ShowToast("Permissions Missing", $"{missingPerms.Count} OS permission(s) missing. Open Settings -> Permissions to fix.");

        if (_currentConfig.Settings.CheckUpdatesOnStartup && !string.IsNullOrWhiteSpace(_currentConfig.Settings.UpdateCheckUrl))
        {
            _ = Task.Run(async () =>
            {
                var res = await _updateCheck.CheckForUpdatesAsync(_currentConfig.Settings.UpdateCheckUrl);
                if (res.IsUpdateAvailable && !string.IsNullOrWhiteSpace(res.LatestVersion))
                {
                    Dispatcher.UIThread.Post(() => _ = PromptInstallUpdateAsync(res, automatic: _currentConfig.Settings.AutoInstallUpdates && !string.IsNullOrWhiteSpace(res.DownloadUrl)));
                }
            });
        }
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
        _radialMenuViewModel.SetActiveProfileName(activeProfile?.Name);
        InputDeviceTracker.ActiveContextProfileName = activeProfile?.Name ?? string.Empty;
        // Settings → Profiles → Context-aware: a context profile may be allowed to change the theme and/or the menu, or neither.
        // Each profile can decide for itself (Settings → Profiles → Context-aware): change the menu layout, and/or the look incl. the menu style.
        var effects = ProfileEffects.Resolve(_currentConfig.Settings, activeProfile);
        var allowTheme = effects.ChangeTheme;
        var allowMenu = effects.ChangeMenu;
        var styleBefore = _menuStyleOverride;
        _menuStyleOverride = effects.StyleOverride;
        _radialMenuViewModel.StyleOverride = effects.StyleOverride;
        if (styleBefore != _menuStyleOverride)
        {
            ResetCachedMenuWindows();          // a different menu style needs a different window
            ApplyNavigationSound();
        }
        var themeProfile = allowTheme ? activeProfile : null;
        var theme = themeProfile?.ThemeOverride ?? _currentConfig.Settings.Theme;
        var accent = !string.IsNullOrWhiteSpace(themeProfile?.AccentColorHexOverride)
            ? themeProfile.AccentColorHexOverride
            : _currentConfig.Settings.AccentColorHex;
        ThemeService.ApplyTheme(theme, accent);
        ApplyAccessibilityAndFonts(_currentConfig.Settings, themeProfile?.AccentColorHexOverride);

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
                    _platform,
                    _currentConfig.Settings);
            }
        }

        return (allowMenu ? activeProfile?.Root : null) ?? _currentConfig.Root;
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
    private DispatcherTimer? _trimTimer;

    /// <summary>A few seconds after the last window is gone, hand unused memory back to the OS.</summary>
    private void ScheduleMemoryTrim(int seconds = 4)
    {
        _trimTimer?.Stop();
        _trimTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        _trimTimer.Tick += (_, _) =>
        {
            _trimTimer?.Stop();
            if (!IsAnyMenuVisible() && _manageWindow is null && _helpWindow is null)
                _ = Task.Run(MemoryTrimmer.Trim);
        };
        _trimTimer.Start();
    }

    private void OnTrackedWindowClosed()
    {
        ScheduleMemoryTrim();
        // A tracked window only closes after the user opened it, so the splash / auto-start instance never exits here.
        _ = Task.Run(async () =>
        {
            await Task.Delay(1500); // let a follow-up window (e.g. Manage after menu) or a launch finish
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_currentConfig.Settings.RunInBackground)
                    return;
                if (_radialWindow is not null || _classicWindow is not null || _tileWindow is not null ||
                    _spotlightWindow is not null || _dockWindow is not null || _carouselWindow is not null || _consoleWindow is not null || _ps5Window is not null || _xboxWindow is not null || _manageWindow is not null ||
                    _helpWindow is not null || _floatingWindow is not null)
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

    /// <summary>Everything the status line of a menu shows, refreshed each time a menu opens.</summary>
    private void UpdateMenuStatusInfo()
    {
        try
        {
            var settings = _currentConfig.Settings;
            InputDeviceTracker.LatestSettings = settings;
            var pads = _gamepad.GetConnectedControllers();
            InputDeviceTracker.SyncConnected(_gamepad.HasConnectedController, settings.ActiveControllerProfileKey, pads);
            // new controllers get a name and colour of their own; the menus show the ones you chose to show
            settings.Controllers = ControllerRoster.Merge(settings.Controllers, pads);
            InputDeviceTracker.ControllerStatuses = settings.ShowControllerStatusInMenus
                ? ControllerRoster.Status(settings.Controllers, pads).Where(c => c.ShowInMenus && c.Connected).ToList()
                : Array.Empty<ControllerStatus>();
            InputDeviceTracker.ActiveMapperProfileName = settings.ControllerRemap.Enabled && _remap is not null ? _remap.ActiveProfile.Name : string.Empty;
            InputDeviceTracker.ActiveMenuProfileName = _radialMenuViewModel.ActiveProfileName is { Length: > 0 } n && !string.Equals(n, "Default", StringComparison.OrdinalIgnoreCase) ? n : string.Empty;
        }
        catch { }
    }

    /// <summary>The sound for moving between icons follows the theme in use (Settings → Themes).</summary>
    private void ApplyNavigationSound() =>
        _soundFeedback.Profile = EffectiveThemeMedia().NavigationSoundId;

    public async void ShowRadialMenu()
    {
        _screenSaver?.NotifyAppActivity();
        ApplyNavigationSound();
        UpdateMenuStatusInfo();
        // Second --show while Open toggles (closes) and restores previous focus, never stacking.
        if (IsAnyMenuVisible())
        {
            HideAllMenus();
            return;
        }

        _focusManager ??= _services.GetService<IFocusManager>();
        _focusManager?.CapturePreviousFocus();

        if (_currentConfig.Settings.MenuOpenDelayMs > 0)
            await Task.Delay(_currentConfig.Settings.MenuOpenDelayMs);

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
        _gameProfileCheckedUtc = DateTime.MinValue;
        _ = ActiveGameProfile(_currentConfig.Settings);
        if (_currentConfig.Settings.EnableGamepad)
        {
            if (_currentConfig.Settings.EnableGamepadRumble)
                _gamepad.Rumble(0.35f, 65);
            if (Avalonia.Media.Color.TryParse(ThemeService.ResolveAccentHex(_currentConfig.Settings) ?? string.Empty, out var accent))
                _gamepad.SetLightbarColor(accent.R, accent.G, accent.B);
        }

        if (_currentConfig.Settings.WarnOnFullscreenGame && !_fullscreenWarningShown && WindowFocusHelper.IsExclusiveFullscreenForeground(null))
        {
            _fullscreenWarningShown = true;
            ShowToast("Fullscreen Game Detected", "The menu may be hidden. Use borderless/windowed-fullscreen in the game.");
        }

        if (_currentConfig.Settings.BlockMenuInFullscreen && WindowFocusHelper.IsExclusiveFullscreenForeground(null))
        {
            ShowToast("Menu blocked", "A fullscreen app is in front. Leave fullscreen or turn off 'Block menu in fullscreen' in Settings.");
            return;
        }

        ResolveAndApplyActiveProfile(showPopupIfChanged: true);     // a profile may ask for another menu style, so decide it before choosing the window
        var effectiveStyle = _capabilities.ResolveEffectiveStyle(CurrentMenuStyle);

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

        if (ConsoleStyles.IsConsole(effectiveStyle))
        {
            ShowConsoleMenu(effectiveStyle);
            return;
        }

        if (effectiveStyle == MenuStyleMode.Carousel)
        {
            ShowCarouselMenu();
            return;
        }

        if (effectiveStyle == MenuStyleMode.Classic)
        {
            var reason = CurrentMenuStyle == MenuStyleMode.Auto && !_capabilities.IsTransparencySupported()
                ? "Transparency is not supported on this desktop; using Classic UI."
                : null;
            ShowClassicMenu(reason);
            return;
        }

        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);

        if (_radialWindow is not null)
        {
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);
            _focusManager?.ConfigureMenuWindow(_radialWindow, ResolveFocusMode());
            _radialWindow.PrepareAndShow();
            return;
        }

        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);
        _radialWindow = new RadialMenuWindow(_radialMenuViewModel, _platform, _capabilities, _soundFeedback);
        _focusManager?.ConfigureMenuWindow(_radialWindow, ResolveFocusMode());
        _radialWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _radialWindow.ManageRequested += () => ShowManageWindow(0);
        _radialWindow.SettingsRequested += () => ShowManageWindow(1);
        _radialWindow.SliceCrossed += () =>
        {
            if (_currentConfig.Settings.EnableGamepadRumble)
                _gamepad.Rumble(0.25f, 30);
            if (_currentConfig.Settings.EnableNarration && !string.IsNullOrWhiteSpace(_radialMenuViewModel.CenterTitle))
                _narration.Speak(_radialMenuViewModel.CenterTitle, _currentConfig.Settings.LanguageCode);
        };
        _radialWindow.TransparencyFallbackRequested += reason =>
        {
            _logger.LogWarning("Transparency fallback triggered: {Reason}", reason);
            ShowClassicMenu(reason);
        };
        AttachFocusLossClose(_radialWindow);
        _radialWindow.Closed += (_, _) => { _radialWindow = null; OnTrackedWindowClosed(); };
        _radialWindow.PrepareAndShow();
    }

    private void ShowClassicMenu(string? fallbackReason = null)
    {
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);

        if (_classicWindow is not null)
        {
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);
            _classicWindow.PrepareAndShow(fallbackReason);
            return;
        }

        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);
        _classicWindow = new ClassicMenuWindow(_radialMenuViewModel, _soundFeedback);
        _classicWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _classicWindow.ManageRequested += () => ShowManageWindow(0);
        _classicWindow.SettingsRequested += () => ShowManageWindow(1);
        AttachFocusLossClose(_classicWindow);
        _classicWindow.Closed += (_, _) => { _classicWindow = null; OnTrackedWindowClosed(); };
        _classicWindow.PrepareAndShow(fallbackReason);
    }

    private void ShowTileMenu()
    {
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);

        if (_tileWindow is not null)
        {
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);
            _tileWindow.PrepareAndShow();
            return;
        }

        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);
        _tileWindow = new TileMenuWindow(_radialMenuViewModel, _capabilities, _soundFeedback);
        _tileWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _tileWindow.ManageRequested += () => ShowManageWindow(0);
        _tileWindow.SettingsRequested += () => ShowManageWindow(1);
        AttachFocusLossClose(_tileWindow);
        _tileWindow.Closed += (_, _) => { _tileWindow = null; OnTrackedWindowClosed(); };
        _tileWindow.PrepareAndShow();
    }

    private void ShowSpotlightMenu()
    {
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);
        if (_spotlightWindow is not null)
        {
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);
            _spotlightWindow.PrepareAndShow();
            return;
        }

        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);
        _spotlightWindow = new SpotlightMenuWindow(_radialMenuViewModel, _capabilities, _soundFeedback);
        _spotlightWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _spotlightWindow.ManageRequested += () => ShowManageWindow(0);
        _spotlightWindow.SettingsRequested += () => ShowManageWindow(1);
        AttachFocusLossClose(_spotlightWindow);
        _spotlightWindow.Closed += (_, _) => { _spotlightWindow = null; OnTrackedWindowClosed(); };
        _spotlightWindow.PrepareAndShow();
    }

    private void ShowDockMenu()
    {
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);
        if (_dockWindow is not null)
        {
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);
            _dockWindow.PrepareAndShow();
            return;
        }

        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);
        _dockWindow = new DockMenuWindow(_radialMenuViewModel, _capabilities, _soundFeedback);
        _dockWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _dockWindow.ManageRequested += () => ShowManageWindow(0);
        _dockWindow.SettingsRequested += () => ShowManageWindow(1);
        AttachFocusLossClose(_dockWindow);
        _dockWindow.Closed += (_, _) => { _dockWindow = null; OnTrackedWindowClosed(); };
        _dockWindow.PrepareAndShow();
    }

    /// <summary>The PlayStation 5 theme has its own views (Views/Themes/PS5); the data and the logic are the shared ones.</summary>
    private void ShowPs5Menu()
    {
        WirePs5Sounds();
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);
        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);

        if (_ps5Window is not null)
        {
            _ps5Window.PrepareAndShow();
            return;
        }

        var window = new Views.PS5.Ps5HomeWindow(_radialMenuViewModel, _soundFeedback);
        _ps5Window = window;
        window.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        window.ManageRequested += () => ShowManageWindow(0);
        window.SettingsRequested += () => ShowManageWindow(1);
        window.NodeOptionsRequested += node => _ = ShowNodeOptionsAsync(node);
        window.BrowserRequested += url => _ = Browser.OpenAsync(url, window);
        window.QuickSettingsRequested += ShowPs5Settings;
        window.NotificationsRequested += ShowPs5Notifications;
        window.StoreRequested += ShowPs5Store;
        window.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
        AttachFocusLossClose(window);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_ps5Window, window))
                _ps5Window = null;
            OnTrackedWindowClosed();
        };
        window.PrepareAndShow();
    }

    private void ShowConsoleMenu(MenuStyleMode style)
    {
        if (style == MenuStyleMode.XboxSeriesX)
        {
            _consoleWindow?.Close();
            _consoleWindow = null;
            _ps5Window?.Close();
            _ps5Window = null;
            ShowXboxMenu();
            return;
        }

        if (style == MenuStyleMode.PlayStation5)
        {
            _consoleWindow?.Close();
            _consoleWindow = null;
            _xboxWindow?.Close();
            _xboxWindow = null;
            ShowPs5Menu();
            return;
        }

        _ps5Window?.Close();
        _ps5Window = null;
        _xboxWindow?.Close();
        _xboxWindow = null;

        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);
        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);

        if (_consoleWindow is not null && _consoleWindow.Style != style)
        {
            _consoleWindow.Close();
            _consoleWindow = null;
        }

        if (_consoleWindow is not null)
        {
            _consoleWindow.PrepareAndShow();
            return;
        }

        var window = new ConsoleMenuWindow(_radialMenuViewModel, style, _soundFeedback);
        _consoleWindow = window;
        window.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        window.ManageRequested += () => ShowManageWindow(0);
        window.SettingsRequested += () => ShowManageWindow(1);
        window.NodeOptionsRequested += node => _ = ShowNodeOptionsAsync(node);
        window.ReadMoreRequested += node => _ = ShowGameDetailsAsync(node);
        window.QuickSettingsRequested += ShowPs5Settings;                 // used by the Xbox One theme only
        window.NotificationsRequested += ShowPs5Notifications;
        window.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
        window.StoreRefreshRequested += RefreshStoreNow;
        window.ReadMoreLinkChosen += url => _ = Browser.OpenAsync(url, window);
        window.BrowserRequested += url => _ = Browser.OpenAsync(url, window);
        AttachFocusLossClose(window);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_consoleWindow, window))
                _consoleWindow = null;
            OnTrackedWindowClosed();
        };
        window.PrepareAndShow();
    }

    private void ShowCarouselMenu()
    {
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);
        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);

        if (_carouselWindow is not null)
        {
            _carouselWindow.PrepareAndShow();
            return;
        }

        _carouselWindow = new CarouselMenuWindow(_radialMenuViewModel, _capabilities, _soundFeedback);
        _carouselWindow.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        _carouselWindow.ManageRequested += () => ShowManageWindow(0);
        _carouselWindow.SettingsRequested += () => ShowManageWindow(1);
        AttachFocusLossClose(_carouselWindow);
        _carouselWindow.Closed += (_, _) => { _carouselWindow = null; OnTrackedWindowClosed(); };
        _carouselWindow.PrepareAndShow();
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

        vm.ConfigSaved += async updatedConfig => await ApplyConfigAsync(updatedConfig);
        vm.RequestOpenHelp += ShowHelpWindow;
        vm.OpenMenuRequested += ShowRadialMenu;
        vm.LaunchFailed += (appName, msg) => ShowToast($"Failed to launch {appName}", msg);
        vm.TestPopupRequested += (title, msg) => ShowToast(title, msg);

        _manageWindow = new ManageWindow(vm, initialTabIndex);
        _manageWindow.OpenBrowserRequested += url => _ = Browser.OpenAsync(url);
        _manageWindow.ShowInTaskbar = _currentConfig.Settings.ShowInTaskbar;
        _manageWindow.Closed += (_, _) => { _manageWindow = null; OnTrackedWindowClosed(); };
        _manageWindow.Show();
        WindowFocusHelper.BringToFront(_manageWindow);
    }

    /// <summary>Makes a saved (or newly switched-to) configuration live: theme, shell, menus, hotkey, controller, docks.</summary>
    private async Task ApplyConfigAsync(MenuConfig updatedConfig)
    {
        _currentConfig = updatedConfig;
        // A different user (or reloaded setup): forget what the previous one's context-aware profile asked for, then work it out again
        _lastActiveProfileId = null;
        _menuStyleOverride = null;
        _radialMenuViewModel.StyleOverride = null;
        ResolveAndApplyActiveProfile(showPopupIfChanged: false);
        ApplyNavigationSound();
        AppStrings.SetLanguage(updatedConfig.Settings.LanguageCode);
        ThemeService.ApplyTheme(updatedConfig.Settings.Theme, updatedConfig.Settings.AccentColorHex);
        ApplyAccessibilityAndFonts(updatedConfig.Settings);
        ApplyShellVisibility(updatedConfig.Settings);
        SyncBackgroundShutdownMode(updatedConfig.Settings.RunInBackground);
        _radialMenuViewModel.LoadConfig(updatedConfig, resetNavigation: false);
        SyncFloatingControl(updatedConfig.Settings);
        SyncResourceMonitor(updatedConfig.Settings);
        SyncControllerRemap(updatedConfig.Settings);
        ResetCachedMenuWindows();
        _globalHotkey ??= _services.GetService<GlobalHotkeyService>();
        _globalHotkey?.Register(updatedConfig.Settings.OpenMenuShortcut, ShowRadialMenu);
        await SyncGamepadStateAsync(updatedConfig.Settings.EnableGamepad);
        SyncCornerDocks();
        _gameProfileCheckedUtc = DateTime.MinValue;
        RefreshUserProfileUi();
        StartGameDataRefresh(1500);
    }

    // ── User profiles (whole setups: menus, theme, game + controller profiles ...) ──
    private RadialLauncher.Infrastructure.Storage.UserProfileService? _userProfiles;

    private async Task InitUserProfilesAsync()
    {
        _userProfiles ??= _services.GetService<RadialLauncher.Infrastructure.Storage.UserProfileService>();
        if (_userProfiles is null)
            return;

        await _userProfiles.LoadAsync();
        _userProfiles.Changed -= RefreshUserProfileUi;
        _userProfiles.Changed += RefreshUserProfileUi;
        RefreshUserProfileUi();
    }

    /// <summary>Updates the user name shown in the menus and the tray's "Switch user" list.</summary>
    private void RefreshUserProfileUi()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_userProfiles is null)
                return;

            InputDeviceTracker.ActiveUserName = _userProfiles.Users.Count > 1 ? _userProfiles.ActiveName : string.Empty;
            TrayIconService.Current?.SetUsers(
                _userProfiles.Users.Select(u => (u.Id, u.Name, u.Id == _userProfiles.ActiveId)).ToList(),
                id => _ = SwitchUserFromTrayAsync(id));
        });
    }

    // ── Built-in menus: Connected devices and Profile ──
    private static MenuNode InfoRow(string text, string icon) => new()
    {
        Name = text,
        IconPath = icon,
        Type = MenuNodeType.App,
        IsEnabled = true,
        AppDetails = new AppItemDetails { LaunchType = LaunchType.EndTask, Command = "" }      // an information row: choosing it does nothing
    };

    public static string BatteryText(string name, int? percent, bool charging) =>
        percent is { } p ? $"{name} — {p}%{(charging ? " · charging" : string.Empty)}" : $"{name} — {(charging ? "charging" : "connected")}";

    private static string BatteryIcon(int? percent, bool charging) => charging ? "builtin:battery_charging" : "builtin:battery";

    /// <summary>Connected devices with their battery and charging state: this PC's battery, game controllers and other devices the OS reports.</summary>
    private MenuNode? BuildConnectedDevicesCategory()
    {
        var node = new MenuNode { Name = "Connected devices", IconPath = "builtin:battery_charging", Type = MenuNodeType.Category, IsEnabled = true };
        try
        {
            var snap = _services.GetService<IBatteryStatusService>()?.GetStatus();
            if (snap is not null)
            {
                if (snap.LaptopBatteryPercent is { } laptop)
                    node.Children.Add(InfoRow(BatteryText("This computer", laptop, snap.LaptopIsCharging), BatteryIcon(laptop, snap.LaptopIsCharging)));
                foreach (var c in snap.Controllers)
                    node.Children.Add(InfoRow(BatteryText(c.Name, c.BatteryPercent, c.IsCharging), c.IsCharging ? "builtin:battery_charging" : "builtin:games"));
                foreach (var d in snap.Peripherals)
                    node.Children.Add(InfoRow(BatteryText(d.Name, d.BatteryPercent, d.IsCharging), BatteryIcon(d.BatteryPercent, d.IsCharging)));
            }
        }
        catch { }

        if (node.Children.Count == 0)
            node.Children.Add(InfoRow("No device reports a battery right now", "builtin:usb"));
        return node;
    }

    private List<ProfilePickerEntry> BuildProfileEntries()
    {
        var entries = new List<ProfilePickerEntry>();
        if (_userProfiles is not null)
        {
            foreach (var u in _userProfiles.Users)
                entries.Add(new ProfilePickerEntry(ProfileEntryKind.User, u.Id.ToString(), u.Name, u.ImagePath, u.Id == _userProfiles.ActiveId, "User"));
        }

        var settings = _currentConfig.Settings;
        if (_currentConfig.Profiles.Count > 0)
        {
            entries.Add(new ProfilePickerEntry(ProfileEntryKind.Automatic, string.Empty, "Automatic", null, settings.ActiveProfileOverrideId is null, "Chosen by context (time, gamepad, app …)"));
            foreach (var p in _currentConfig.Profiles)
                entries.Add(new ProfilePickerEntry(ProfileEntryKind.Look, p.Id.ToString(), p.Name, p.ImagePath, settings.ActiveProfileOverrideId == p.Id,
                    p.MenuStyleOverride is { } st && st != MenuStyleMode.Auto ? "Look: " + ThemeMediaPanelName(st) : "Look"));
        }

        // the last card of the page: add a profile (names it with the virtual keyboard)
        entries.Add(new ProfilePickerEntry(ProfileEntryKind.AddNew, string.Empty, "Add profile", null, false, "Create a new profile"));
        return entries;
    }

    private static string ThemeMediaPanelName(MenuStyleMode s) => RadialLauncher.App.Controls.ThemeMediaPanel.PrettyName(s);

    /// <summary>The Profile menu: choose a profile on the themed page, or pick a user / look straight from the list.</summary>
    private MenuNode? BuildProfileCategory()
    {
        var node = new MenuNode { Name = "Profile", IconPath = "builtin:user", Type = MenuNodeType.Category, IsEnabled = true };
        node.Children.Add(new MenuNode { Name = "Choose profile…", IconPath = "builtin:users", Type = MenuNodeType.App, IsEnabled = true, AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenProfilePicker, Command = "page" } });
        foreach (var e in BuildProfileEntries())
        {
            var hasImage = !string.IsNullOrWhiteSpace(e.ImagePath) && File.Exists(e.ImagePath);
            node.Children.Add(new MenuNode
            {
                Name = e.IsActive ? e.Name + "  ●" : e.Name,
                IconPath = hasImage ? e.ImagePath : (e.Kind == ProfileEntryKind.User ? "builtin:user" : "builtin:palette"),
                Type = MenuNodeType.App,
                IsEnabled = true,
                AppDetails = new AppItemDetails
                {
                    LaunchType = e.Kind == ProfileEntryKind.User ? LaunchType.SwitchUser : LaunchType.SwitchContextProfile,
                    Command = e.Id
                }
            });
        }

        return node;
    }

    private Window? _profilePicker;

    /// <summary>Connects the Task manager / Profile / Power buttons of every menu header.</summary>
    private void WireHeaderActions()
    {
        HeaderActions.Settings = () => _currentConfig.Settings;
        HeaderActions.CurrentStyle = () => _capabilities.ResolveEffectiveStyle(CurrentMenuStyle);
        HeaderActions.Avatar = () =>
        {
            var u = _userProfiles?.Users.FirstOrDefault(x => x.Id == _userProfiles.ActiveId);
            return RadialLauncher.App.Services.ProfilePictureStore.Load(u?.ImagePath, 96);
        };
        HeaderActions.UserName = () => _userProfiles?.ActiveName is { Length: > 0 } name ? name : "Profile";
        HeaderActions.Invoke = kind => Dispatcher.UIThread.Post(() => OnHeaderAction(kind));
    }

    private void OnHeaderAction(HeaderActionKind kind)
    {
        switch (kind)
        {
            case HeaderActionKind.Profile:
                OpenProfilePickerFromMenu();
                break;
            case HeaderActionKind.TaskManager:
                _radialMenuViewModel.OpenHeaderCategory("monitor");      // opens in the menu itself, like any folder
                break;
            default:
                _radialMenuViewModel.OpenHeaderCategory("power");
                break;
        }
    }


    /// <summary>
    /// Runs the choice made on the profile page. Returns true when something happened (a profile is being switched or added), false when the
    /// profile in use was chosen again.
    /// </summary>
    private bool HandleProfileEntry(ProfilePickerEntry entry)
    {
        switch (entry.Kind)
        {
            case ProfileEntryKind.AddNew:
                _addProfileFromPicker = true;
                ShowAddProfileDialog();
                return true;
            case ProfileEntryKind.User:
                if (!Guid.TryParse(entry.Id, out var id) || id == _userProfiles?.ActiveId)
                    return false;
                _ = SwitchUserFromTrayAsync(id);
                return true;
            default:
                _ = SwitchContextProfileAsync(entry.Id);
                return true;
        }
    }

    /// <summary>
    /// "Ask who is using RadialLauncher" (Features &amp; System): when it starts, the profile page opens first. Returns true when a profile was
    /// switched or added (the menu is then opened by that), false when the normal start can go on.
    /// </summary>
    public async Task<bool> AskForProfileAtStartupAsync()
    {
        if (!_currentConfig.Settings.AskForProfileAtStartup || _userProfiles is null)
            return false;
        var choices = BuildProfileEntries().Count(e => e.Kind != ProfileEntryKind.AddNew);
        if (choices < 2)
            return false;                                  // nobody to choose between

        var tcs = new TaskCompletionSource<bool>();
        var changed = false;
        var style = _capabilities.ResolveEffectiveStyle(CurrentMenuStyle);
        var picker = CreateProfilePage(style, BuildProfileEntries(), entry => changed = HandleProfileEntry(entry));
        _profilePicker = picker;
        picker.Closed += (_, _) => { if (ReferenceEquals(_profilePicker, picker)) _profilePicker = null; tcs.TrySetResult(changed); };
        picker.Show();
        return await tcs.Task;
    }

    private bool Ps5SoundsReady() { WirePs5Sounds(); return true; }

    /// <summary>The "who is using this?" page of a theme: PlayStation 5 has its own views (Views/Themes/PS5), every other theme the shared page.</summary>
    private Window CreateProfilePage(MenuStyleMode style, IReadOnlyList<ProfilePickerEntry> entries, Action<ProfilePickerEntry> choose) =>
        style == MenuStyleMode.PlayStation3 && Ps5SoundsReady()
            ? new Ps3LoginWindow(_currentConfig.Settings, entries, choose)
            : style == MenuStyleMode.NintendoSwitch && Ps5SoundsReady()
            ? new SwitchLoginWindow(_currentConfig.Settings, entries, choose)
            : style == MenuStyleMode.NintendoSwitch2 && Ps5SoundsReady()
            ? new Switch2LoginWindow(_currentConfig.Settings, entries, choose)
            : style == MenuStyleMode.Xbox360 && Ps5SoundsReady()
            ? new Xbox360LoginWindow(_currentConfig.Settings, entries, choose)
            : style == MenuStyleMode.PlayStation4 && Ps5SoundsReady()
            ? new Ps4LoginWindow(_currentConfig.Settings, entries, choose)
            : style == MenuStyleMode.XboxOne && Ps5SoundsReady()
            ? new XboxOneLoginWindow(_currentConfig.Settings, entries, choose)
            : style == MenuStyleMode.XboxSeriesX && Ps5SoundsReady()
            ? new XboxXLoginWindow(_currentConfig.Settings, entries, choose)
            : style == MenuStyleMode.PlayStation5 && Ps5SoundsReady()
                ? new Views.PS5.Ps5LoginWindow(_currentConfig.Settings, entries, choose)
                : new ProfilePickerWindow(_currentConfig.Settings, style, entries, choose);

    /// <summary>Shows the "who is using this?" page in the look of the menu style in use.</summary>
    private bool _reopenMenuAfterProfile;
    private bool _addProfileFromPicker;

    /// <summary>The profile page opened from a menu: the menu hides behind it, and Back / Esc on the page brings the menu back (it is not closed).</summary>
    private void OpenProfilePickerFromMenu()
    {
        _reopenMenuAfterProfile = IsAnyMenuVisible();
        HideAllMenus();
        ShowProfilePicker();
    }

    private void OpenAddProfileFromMenu()
    {
        _reopenMenuAfterProfile = IsAnyMenuVisible();
        _addProfileFromPicker = false;
        HideAllMenus();
        ShowAddProfileDialog();
    }

    /// <summary>Back from a profile page: the menu it was opened from comes back.</summary>
    private void ReturnToMenuAfterProfile()
    {
        if (!_reopenMenuAfterProfile)
            return;
        _reopenMenuAfterProfile = false;
        ShowRadialMenu();
    }

    private void ShowProfilePicker()
    {
        if (_profilePicker is { IsVisible: true })
            return;
        var style = _capabilities.ResolveEffectiveStyle(CurrentMenuStyle);
        var chosen = false;
        var picker = CreateProfilePage(style, BuildProfileEntries(), entry =>
        {
            chosen = true;
            HandleProfileEntry(entry);
        });
        _profilePicker = picker;
        picker.Closed += (_, _) =>
        {
            if (ReferenceEquals(_profilePicker, picker))
                _profilePicker = null;
            if (!chosen)
                ReturnToMenuAfterProfile();                     // Back: the menu is not closed
        };
        picker.Show();
        WindowFocusHelper.BringToFrontSoon(picker);                 // above the menu, not under it
    }

    /// <summary>Adding a profile from the profile page: a themed page with a name, how it should work and a picture.</summary>
    /// <summary>Back on the Add page: to the profile page when it came from there, else to the menu.</summary>
    private void CancelAddProfile()
    {
        if (_addProfileFromPicker)
            ShowProfilePicker();
        else
            ReturnToMenuAfterProfile();
    }

    private void ShowAddProfileDialog()
    {
        if (_userProfiles is null)
            return;
        try
        {
            ShowAddProfilePage();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The Add profile page could not be opened.");
            ShowToast("Could not open the Add profile page", ex.Message, NotificationKind.Warning);
            ReturnToMenuAfterProfile();
        }
    }

    private void ShowAddProfilePage()
    {
        var style = _capabilities.ResolveEffectiveStyle(CurrentMenuStyle);
        Window page = style == MenuStyleMode.PlayStation3
            ? new Ps3AddAccountWindow(_currentConfig.Settings, _platform, result => _ = CreateProfileAsync(result), CancelAddProfile)
            : style == MenuStyleMode.NintendoSwitch
            ? new SwitchAddAccountWindow(_currentConfig.Settings, _platform, result => _ = CreateProfileAsync(result), CancelAddProfile)
            : style == MenuStyleMode.NintendoSwitch2
            ? new Switch2AddAccountWindow(_currentConfig.Settings, _platform, result => _ = CreateProfileAsync(result), CancelAddProfile)
            : style == MenuStyleMode.Xbox360
            ? new Xbox360AddAccountWindow(_currentConfig.Settings, _platform, result => _ = CreateProfileAsync(result), CancelAddProfile)
            : style == MenuStyleMode.PlayStation4
            ? new Ps4AddAccountWindow(_currentConfig.Settings, _platform, result => _ = CreateProfileAsync(result), CancelAddProfile)
            : style == MenuStyleMode.XboxOne
            ? new XboxOneAddAccountWindow(_currentConfig.Settings, _platform, result => _ = CreateProfileAsync(result), CancelAddProfile)
            : style == MenuStyleMode.XboxSeriesX
            ? new XboxXAddAccountWindow(_currentConfig.Settings, _platform, result => _ = CreateProfileAsync(result), CancelAddProfile)
            : style == MenuStyleMode.PlayStation5
            ? new Views.PS5.Ps5AddAccountWindow(_currentConfig.Settings, _platform, result => _ = CreateProfileAsync(result), CancelAddProfile)
            : new AddProfileWindow(_currentConfig.Settings, style, _platform, result => _ = CreateProfileAsync(result), CancelAddProfile);
        page.Show();
        WindowFocusHelper.BringToFrontSoon(page);
    }

    private async Task CreateProfileAsync(AddProfileResult result)
    {
        if (_userProfiles is null)
            return;
        try
        {
            var info = await _userProfiles.AddAsync(result.Name, _currentConfig);
            if (result.OnlyLook)
                await _userProfiles.SetScopeAsync(info.Id, UserSwitchScope.LookOnly, SettingParts.MenuStyle | SettingParts.Colors, _userProfiles.ActiveId);
            var file = result.PictureFile ?? (result.DefaultPicture is { } uri ? ProfilePictureStore.ExtractDefault(_platform, uri) : null);
            if (file is not null)
                await _userProfiles.SetImageAsync(info.Id, file);
            ShowToast("Profile added", $"“{info.Name}” was added.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Adding a profile failed.");
            ShowToast("Could not add the profile", ex.Message);
        }

        ShowProfilePicker();                      // back to the profile page, now with the new profile
    }

    /// <summary>After a profile switch: the themed loading screen for a few seconds, then the menu again with the new profile's settings.</summary>
    private async Task PlayProfileLoadingAsync(string name)
    {
        HideAllMenus();
        ShowLoadingScreen(name);
        await Task.Delay(3600);
        HideLoadingScreen();
        ShowRadialMenu();
    }

    /// <summary>Activates a context-aware profile by hand (empty = back to automatic). Whether it changes the menu or only the look is decided by the profile.</summary>
    private async Task SwitchContextProfileAsync(string id)
    {
        Guid? target = Guid.TryParse(id, out var g) ? g : null;
        if (target is not null && _currentConfig.Profiles.All(p => p.Id != target))
            return;
        _currentConfig.Settings.ActiveProfileOverrideId = target;
        try { await _configStore.SaveAsync(_currentConfig); } catch { }
        ResolveAndApplyActiveProfile(showPopupIfChanged: false);
        ResetCachedMenuWindows();
        var name = target is null ? "automatic" : _currentConfig.Profiles.First(p => p.Id == target).Name;
        await PlayProfileLoadingAsync(target is null ? "automatic profiles" : name);
    }

    private async Task SwitchUserFromTrayAsync(Guid userId)
    {
        if (_userProfiles is null)
            return;

        if (_manageWindow is not null)
        {
            ShowToast("Switch user", "Close the Settings window first (or switch users from its Profiles tab).");
            return;
        }

        try
        {
            var config = await _userProfiles.SwitchAsync(userId, _currentConfig);
            if (config is null)
                return;

            await ApplyConfigAsync(config);
            await PlayProfileLoadingAsync(_userProfiles.ActiveName);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Switching user failed.");
            ShowToast("Switch user failed", ex.Message);
        }
    }

    /// <summary>Closes a menu window shortly after it loses focus (Settings → Features → Close menu when it loses focus).</summary>
    private void AttachFocusLossClose(Window window)
    {
        window.Deactivated += async (_, _) =>
        {
            if (!_currentConfig.Settings.CloseOnFocusLoss)
                return;

            await Task.Delay(300);
            if (window.IsVisible && !window.IsActive && _manageWindow?.IsActive != true && DialogOverlay.Top is null && !OnScreenKeyboardWindow.IsShownOrJustClosed)
            {
                // User switched apps while menu was open: hide without restoring focus to the old app.
                _suppressNextRestore = true;
                window.WindowState = WindowState.Normal;
                window.Hide();
            }
        };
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
        _carouselWindow?.Close();
        _carouselWindow = null;
        _consoleWindow?.Close();
        _consoleWindow = null;
        _ps5Window?.Close();
        _ps5Window = null;
        _xboxWindow?.Close();
        _xboxWindow = null;
    }

    public void ShowHelpWindow()
    {
        if (_helpWindow is not null)
        {
            WindowFocusHelper.BringToFront(_helpWindow);
            return;
        }

        _helpWindow = new HelpWindow(_helpPageProvider);
        _helpWindow.ApplyAppearance(_currentConfig.Settings);
        _helpWindow.Closed += (_, _) => { _helpWindow = null; OnTrackedWindowClosed(); };
        _helpWindow.Show();
        WindowFocusHelper.BringToFront(_helpWindow);
    }

    // ── Saved logins for launchers ──
    private CredentialAutoFillService? _autoFill;
    private bool _fillPromptOpen;

    private ScreenSaverService? _screenSaver;

    private void StartScreenSaver()
    {
        if (_screenSaver is not null)
            return;
        _screenSaver = new ScreenSaverService(() => _currentConfig.Settings, () => new[] { SplashAssetsService.MediaFolders.ScreenSaver(_platform) });
        ScreenSaverHost.Current = _screenSaver;
        _screenSaver.Start();
    }

    private void StartCredentialAutoFill()
    {
        StartScreenSaver();
        _radialMenuViewModel.GalleryProvider = () => GalleryService.BuildCategory(GalleryService.Folder(_platform));
        WireHeaderActions();
        _radialMenuViewModel.ConnectedDevicesProvider = BuildConnectedDevicesCategory;
        _radialMenuViewModel.ProfileProvider = BuildProfileCategory;
        if (_autoFill is not null)
            return;
        _autoFill = _services.GetService<CredentialAutoFillService>();
        if (_autoFill is null)
            return;
        _autoFill.Notify += msg => ShowToast("Saved logins", msg);
        _autoFill.OfferFill += entry => _ = OfferFillAsync(entry);
        _autoFill.Start();
    }

    /// <summary>"Sign in to Steam?" - a prompt the controller can answer; Fill types the saved login into the launcher.</summary>
    private async Task OfferFillAsync(CredentialEntry entry)
    {
        if (_fillPromptOpen || _autoFill is null)
            return;
        _fillPromptOpen = true;
        try
        {
            var settings = _currentConfig.Settings;
            var accent = Application.Current?.FindResource("ThemeAccentBrush") as IBrush ?? new SolidColorBrush(Color.Parse("#4DA3FF"));
            var tcs = new TaskCompletionSource<bool>();
            Window dialog = null!;
            var fill = new Button { Content = "Fill my login", MinWidth = 160, MinHeight = 48, CornerRadius = new CornerRadius(24), FontWeight = FontWeight.SemiBold, Background = accent, Foreground = Brushes.White, BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center, Tag = "default-focus" };
            var no = new Button { Content = "Not now", MinWidth = 110, MinHeight = 48, CornerRadius = new CornerRadius(24), Background = Brushes.Transparent, BorderThickness = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center };
            fill.Click += (_, _) => { tcs.TrySetResult(true); dialog.Close(); };
            no.Click += (_, _) => { tcs.TrySetResult(false); dialog.Close(); };
            var card = new Border
            {
                Width = 440,
                Padding = new Thickness(28),
                CornerRadius = new CornerRadius(26),
                Background = DialogOverlay.CardSurfaceBrush(settings),
                BorderThickness = new Thickness(1),
                Child = new StackPanel
                {
                    Spacing = 14,
                    Children =
                    {
                        new TextBlock { Text = $"Sign in to {entry.Name}?", FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = $"Type your saved login ({entry.Username}) into the sign-in window.", Opacity = 0.75, TextWrapping = TextWrapping.Wrap },
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right, Children = { no, fill } }
                    }
                }
            };
            card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
            dialog = DialogOverlay.Create("Saved login", card, settings, _capabilities);
            dialog.Closed += (_, _) => tcs.TrySetResult(false);
            dialog.Show();
            WindowFocusHelper.BringToFront(dialog, fill);
            if (await tcs.Task)
                await _autoFill.FillAsync(entry);
        }
        finally
        {
            _fillPromptOpen = false;
        }
    }

    // ── Controller mapper (DS4Windows-style) ──
    private ControllerRemapService? _remap;

    private void SyncControllerRemap(AppSettings s)
    {
        _remap ??= _services.GetService<ControllerRemapService>();
        if (_remap is null)
            return;
        _remap.SetMenuVisibleProbe(() => IsAnyMenuVisible() || _oskWindow?.IsVisible == true || DialogOverlay.Top is not null || _manageWindow?.IsActive == true);
        _remap.ProfileChanged -= OnRemapProfileChanged;
        _remap.ProfileChanged += OnRemapProfileChanged;
        _remap.Configure(s.ControllerRemap);
    }

    private void OnRemapProfileChanged(string name) => ShowToast("Controller profile", name);

    // ── Background sound while a menu is open ──
    private readonly BackgroundSoundService _bgSound = new();
    private DispatcherTimer? _bgSoundTimer;
    private string? _randomBgPath;

    private void StartBackgroundSoundWatcher()
    {
        if (_bgSoundTimer is not null)
            return;
        _bgSoundTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _bgSoundTimer.Tick += (_, _) =>
        {
            var s = _currentConfig.Settings;
            string? path = null;
            if (IsAnyMenuVisible() && _loadingWindow?.IsVisible != true)
            {
                // a theme's own sound (Settings → Themes) wins over the general one; a saved path that moved is found again by name
                var fx = EffectiveThemeMedia(f => File.Exists(SplashAssetsService.ResolveUserFile(f, _platform)));
                if (fx.BackgroundRandom)
                {
                    // "Random": one random sound of the user's media, kept while the menu stays open (a new one next time)
                    if (_randomBgPath is null || !File.Exists(_randomBgPath))
                    {
                        var all = SplashAssetsService.GetAssets(isImage: false, s.RemovedSplashAssets, _platform).Where(a => !string.IsNullOrWhiteSpace(a.FilePath) && File.Exists(a.FilePath)).ToList();
                        _randomBgPath = all.Count == 0 ? null : all[Random.Shared.Next(all.Count)].FilePath;
                    }

                    path = _randomBgPath;
                }
                else if (!string.IsNullOrWhiteSpace(fx.BackgroundSoundPath))
                    path = SplashAssetsService.ResolveUserFile(fx.BackgroundSoundPath, _platform);
            }
            else
                _randomBgPath = null;

            if (path is null)
            {
                if (_bgSound.IsPlaying)
                    _bgSound.Stop();
            }
            else
            {
                _bgSound.Start(path);
            }
        };
        _bgSoundTimer.Start();
    }

    // ── Loading screen after launching an app ──
    /// <summary>The menu style a context-aware profile asked for (never saved); null = the style in the settings.</summary>
    private MenuStyleMode? _menuStyleOverride;
    private MenuStyleMode CurrentMenuStyle => _menuStyleOverride ?? _currentConfig.Settings.MenuStyle;

    private EffectiveThemeMedia EffectiveThemeMedia(Func<string, bool>? exists = null) =>
        ThemeMediaResolver.Resolve(_currentConfig.Settings, _capabilities.ResolveEffectiveStyle(CurrentMenuStyle), exists);

    private LoadingScreenWindow? _loadingWindow;
    private CancellationTokenSource? _loadingCts;

    private void ShowLoadingScreen(string appName)
    {
        HideLoadingScreen();
        var fx = EffectiveThemeMedia();
        var window = new LoadingScreenWindow(_currentConfig.Settings, appName, _capabilities.ResolveEffectiveStyle(CurrentMenuStyle), fx.LoadingAnimationId);
        _loadingWindow = window;
        _loadingCts = new CancellationTokenSource();
        var cts = _loadingCts;
        window.Dismissed += () => cts.Cancel();
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_loadingWindow, window))
                _loadingWindow = null;
            cts.Cancel();
        };
        window.Show();
        WindowFocusHelper.BringToFront(window, window);
    }

    private void HideLoadingScreen()
    {
        _loadingCts?.Cancel();
        _loadingWindow?.Close();
        _loadingWindow = null;
    }

    private async Task WatchForAppAsync(HashSet<int> baseline, string? exeName)
    {
        var cts = _loadingCts;
        if (cts is null)
            return;

        var started = DateTime.UtcNow;
        var seconds = EffectiveThemeMedia().LoadingSeconds;
        await AppAppearanceWatcher.WaitAsync(baseline, exeName, TimeSpan.FromSeconds(seconds), cts.Token);

        // keep the page up a moment so it never just flashes
        var shown = DateTime.UtcNow - started;
        if (shown < TimeSpan.FromSeconds(1.5) && !cts.IsCancellationRequested)
            await Task.Delay(TimeSpan.FromSeconds(1.5) - shown);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (ReferenceEquals(_loadingCts, cts))
                HideLoadingScreen();
        });
    }

    /// <summary>Set by the coordinator so the Settings window can start the same download-and-install flow.</summary>
    public static Func<UpdateCheckResult, Task>? UpdateInstallHandler { get; private set; }

    /// <summary>"A new version exists - download and install it?" Yes: download, replace the files and restart.</summary>
    private string JustUpdatedFile => Path.Combine(_platform.GetAppDataDirectory(), "just-updated.txt");

    /// <summary>Written just before the updater restarts the app, so the new version opens Settings once.</summary>
    private void MarkJustUpdated(string? version)
    {
        try
        {
            Directory.CreateDirectory(_platform.GetAppDataDirectory());
            File.WriteAllText(JustUpdatedFile, version ?? "new version");
        }
        catch { }
    }

    /// <summary>After an update installed by the updater: opens Settings one time (and says which version this is).</summary>
    public void ShowSettingsAfterUpdateIfNeeded()
    {
        try
        {
            if (!File.Exists(JustUpdatedFile))
                return;
            var version = File.ReadAllText(JustUpdatedFile).Trim();
            File.Delete(JustUpdatedFile);
            Dispatcher.UIThread.Post(() =>
            {
                ShowManageWindow(0);
                ShowToast("Updated", $"RadialLauncher was updated to {version}.");
            }, DispatcherPriority.Background);
        }
        catch { }
    }

    public Task PromptInstallUpdateAsync(UpdateCheckResult res, bool automatic = false)
    {
        UpdateInstallHandler = r => PromptInstallUpdateAsync(r);
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var settings = _currentConfig.Settings;
            var tcs = new TaskCompletionSource<bool>();
            Window dialog = null!;
            var canInstall = !string.IsNullOrWhiteSpace(res.DownloadUrl);
            var accent = Application.Current?.FindResource("ThemeAccentBrush") as IBrush ?? new SolidColorBrush(Color.Parse("#4DA3FF"));
            var accentColor = (accent as ISolidColorBrush)?.Color ?? Color.Parse("#4DA3FF");
            var textColor = Application.Current?.FindResource("ThemeTextBrush") is ISolidColorBrush tb ? tb.Color : Colors.White;

            // in a console theme the buttons are left to its dialog look (glossy bars, text buttons, flat rectangles ...)
            var themed = DialogOverlay.ThemeSkinActive;
            var primary = new Button
            {
                Content = canInstall ? "Update now" : "Open release page",
                MinWidth = 170,
                MinHeight = 48,
                FontWeight = FontWeight.SemiBold,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Tag = "default-focus"
            };
            var later = new Button
            {
                Content = "Not now",
                MinWidth = 110,
                MinHeight = 48,
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            if (!themed)
            {
                primary.CornerRadius = new CornerRadius(24);
                primary.Background = accent;
                primary.Foreground = Brushes.White;
                primary.BorderThickness = new Thickness(0);
                later.CornerRadius = new CornerRadius(24);
                later.Background = Brushes.Transparent;
                later.BorderThickness = new Thickness(0);
                later.Opacity = 0.85;
            }
            var progress = new ProgressBar { Minimum = 0, Maximum = 1, IsVisible = false, Height = 6, CornerRadius = new CornerRadius(3), Foreground = accent };
            var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.75, FontSize = 13, IsVisible = false };
            var autoBox = new CheckBox { Content = "Install updates automatically from now on", IsVisible = canInstall && !automatic, FontSize = 13, Opacity = 0.85 };

            var cleaned = string.Join("\n", (res.Notes ?? string.Empty).Replace("\r", string.Empty).Split('\n')
                .Select(l => l.TrimStart('#', '*', '-', ' ').Trim()).Where(l => l.Length > 0).Take(8));
            if (cleaned.Length > 420)
                cleaned = cleaned[..420] + "…";

            bool installing = false;
            async Task RunInstallAsync()
            {
                if (installing)
                    return;
                installing = true;
                primary.IsEnabled = false;
                later.Content = "Hide";
                progress.IsVisible = true;
                status.IsVisible = true;
                status.Text = "Downloading the update…";
                var (ok, message) = await UpdateInstaller.PrepareAsync(res.DownloadUrl!, new Progress<double>(p => progress.Value = p));
                if (ok && Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
                {
                    status.Text = "Installing… RadialLauncher restarts in a moment.";
                    MarkJustUpdated(res.LatestVersion);
                    progress.Value = 1;
                    await Task.Delay(900);
                    tcs.TrySetResult(true);
                    dialog.Close();
                    Quit(lifetime);
                    return;
                }

                status.Text = message;
                installing = false;
                primary.IsEnabled = true;
                primary.Content = "Try again";
                later.Content = "Close";
            }

            later.Click += (_, _) => { tcs.TrySetResult(false); dialog.Close(); };
            primary.Click += async (_, _) =>
            {
                if (!canInstall)
                {
                    try { Process.Start(new ProcessStartInfo { FileName = res.ReleaseUrl ?? "", UseShellExecute = true }); } catch { }
                    tcs.TrySetResult(false);
                    dialog.Close();
                    return;
                }

                if (autoBox.IsChecked == true && !settings.AutoInstallUpdates)
                {
                    settings.AutoInstallUpdates = true;
                    try { await _configStore.SaveAsync(_currentConfig); } catch { }
                }

                await RunInstallAsync();
            };

            var iconCircle = new Border
            {
                Width = 60,
                Height = 60,
                CornerRadius = new CornerRadius(30),
                Background = new SolidColorBrush(Color.FromArgb(48, accentColor.R, accentColor.G, accentColor.B)),
                Child = new PathIcon { Data = BuiltInIcons.GetGeometry("builtin:downloads"), Width = 26, Height = 26, Foreground = accent, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            var headline = new StackPanel
            {
                Spacing = 4,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = automatic ? "Updating RadialLauncher" : "A new version is ready", FontSize = 20, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = $"Version {res.LatestVersion}  ·  you have {res.CurrentVersion}", FontSize = 13, Opacity = 0.65 }
                }
            };
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16 };
            header.Children.Add(iconCircle);
            Grid.SetColumn(headline, 1);
            header.Children.Add(headline);

            var body = new StackPanel { Spacing = 16 };
            body.Children.Add(header);
            body.Children.Add(new TextBlock
            {
                Text = canInstall ? "RadialLauncher will download the update, install it and restart by itself. Your menus and settings are kept." : "This release has no download for your system. Open its page to get it.",
                TextWrapping = TextWrapping.Wrap,
                Opacity = 0.8,
                FontSize = 14
            });
            if (cleaned.Length > 0)
            {
                body.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Padding = new Thickness(14, 12),
                    Background = new SolidColorBrush(Color.FromArgb(18, textColor.R, textColor.G, textColor.B)),
                    Child = new ScrollViewer
                    {
                        MaxHeight = 120,
                        Content = new TextBlock { Text = cleaned, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Opacity = 0.75 }
                    }
                });
            }

            body.Children.Add(progress);
            body.Children.Add(status);
            body.Children.Add(autoBox);
            body.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 4, 0, 0),
                Children = { later, primary }
            });

            var card = new Border
            {
                Width = 500,
                Padding = new Thickness(30),
                CornerRadius = new CornerRadius(28),
                Background = DialogOverlay.CardSurfaceBrush(settings),
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(Color.FromArgb(46, textColor.R, textColor.G, textColor.B)),
                BoxShadow = new BoxShadows(new BoxShadow { Blur = 40, OffsetY = 12, Color = Color.FromArgb(90, 0, 0, 0) }),
                Child = body
            };
            dialog = DialogOverlay.Create("Update available", card, settings, _capabilities);
            dialog.Closed += (_, _) => tcs.TrySetResult(false);
            dialog.Show();
            WindowFocusHelper.BringToFront(dialog, primary);
            if (automatic && canInstall)
                _ = RunInstallAsync();
            await tcs.Task;
        });
    }

    /// <summary>Quit from the tray menu; asks first when "Confirm before quitting" is on.</summary>
    public async void RequestQuit(IClassicDesktopStyleApplicationLifetime lifetime)
    {
        if (_currentConfig.Settings.ConfirmBeforeQuit && !await ConfirmQuitAsync())
            return;
        Quit(lifetime);
    }

    private Task<bool> ConfirmQuitAsync() => Dispatcher.UIThread.InvokeAsync(async () =>
    {
        var tcs = new TaskCompletionSource<bool>();
        Window dialog = null!;
        var yes = new Button { Content = AppStrings.Translate("Quit"), MinWidth = 100, MinHeight = 44 };
        var no = new Button { Content = AppStrings.Cancel, MinWidth = 100, MinHeight = 44 };
        yes.Click += (_, _) => { tcs.TrySetResult(true); dialog.Close(); };
        no.Click += (_, _) => { tcs.TrySetResult(false); dialog.Close(); };

        var card = new Border
        {
            Width = 380,
            Padding = new Thickness(22),
            CornerRadius = new CornerRadius(14),
            Background = DialogOverlay.CardSurfaceBrush(_currentConfig.Settings),
            BorderThickness = new Thickness(1.5),
            Child = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = AppStrings.Translate("Quit RadialLauncher?"), FontSize = 17, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = AppStrings.Translate("The menu and hotkeys will stop working until you start it again."), TextWrapping = TextWrapping.Wrap, Opacity = 0.8 },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { no, yes } }
                }
            }
        };
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
        dialog = DialogOverlay.Create("Quit", card, _currentConfig.Settings, _capabilities);
        dialog.Closed += (_, _) => tcs.TrySetResult(false);
        dialog.Show();
        WindowFocusHelper.BringToFront(dialog, no);
        return await tcs.Task;
    });

    public void Quit(IClassicDesktopStyleApplicationLifetime lifetime)
    {
        _bgSound.Stop();
        _consoleWindow?.Close();
        _ps5Window?.Close();
        _xboxWindow?.Close();
        _floatingWindow?.Close();
        _carouselWindow?.Close();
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
            var power = PowerQuestions.For(node.Name);
            var confirmed = power is not null
                ? await ConfirmPrompt.ShowAsync(_currentConfig.Settings, _capabilities, "Are you sure?", power.Text, power.ConfirmLabel)
                : await ShowLaunchConfirmationAsync(node.Name);
            if (!confirmed)
                return;
        }

        // web pages: the browser chosen in Features & System (built-in browser, app window or system browser)
        if (RadialLauncher.App.Services.Browser.BrowserService.Wants(node.AppDetails, _currentConfig.Settings))
        {
            _suppressNextRestore = true;
            await Dispatcher.UIThread.InvokeAsync(() => Browser.OpenAsync(node.AppDetails.Command));
            return;
        }

        if (node.AppDetails.LaunchType != LaunchType.KeyboardShortcut)
            _suppressNextRestore = true;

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
        else if (node.AppDetails.LaunchType == LaunchType.OpenProfilePicker)
        {
            _reopenMenuAfterProfile = true;                              // Back returns to the menu it was started from
            await Dispatcher.UIThread.InvokeAsync(ShowProfilePicker);
            result = LaunchResult.Ok();
        }
        else if (node.AppDetails.LaunchType == LaunchType.SwitchUser)
        {
            if (Guid.TryParse(node.AppDetails.Command, out var userId))
                await Dispatcher.UIThread.InvokeAsync(() => _ = SwitchUserFromTrayAsync(userId));
            result = LaunchResult.Ok();
        }
        else if (node.AppDetails.LaunchType == LaunchType.SwitchContextProfile)
        {
            await Dispatcher.UIThread.InvokeAsync(() => _ = SwitchContextProfileAsync(node.AppDetails.Command));
            result = LaunchResult.Ok();
        }
        else if (node.AppDetails.LaunchType == LaunchType.OpenGallery)
        {
            await Dispatcher.UIThread.InvokeAsync(() => GalleryService.Open(node.AppDetails.Command, _platform, _currentConfig.Settings));
            result = LaunchResult.Ok();
        }
        else if (node.AppDetails.LaunchType == LaunchType.EndTask)
        {
            result = await EndTaskWithConfirmationAsync(node.AppDetails.Command, node.Name);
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
            var wantLoading = EffectiveThemeMedia().LoadingEnabled &&
                              node.AppDetails.LaunchType is LaunchType.Executable or LaunchType.Flatpak or LaunchType.DesktopOrUrl or LaunchType.ShellCommand;
            HashSet<int>? baseline = null;
            if (wantLoading)
            {
                baseline = await Task.Run(AppAppearanceWatcher.Baseline);
                await Dispatcher.UIThread.InvokeAsync(() => ShowLoadingScreen(node.Name));
            }

            result = node.AppDetails.LaunchType == LaunchType.ShellCommand && node.AppDetails.Command.StartsWith("@sudo ", StringComparison.Ordinal)
                ? await RunAsRootAsync(node.AppDetails.Command[6..])
                : await _processLauncher.LaunchAsync(node.AppDetails);
            if (result.Success)
                await _launchHistory.RecordLaunchAsync(node);

            if (wantLoading)
            {
                if (result.Success)
                    _ = WatchForAppAsync(baseline!, AppAppearanceWatcher.ExeNameFrom(node.AppDetails.Command));
                else
                    await Dispatcher.UIThread.InvokeAsync(HideLoadingScreen);
            }
        }

        if (result.Success && _currentConfig.Settings.ShowLaunchToast && node.AppDetails.LaunchType is not (LaunchType.EndTask or LaunchType.OpenGallery or LaunchType.OpenProfilePicker or LaunchType.SwitchUser or LaunchType.SwitchContextProfile))
            ShowToast("Launched", node.Name);

        if (!result.Success)
        {
            _logger.LogWarning("Launch failed for {AppName}: {Error}", node.Name, result.ErrorMessage);
            await Dispatcher.UIThread.InvokeAsync(() =>
                ShowToast($"Could not launch {node.Name}", result.ErrorMessage ?? "Unknown error."));
        }
    }

    /// <summary>
    /// Runs a shell command as root (Linux "restart into another OS"). With your administrator password saved under Settings → Credentials it is
    /// handed to sudo on its standard input (never on a command line); without it, the system's own password prompt (pkexec) appears.
    /// </summary>
    private async Task<LaunchResult> RunAsRootAsync(string command)
    {
        var password = _services.GetService<RadialLauncher.Infrastructure.Security.CredentialVault>()?.GetPassword(CredentialPresets.SystemPasswordId);
        try
        {
            if (string.IsNullOrEmpty(password))
            {
                var psi0 = new ProcessStartInfo("pkexec") { UseShellExecute = false };
                psi0.ArgumentList.Add("sh");
                psi0.ArgumentList.Add("-c");
                psi0.ArgumentList.Add(command);
                Process.Start(psi0);
                ShowToast("Administrator password", "Save it under Settings → Credentials to skip this prompt next time.");
                return LaunchResult.Ok();
            }

            var psi = new ProcessStartInfo("sh") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true };
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add("sudo -S -p '' sh -c \"$1\"");
            psi.ArgumentList.Add("radial");
            psi.ArgumentList.Add(command);
            using var proc = Process.Start(psi);
            if (proc is null)
                return LaunchResult.Fail("Could not start sudo.");
            await proc.StandardInput.WriteLineAsync(password);
            proc.StandardInput.Close();
            // A successful restart ends everything; if sudo comes back, say why.
            if (await Task.Run(() => proc.WaitForExit(8000)) && proc.ExitCode != 0)
            {
                var err = (await proc.StandardError.ReadToEndAsync()).Trim();
                return LaunchResult.Fail(err.Contains("incorrect", StringComparison.OrdinalIgnoreCase) || err.Contains("try again", StringComparison.OrdinalIgnoreCase)
                    ? "The saved administrator password was not accepted. Update it under Settings → Credentials."
                    : (err.Length > 0 ? err : "The command failed."));
            }

            return LaunchResult.Ok();
        }
        catch (Exception ex)
        {
            return LaunchResult.Fail(ex.Message);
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

    private Task<int?> ShowCustomTimerDialogAsync()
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
            var card = new Border
            {
                Width = 340,
                Padding = new Thickness(20),
                CornerRadius = new CornerRadius(14),
                Background = DialogOverlay.CardSurfaceBrush(_currentConfig.Settings),
                BorderThickness = new Thickness(1.5),
                Child = new StackPanel
                {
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
            card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
            var dialog = DialogOverlay.Create("Custom Timer (minutes)", card, _currentConfig.Settings, _capabilities);

            startBtn.Click += (_, _) => { tcs.TrySetResult((int)Math.Round(numBox.Value ?? 15)); dialog.Close(); };
            cancelBtn.Click += (_, _) => { tcs.TrySetResult(null); dialog.Close(); };
            dialog.Closed += (_, _) => tcs.TrySetResult(null);
            dialog.Show();
            WindowFocusHelper.BringToFront(dialog, numBox);
            return await tcs.Task;
        });
    }

    private Task<bool> ShowLaunchConfirmationAsync(string appName, PowerQuestions.Question? power = null)
    {
        if (_currentConfig.Settings.EnableNarration)
            _narration.Speak($"Confirm running {appName}", _currentConfig.Settings.LanguageCode);

        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var tcs = new TaskCompletionSource<bool>();
            Window dialog = null!;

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
            var surfaceBrush = DialogOverlay.CardSurfaceBrush(_currentConfig.Settings);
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
                Content = power?.ConfirmLabel ?? "Confirm",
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
            var contentStack = new StackPanel
            {
                Spacing = 14,
                Children = { headerGrid }
            };

            try
            {
                var imgName = _currentConfig.Settings.ConfirmationImageAsset;
                if (!string.IsNullOrWhiteSpace(imgName) && !string.Equals(imgName, "(None)", StringComparison.OrdinalIgnoreCase))
                {
                    var imgItem = SplashAssetsService.GetAssets(isImage: true, _currentConfig.Settings.RemovedSplashAssets, _platform)
                        .FirstOrDefault(a => string.Equals(a.Name, imgName, StringComparison.OrdinalIgnoreCase));
                    var bmp = imgItem is not null ? SplashAssetsService.TryLoadBitmap(imgItem) : null;
                    if (bmp is not null)
                    {
                        contentStack.Children.Add(new Border
                        {
                            CornerRadius = new CornerRadius(10),
                            ClipToBounds = true,
                            MaxHeight = 180,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            Child = new Image { Source = bmp, Stretch = Stretch.Uniform, MaxHeight = 180 }
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                _crashLog.Log(DiagnosticLogLevel.Warning, "Failed to load confirmation image media.", ex);
            }

            try
            {
                var sndName = _currentConfig.Settings.ConfirmationSoundAsset;
                if (!string.IsNullOrWhiteSpace(sndName) && !string.Equals(sndName, "(None)", StringComparison.OrdinalIgnoreCase))
                {
                    var sndItem = SplashAssetsService.GetAssets(isImage: false, _currentConfig.Settings.RemovedSplashAssets, _platform)
                        .FirstOrDefault(a => string.Equals(a.Name, sndName, StringComparison.OrdinalIgnoreCase));
                    if (sndItem is not null)
                        SplashAssetsService.PlayAssetSoundAsync(sndItem);
                }
            }
            catch (Exception ex)
            {
                _crashLog.Log(DiagnosticLogLevel.Warning, "Failed to play confirmation sound media.", ex);
            }

            contentStack.Children.Add(new Border
            {
                Padding = new Thickness(14, 12),
                CornerRadius = new CornerRadius(10),
                Background = cardBrush,
                Child = new TextBlock
                {
                    Text = power?.Text ?? string.Format(AppStrings.Translate("Are you sure you want to run \"{0}\"?"), appName),
                    FontSize = 14.5,
                    Foreground = textBrush,
                    TextWrapping = TextWrapping.Wrap
                }
            });
            contentStack.Children.Add(buttonsGrid);

            var card = new Border
            {
                Width = 420,
                Padding = new Thickness(24),
                CornerRadius = new CornerRadius(16),
                Background = surfaceBrush,
                BorderBrush = borderBrush,
                BorderThickness = new Thickness(1.5),
                Child = contentStack
            };
            (power is null ? confirmBtn : cancelBtn).Tag = "default-focus";
            dialog = DialogOverlay.Create("Confirm Action", card, _currentConfig.Settings, _capabilities);
            dialog.Closed += (_, _) => tcs.TrySetResult(false);
            MenuNavigationKeyHelper.AttachButtonRowNavigation(
                dialog,
                _currentConfig.Settings,
                initialIndex: power is null ? 1 : 0,          // a power action starts on Cancel, so a stray press never shuts the computer down
                onCancel: () => { tcs.TrySetResult(false); dialog.Close(); },
                cancelBtn,
                confirmBtn);

            dialog.Show();
            WindowFocusHelper.BringToFront(dialog, power is null ? confirmBtn : cancelBtn);
            return await tcs.Task;
        });
    }

    /// <summary>macOS (osascript) and Linux (notify-send) system notifications. Returns false when unavailable.</summary>
    private bool TryShowNativeNotification(string title, string message)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                static string Esc(string v) => v.Replace("\\", "\\\\").Replace("\"", "\\\"");
                var psi = new System.Diagnostics.ProcessStartInfo("/usr/bin/osascript") { UseShellExecute = false, CreateNoWindow = true };
                psi.ArgumentList.Add("-e");
                psi.ArgumentList.Add($"display notification \"{Esc(message)}\" with title \"{Esc(title)}\"");
                System.Diagnostics.Process.Start(psi);
                return true;
            }

            if (OperatingSystem.IsLinux() && (_services.GetService<ICommandAvailabilityChecker>()?.IsCommandAvailable("notify-send") ?? false))
            {
                var psi = new System.Diagnostics.ProcessStartInfo("notify-send") { UseShellExecute = false, CreateNoWindow = true };
                psi.ArgumentList.Add(title);
                psi.ArgumentList.Add(message);
                System.Diagnostics.Process.Start(psi);
                return true;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Native notification failed; using the in-app toast.");
        }

        return false;
    }

    private void ShowToast(string title, string message, NotificationKind kind = NotificationKind.Info)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => ShowToast(title, message, kind));
            return;
        }

        NotificationHistory.Add(title, message, kind);             // every notification is kept for the Notification Center

        if (_currentConfig.Settings.UseNativeNotifications && TryShowNativeNotification(title, message))
            return;

        if (Ps3Active)
        {
            Ps3Toasts.Show(title, message, kind, _currentConfig.Settings);           // PlayStation 3: a dark translucent bar at the top-right
            return;
        }

        if (SwitchActive)
        {
            SwitchToasts.Show(title, message, kind, _currentConfig.Settings);        // Switch: a rounded banner at the top-centre
            return;
        }

        if (Switch2Active)
        {
            Switch2Toasts.Show(title, message, kind, _currentConfig.Settings);       // Switch 2: a rounded card at the top-centre
            return;
        }

        if (Xbox360Active)
        {
            Xbox360Toasts.Show(title, message, kind, _currentConfig.Settings);       // Xbox 360: a rounded pill at the bottom-centre with the green ball
            return;
        }

        if (Ps4Active)
        {
            Ps4Toasts.Show(title, message, kind, _currentConfig.Settings);           // PlayStation 4: a dark navy bar at the top-right
            return;
        }

        if (XboxOneActive)
        {
            XboxOneToasts.Show(title, message, kind, _currentConfig.Settings);       // Xbox One: a flat dark panel with a green bar
            return;
        }

        if (XboxActive)
        {
            XboxXToasts.Show(title, message, kind, _currentConfig.Settings);          // Xbox: a dark card at the top-centre with a green icon block
            return;
        }

        if (Ps5Active)
        {
            Views.PS5.Ps5Toasts.Show(title, message, kind, _currentConfig.Settings);      // PlayStation 5: glass cards at the top-left
            return;
        }

        try
        {
            var toast = new ToastNotificationWindow();
            toast.ShowToast(title, message, _currentConfig.Settings);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to display toast notification: {Title}", title);
        }
    }
}
