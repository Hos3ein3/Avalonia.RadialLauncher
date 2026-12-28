using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views.PS5;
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
using RadialLauncher.Infrastructure.GameArt;

namespace RadialLauncher.App.Services;

// The PlayStation 5 theme's pages (Views/Themes/PS5) and what they need from the shared logic: Notification Center, quick Settings, Store and its
// detail page, controller notifications, and fetching the Store when it is opened.
public sealed partial class AppCoordinator
{
    private Ps5NotificationCenterWindow? _ps5Notifications;
    private Avalonia.Controls.Window? _ps5Settings;
    private Avalonia.Controls.Window? _ps5Store;
    private Avalonia.Controls.Window? _ps5Detail;
    private bool _storeRequested;
    private DispatcherTimer? _controllerTimer;
    private readonly ControllerStatusTracker _controllerStatus = new();
    private bool _controllerPollBusy;
    private readonly ControllerLightbarService _lightbars = new();
    private IReadOnlyList<ControllerBatteryInfo> _lastPads = Array.Empty<ControllerBatteryInfo>();
    private DispatcherTimer? _rainbowTimer;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    /// <summary>The PS5 pages tick when the focus moves and click when something is chosen, as the sound setting allows.</summary>
    private void WirePs5Sounds()
    {
        // the sound of the theme is read at every sound: a change in the quick settings (Theme → Move and select sound) is heard at once
        Ps5Sounds.Move = () => { if (_currentConfig.Settings.EnableSoundFeedback) { ApplyNavigationSound(); _soundFeedback.PlayHover(); } };
        Ps5Sounds.Select = () => { if (_currentConfig.Settings.EnableSoundFeedback) { ApplyNavigationSound(); _soundFeedback.PlayClick(); } };
        XboxXSounds.Move = Ps5Sounds.Move;
        XboxXSounds.Select = Ps5Sounds.Select;
        XboxOneSounds.Move = Ps5Sounds.Move;
        XboxOneSounds.Select = Ps5Sounds.Select;
        Ps4Sounds.Move = Ps5Sounds.Move;
        Ps4Sounds.Select = Ps5Sounds.Select;
        Xbox360Sounds.Move = Ps5Sounds.Move;
        Xbox360Sounds.Select = Ps5Sounds.Select;
        Switch2Sounds.Move = Ps5Sounds.Move;
        Switch2Sounds.Select = Ps5Sounds.Select;
        SwitchSounds.Move = Ps5Sounds.Move;
        SwitchSounds.Select = Ps5Sounds.Select;
        Ps3Sounds.Move = Ps5Sounds.Move;
        Ps3Sounds.Select = Ps5Sounds.Select;
    }

    private static bool Ps5Active => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.PlayStation5;

    /// <summary>
    /// A link from a page of a theme (the Store, a game's page). With "Inside the menu" the browser is a panel of the menu window: the page steps
    /// aside while it is open and comes back when it closes. Otherwise the browser opens inside the page itself, as before.
    /// </summary>
    private void OpenLinkFrom<T>(string url, T page) where T : Avalonia.Controls.Window, RadialLauncher.App.Services.Browser.IBrowserHost
    {
        if (_currentConfig.Settings.BrowserMode == BrowserMode.InMenu && ActiveNonRadialMenu() is RadialLauncher.App.Services.Browser.IBrowserHost menu && !ReferenceEquals(menu, page))
        {
            // every page of the theme that is open steps aside (the Store under a game's page too), so the menu with the browser is what is seen
            var aside = new[] { _ps5Store, _ps5Detail, _ps5Settings, page }.Where(w => w is { IsVisible: true }).Distinct().Cast<Avalonia.Controls.Window>().ToList();
            foreach (var w in aside)
                w.Hide();
            _ = Browser.OpenAsync(url, menu, () =>
            {
                foreach (var w in aside)
                {
                    w.Show();
                    WindowFocusHelper.BringToFrontSoon(w);
                }
            });
            return;
        }

        _ = Browser.OpenAsync(url, page);
    }

    private void BackToPs5Home()
    {
        BackToXboxHome();
        BackToXboxOneHome();
        BackToPs4Home();
        BackToXbox360Home();
        BackToSwitch2Home();
        BackToSwitchHome();
        BackToPs3Home();
        if (_ps5Window is { IsVisible: true } home)
            WindowFocusHelper.BringToFront(home);
    }

    // ── Notification Center ──────────────────────────────────────────────────

    private int _testNotificationIndex;

    /// <summary>--dev only: shows the next sample notification (controller connected, disconnected, low battery, store, warning, info).</summary>
    private void SendTestNotification()
    {
        var samples = new (string, string, NotificationKind)[]
        {
            ("Controller connected", "Xbox Wireless Controller", NotificationKind.ControllerConnected),
            ("Controller disconnected", "Xbox Wireless Controller", NotificationKind.ControllerDisconnected),
            ("Low battery", "Xbox Wireless Controller has 15% left.", NotificationKind.LowBattery),
            ("Store", "A game on your wishlist is on sale.", NotificationKind.Store),
            ("Warning", "This is a test warning.", NotificationKind.Warning),
            ("Info", "This is a test notification.", NotificationKind.Info)
        };
        var (title, message, kind) = samples[_testNotificationIndex++ % samples.Length];
        ShowToast(title, message, kind);
    }

    private void ShowPs5Notifications()
    {
        WirePs5Sounds();
        if (Ps4Active)
        {
            ShowPs4Notifications();
            return;
        }

        if (Xbox360Active)
        {
            ShowXbox360Notifications();
            return;
        }

        if (Switch2Active)
        {
            ShowSwitch2Notifications();
            return;
        }

        if (SwitchActive)
        {
            ShowSwitchNotifications();
            return;
        }

        if (Ps3Active)
        {
            ShowPs3Notifications();
            return;
        }

        if (XboxOneActive)
        {
            ShowXboxOneGuide(1);
            return;
        }

        if (XboxActive)
        {
            ShowXboxGuide(1);                                   // Xbox: the notifications are a tab of the Guide
            return;
        }

        if (_ps5Notifications is { IsVisible: true })
            return;
        var window = new Ps5NotificationCenterWindow(_currentConfig.Settings);
        _ps5Notifications = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_ps5Notifications, window))
                _ps5Notifications = null;
            BackToPs5Home();
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);
    }

    // ── quick Settings ───────────────────────────────────────────────────────

    private void ShowPs5Settings()
    {
        WirePs5Sounds();
        if (_ps5Settings is { IsVisible: true })
            return;
        var host = new Ps5SettingsHost
        {
            Controllers = () => { try { return _gamepad.GetConnectedControllers(); } catch { return Array.Empty<ControllerBatteryInfo>(); } },
            SupportsNativeNotifications = !_platform.IsWindows,
            OpenAllSettings = () => ShowManageWindow(1),
            SwitchUser = OpenProfilePickerFromMenu,
            AddAccount = OpenAddProfileFromMenu,
            RefreshStore = RefreshStoreNow,
            OpenNotifications = ShowPs5Notifications,
            SendTestNotification = Program.IsDevLaunch ? SendTestNotification : null,
            Network = new NetworkService(),
            Notify = (title, message) => ShowToast(title, message),
            Devices = DeviceLines,
            Gamepad = _gamepad,
            ApplyLightbar = _ => { _lightbars.Reset(); ApplyLightbarsNow(); },
            Library = LibraryPrograms,
            RescanLibraries = RescanGameLibrariesAsync,
            CurrentVersion = RadialLauncher.Infrastructure.Platform.UpdateCheckService.GetCurrentVersion,
            CheckForUpdates = () => _ = CheckForUpdatesFromQuickSettingsAsync(),
            ChangeMenuStyle = mode => _ = ChangeMenuStyleFromQuickSettingsAsync(mode),
            Sounds = () => SplashAssetsService.GetAssets(isImage: false, _currentConfig.Settings.RemovedSplashAssets, _platform)
                .Where(a => !string.IsNullOrWhiteSpace(a.FilePath) && File.Exists(a.FilePath)).Select(a => (Path.GetFileNameWithoutExtension(a.Name), a.FilePath!)).ToList()
        };
        Avalonia.Controls.Window window;
        Func<bool> settingsChanged;
        if (Ps3Active)
        {
            var x = new Ps3SettingsWindow(_currentConfig.Settings, host);
            window = x;
            settingsChanged = () => x.Changed;
        }
        else if (Xbox360Active)
        {
            var t = new Xbox360SettingsWindow(_currentConfig.Settings, host);
            window = t;
            settingsChanged = () => t.Changed;
        }
        else if (Switch2Active)
        {
            var t = new Switch2SettingsWindow(_currentConfig.Settings, host);
            window = t;
            settingsChanged = () => t.Changed;
        }
        else if (SwitchActive)
        {
            var t = new SwitchSettingsWindow(_currentConfig.Settings, host);
            window = t;
            settingsChanged = () => t.Changed;
        }
        else if (Ps4Active)
        {
            var q = new Ps4SettingsWindow(_currentConfig.Settings, host);
            window = q;
            settingsChanged = () => q.Changed;
        }
        else if (XboxOneActive)
        {
            var o = new XboxOneSettingsWindow(_currentConfig.Settings, host);
            window = o;
            settingsChanged = () => o.Changed;
        }
        else if (XboxActive)
        {
            var x = new XboxXSettingsWindow(_currentConfig.Settings, host);
            window = x;
            settingsChanged = () => x.Changed;
        }
        else
        {
            var p = new Ps5SettingsWindow(_currentConfig.Settings, host);
            window = p;
            settingsChanged = () => p.Changed;
        }

        _ps5Settings = window;
        window.Closed += async (_, _) =>
        {
            if (ReferenceEquals(_ps5Settings, window))
                _ps5Settings = null;
            BackToPs5Home();                                    // back returns to the menu it was opened from
            var menuWasOpen = IsAnyMenuVisible();
            if (settingsChanged())
            {
                try
                {
                    await _configStore.SaveAsync(_currentConfig);
                    await ApplyConfigAsync(_currentConfig);         // this closes the cached menu windows ...
                    if (menuWasOpen)
                        ShowRadialMenu();                           // ... so the menu comes back at once, with the new colours and settings
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Applying the quick settings failed.");
                }
            }

            if (window is Switch2SettingsWindow { ReopenRequested: true } or SwitchSettingsWindow { ReopenRequested: true })
                Avalonia.Threading.Dispatcher.UIThread.Post(ShowPs5Settings);        // Dark / Light changed: the page comes back in the other colours
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);
    }

    /// <summary>"Check for updates" in the quick settings: the same check and the same install question as in Settings, the question as a dialog of the theme.</summary>
    private async Task CheckForUpdatesFromQuickSettingsAsync()
    {
        try
        {
            ShowToast("Updates", "Looking for a new version…", NotificationKind.Info);
            var res = await _updateCheck.CheckForUpdatesAsync(_currentConfig.Settings.UpdateCheckUrl);
            if (!string.IsNullOrWhiteSpace(res.ErrorMessage))
                ShowToast("Updates", "The check failed: " + res.ErrorMessage, NotificationKind.Warning);
            else if (res.IsUpdateAvailable && !string.IsNullOrWhiteSpace(res.LatestVersion))
                await PromptInstallUpdateAsync(res);
            else
                ShowToast("Updates", $"You have the latest version ({res.CurrentVersion}).", NotificationKind.Info);
        }
        catch (Exception ex)
        {
            ShowToast("Updates", "The check failed: " + ex.Message, NotificationKind.Warning);
        }
    }

    /// <summary>A new theme was chosen in the quick settings: ask "apply and restart?" (a dialog of the theme in use); only yes changes anything.</summary>
    private async Task ChangeMenuStyleFromQuickSettingsAsync(MenuStyleMode mode)
    {
        var name = mode == MenuStyleMode.Auto ? "Automatic" : RadialLauncher.App.Controls.ThemeMediaPanel.PrettyName(mode);
        var apply = await ConfirmPrompt.ShowAsync(_currentConfig.Settings, _capabilities, "Change the theme?", $"RadialLauncher switches to “{name}” and restarts.", "Apply and restart");
        if (!apply)
            return;
        _currentConfig.Settings.MenuStyle = mode;
        try { await _configStore.SaveAsync(_currentConfig); }
        catch (Exception ex)
        {
            ShowToast("Theme", "The theme could not be saved: " + ex.Message, NotificationKind.Warning);
            return;
        }

        if (AppRestart.RelaunchSoon() && Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime lifetime)
            Quit(lifetime);
        else
            ShowToast("Theme", "The theme was saved. Restart RadialLauncher to use it.", NotificationKind.Info);
    }

    /// <summary>This computer's battery, the controllers and the other devices that report one, as lines of text.</summary>
    private IReadOnlyList<string> DeviceLines()
    {
        var lines = new List<string>();
        try
        {
            var snap = _services.GetService<IBatteryStatusService>()?.GetStatus();
            if (snap is not null)
            {
                if (snap.LaptopBatteryPercent is { } laptop)
                    lines.Add(BatteryText("This computer", laptop, snap.LaptopIsCharging));
                foreach (var c in snap.Controllers)
                    lines.Add(BatteryText(c.Name, c.BatteryPercent, c.IsCharging));
                foreach (var d in snap.Peripherals)
                    lines.Add(BatteryText(d.Name, d.BatteryPercent, d.IsCharging));
            }
        }
        catch
        {
            // the battery service would not answer
        }

        return lines;
    }

    /// <summary>The games of the library with the program name to match them by (for the per-game controller pages).</summary>
    private IReadOnlyList<(string Name, string Program)> LibraryPrograms() =>
        _currentConfig.GameLibrary.Where(g => !g.Hidden && !string.IsNullOrWhiteSpace(g.Name) && !string.IsNullOrWhiteSpace(g.Command) && g.LaunchType == LaunchType.Executable)
            .Select(g => (g.Name, Path.GetFileNameWithoutExtension(g.Command.Trim().Trim('"').Replace('\\', '/').TrimEnd('/'))))
            .Where(g => !string.IsNullOrWhiteSpace(g.Item2)).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();

    private bool _libraryScanBusy;

    /// <summary>
    /// "Rescan game libraries": asks every game launcher of this computer (Steam, Epic, GOG ...) what is installed, merges it into the library
    /// (what you edited is kept), saves, and draws the menus again. Returns what to tell the user.
    /// </summary>
    private async Task<string> RescanGameLibrariesAsync()
    {
        var service = _services.GetService<RadialLauncher.Infrastructure.GameLibrary.GameLibraryService>();
        if (service is null)
            return "Game libraries cannot be scanned here.";
        if (_libraryScanBusy)
            return "A scan is already running.";
        _libraryScanBusy = true;
        try
        {
            var library = _currentConfig.GameLibrary.Select(g => g.Clone()).ToList();
            int found = 0, added = 0, removed = 0, sources = 0;
            foreach (var source in service.SourcesForThisPlatform())
            {
                var result = await service.ScanAsync(source.Key, library);
                library = result.Library.ToList();
                found += result.Found;
                added += result.Added;
                removed += result.Removed;
                sources++;
            }

            _currentConfig.GameLibrary = library;
            await _configStore.SaveAsync(_currentConfig);
            _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: false);
            var message = found == 0
                ? $"No installed games found in {sources} launcher(s)."
                : $"{found} installed game(s) found: {added} new, {removed} removed.";
            ShowToast("Game libraries", message);
            return message;
        }
        finally
        {
            _libraryScanBusy = false;
        }
    }

    // ── Store ────────────────────────────────────────────────────────────────

    /// <summary>
    /// The Store is fetched when it is opened, not when the launcher starts (the PlayStation 5 theme): its page shows what is saved at once,
    /// with shimmering placeholders on the cards being loaded, and fills in as prices, lists and covers arrive.
    /// </summary>
    private async Task FetchStoreOnOpenAsync()
    {
        _storeRequested = true;
        using var busy = CardLoading.Begin("store");          // busy from the first moment, before the first request goes out
        for (var i = 0; i < 200 && _gameDataBusy; i++)
            await Task.Delay(300);                             // another refresh is running: let it finish, then ask again
        try { await Task.Run(() => RefreshGameDataAsync(false)); } catch { }
    }

    private void ShowPs5Store(MenuNode storeNode)
    {
        WirePs5Sounds();
        if (_ps5Store is { IsVisible: true })
            return;
        var settings = _currentConfig.Settings;
        Avalonia.Controls.Window window;
        if (Ps3Active)
        {
            var x = new Ps3StoreWindow(settings, () => RadialMenuViewModel.BuildStoreCategory(_currentConfig.Settings));
            x.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
            x.LinkRequested += url => OpenLinkFrom(url, x);
            x.RefreshRequested += RefreshStoreNow;
            window = x;
        }
        else if (Xbox360Active)
        {
            var t = new Xbox360StoreWindow(settings, () => RadialMenuViewModel.BuildStoreCategory(_currentConfig.Settings));
            t.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
            t.LinkRequested += url => OpenLinkFrom(url, t);
            t.RefreshRequested += RefreshStoreNow;
            window = t;
        }
        else if (Switch2Active)
        {
            var t = new Switch2StoreWindow(settings, () => RadialMenuViewModel.BuildStoreCategory(_currentConfig.Settings));
            t.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
            t.LinkRequested += url => OpenLinkFrom(url, t);
            t.RefreshRequested += RefreshStoreNow;
            window = t;
        }
        else if (SwitchActive)
        {
            var t = new SwitchStoreWindow(settings, () => RadialMenuViewModel.BuildStoreCategory(_currentConfig.Settings));
            t.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
            t.LinkRequested += url => OpenLinkFrom(url, t);
            t.RefreshRequested += RefreshStoreNow;
            window = t;
        }
        else if (Ps4Active)
        {
            var q = new Ps4StoreWindow(settings, () => RadialMenuViewModel.BuildStoreCategory(_currentConfig.Settings));
            q.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
            q.LinkRequested += url => OpenLinkFrom(url, q);
            q.RefreshRequested += RefreshStoreNow;
            window = q;
        }
        else if (XboxOneActive)
        {
            var o = new XboxOneStoreWindow(settings, () => RadialMenuViewModel.BuildStoreCategory(_currentConfig.Settings));
            o.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
            o.LinkRequested += url => OpenLinkFrom(url, o);
            o.RefreshRequested += RefreshStoreNow;
            window = o;
        }
        else if (XboxActive)
        {
            var x = new XboxXStoreWindow(settings, () => RadialMenuViewModel.BuildStoreCategory(_currentConfig.Settings));
            x.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
            x.LinkRequested += url => OpenLinkFrom(url, x);
            x.RefreshRequested += RefreshStoreNow;
            window = x;
        }
        else
        {
            var p = new Ps5StoreWindow(settings, () => RadialMenuViewModel.BuildStoreCategory(_currentConfig.Settings));
            p.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
            p.LinkRequested += url => OpenLinkFrom(url, p);
            p.RefreshRequested += RefreshStoreNow;
            window = p;
        }

        _ps5Store = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_ps5Store, window))
                _ps5Store = null;
            BackToPs5Home();
            BackToXboxHome();
            BackToXboxOneHome();
            BackToPs4Home();
            BackToXbox360Home();
            BackToSwitch2Home();
            BackToSwitchHome();
            BackToPs3Home();
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);
        _ = FetchStoreOnOpenAsync();
    }

    private bool OnWishlist(MenuNode node) =>
        (node.SteamAppIdHint ?? ProtonDbCache.SteamAppIdOf(node)) is { } id && DealCache.ParseWishlist(_currentConfig.Settings.StoreWishlist).Contains(id);

    /// <summary>Adds or removes a game of the typed wishlist (Settings → Store) and fetches the prices again.</summary>
    private async Task TogglePs5WishlistAsync(MenuNode node, Action<bool> setWishlist)
    {
        var id = node.SteamAppIdHint ?? ProtonDbCache.SteamAppIdOf(node);
        if (string.IsNullOrWhiteSpace(id))
        {
            ShowToast("Wishlist", "This game has no Steam id, so it cannot be added.", NotificationKind.Warning);
            return;
        }

        var settings = _currentConfig.Settings;
        var lines = (settings.StoreWishlist ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var ids = DealCache.ParseWishlist(settings.StoreWishlist);
        bool nowOn;
        if (ids.Contains(id))
        {
            lines.RemoveAll(l => !l.StartsWith('#') && DealCache.ParseWishlist(l).Contains(id));
            nowOn = false;
        }
        else
        {
            lines.Add(id);
            nowOn = true;
        }

        settings.StoreWishlist = string.Join("\n", lines);
        try { await _configStore.SaveAsync(_currentConfig); } catch { }
        setWishlist(nowOn);
        ShowToast("Wishlist", nowOn ? $"“{node.Name}” was added to your wishlist." : $"“{node.Name}” was removed from your wishlist.", NotificationKind.Store);
        if (nowOn)
            StartGameDataRefresh(0, force: true);               // its price and cover
    }

    /// <summary>The detail page: what is saved shows at once, the description, offers and similar games arrive from API League.</summary>
    private async Task ShowPs5StoreDetailAsync(MenuNode node)
    {
        WirePs5Sounds();
        if (_ps5Detail is { IsVisible: true })
            return;
        var settings = _currentConfig.Settings;
        Avalonia.Controls.Window window;
        Action<string> showMessage;
        Action<GameDetails> showDetails;
        Action<bool> setSimilarLoading;
        if (Ps3Active)
        {
            var x = new Ps3StoreDetailWindow(settings, node, GameInfoCache.Get(node), OnWishlist(node));
            x.LinkRequested += url => OpenLinkFrom(url, x);
            x.WishlistToggleRequested += n => _ = TogglePs5WishlistAsync(n, x.SetWishlist);
            (window, showMessage, showDetails, setSimilarLoading) = (x, x.ShowMessage, x.ShowDetails, x.SetSimilarLoading);
        }
        else if (Xbox360Active)
        {
            var t = new Xbox360StoreDetailWindow(settings, node, GameInfoCache.Get(node), OnWishlist(node));
            t.LinkRequested += url => OpenLinkFrom(url, t);
            t.WishlistToggleRequested += n => _ = TogglePs5WishlistAsync(n, t.SetWishlist);
            (window, showMessage, showDetails, setSimilarLoading) = (t, t.ShowMessage, t.ShowDetails, t.SetSimilarLoading);
        }
        else if (Switch2Active)
        {
            var t = new Switch2StoreDetailWindow(settings, node, GameInfoCache.Get(node), OnWishlist(node));
            t.LinkRequested += url => OpenLinkFrom(url, t);
            t.WishlistToggleRequested += n => _ = TogglePs5WishlistAsync(n, t.SetWishlist);
            (window, showMessage, showDetails, setSimilarLoading) = (t, t.ShowMessage, t.ShowDetails, t.SetSimilarLoading);
        }
        else if (SwitchActive)
        {
            var t = new SwitchStoreDetailWindow(settings, node, GameInfoCache.Get(node), OnWishlist(node));
            t.LinkRequested += url => OpenLinkFrom(url, t);
            t.WishlistToggleRequested += n => _ = TogglePs5WishlistAsync(n, t.SetWishlist);
            (window, showMessage, showDetails, setSimilarLoading) = (t, t.ShowMessage, t.ShowDetails, t.SetSimilarLoading);
        }
        else if (Ps4Active)
        {
            var q = new Ps4StoreDetailWindow(settings, node, GameInfoCache.Get(node), OnWishlist(node));
            q.LinkRequested += url => OpenLinkFrom(url, q);
            q.WishlistToggleRequested += n => _ = TogglePs5WishlistAsync(n, q.SetWishlist);
            (window, showMessage, showDetails, setSimilarLoading) = (q, q.ShowMessage, q.ShowDetails, q.SetSimilarLoading);
        }
        else if (XboxOneActive)
        {
            var o = new XboxOneStoreDetailWindow(settings, node, GameInfoCache.Get(node), OnWishlist(node));
            o.LinkRequested += url => OpenLinkFrom(url, o);
            o.WishlistToggleRequested += n => _ = TogglePs5WishlistAsync(n, o.SetWishlist);
            (window, showMessage, showDetails, setSimilarLoading) = (o, o.ShowMessage, o.ShowDetails, o.SetSimilarLoading);
        }
        else if (XboxActive)
        {
            var x = new XboxXStoreDetailWindow(settings, node, GameInfoCache.Get(node), OnWishlist(node));
            x.LinkRequested += url => OpenLinkFrom(url, x);
            x.WishlistToggleRequested += n => _ = TogglePs5WishlistAsync(n, x.SetWishlist);
            (window, showMessage, showDetails, setSimilarLoading) = (x, x.ShowMessage, x.ShowDetails, x.SetSimilarLoading);
        }
        else
        {
            var p = new Ps5StoreDetailWindow(settings, node, GameInfoCache.Get(node), OnWishlist(node));
            p.LinkRequested += url => OpenLinkFrom(url, p);
            p.WishlistToggleRequested += n => _ = TogglePs5WishlistAsync(n, p.SetWishlist);
            (window, showMessage, showDetails, setSimilarLoading) = (p, p.ShowMessage, p.ShowDetails, p.SetSimilarLoading);
        }

        _ps5Detail = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_ps5Detail, window))
                _ps5Detail = null;
            if (_ps5Store is { IsVisible: true } store)
                WindowFocusHelper.BringToFront(store);
            else
                BackToPs5Home();
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);

        try
        {
            var apiKey = ApiLeagueKey.Resolve(settings.ApiLeagueApiKey, _platform.GetAppDataDirectory());
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                showMessage("Enter your API League key in Settings → Game library → Game information to read more about this game.");
                return;
            }

            var key = GameInfoCache.KeyFor(node.Name, ProtonDbCache.SteamAppIdOf(node));
            var service = new ApiLeagueService();
            GameDetails? details;
            using (CardLoading.Begin(CardLoading.KeyOf(node) ?? key))
                details = await service.DetailsForAsync(apiKey, node.Name, key);
            if (!window.IsVisible)
                return;                                           // closed while loading
            if (details is null)
            {
                showMessage(service.LastError ?? $"Nothing was found about {node.Name}.");
                return;
            }

            GameDetailsCache.SaveDetails(DataFile("gamedetails.json"));
            showDetails(details);
            setSimilarLoading(true);
            bool refreshed;
            try { refreshed = await EnrichSimilarAsync(details.Similar, settings, 12); }
            finally { setSimilarLoading(false); }
            if (refreshed && window.IsVisible)
                showDetails(details);
        }
        catch (Exception ex)
        {
            if (window.IsVisible)
                showMessage(ex.Message);
        }
    }

    /// <summary>
    /// Every game of the Store lists (and the wishlist) should have a cover. Steam's image server gives most; for the others - Historical low
    /// is often full of old games - the cover comes from SteamGridDB (found by Steam id, else by title) and is saved as {appId}.jpg.
    /// </summary>
    private async Task<bool> FillMissingStoreCoversAsync(AppSettings settings)
    {
        var folder = DealCache.ArtFolder;
        if (string.IsNullOrWhiteSpace(folder))
            return false;
        var ids = DealCache.WishlistIds(settings)
            .Concat(new[] { "popular", "best", "new", "low" }.SelectMany(k => DealCache.List(k)))
            .Distinct().Where(id => DealCache.CoverPath(id) is null).Take(40).ToList();
        if (ids.Count == 0)
            return false;
        var key = SteamGridDbKey.Resolve(settings.SteamGridDbApiKey, _platform.GetAppDataDirectory());
        if (string.IsNullOrWhiteSpace(key))
            return false;

        var client = new SteamGridDbClient();
        var changed = false;
        using (CardLoading.Begin(ids.Select(id => "steam:" + id)))
            foreach (var id in ids)
            {
                try
                {
                    var game = await client.BySteamIdAsync(key, id);
                    if (game is null && DealCache.Get(id)?.Title is { Length: > 0 } title)
                        game = (await client.SearchAsync(key, title)).FirstOrDefault();
                    if (game is null)
                        continue;
                    var asset = (await client.AssetsAsync(key, game.Id, SgdbKind.Cover, 1)).FirstOrDefault();
                    if (asset is null)
                        continue;
                    Directory.CreateDirectory(folder);
                    await File.WriteAllBytesAsync(Path.Combine(folder, id + ".jpg"), await client.DownloadAsync(asset.Url));
                    changed = true;
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UriFormatException)
                {
                    // this one has no cover for now; the next refresh tries again
                }
            }

        return changed;
    }

    // ── controller notifications ─────────────────────────────────────────────

    /// <summary>Every few seconds: tells when a controller connects, disconnects or runs low on battery (a toast in any theme, and an entry in the Notification Center).</summary>
    private void StartControllerStatusWatcher()
    {
        if (_controllerTimer is not null)
            return;
        _controllerTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _controllerTimer.Tick += (_, _) => PollControllerStatus();
        _controllerTimer.Start();
        _rainbowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _rainbowTimer.Tick += (_, _) =>
        {
            if (_lightbars.HasAnimated(_currentConfig.Settings))
                ApplyLightbarsNow();
        };
        _rainbowTimer.Start();
    }

    /// <summary>Sets the light bars of the connected PlayStation controllers from their entries in Settings (each pad its own colour).</summary>
    private void ApplyLightbarsNow()
    {
        try
        {
            var settings = _currentConfig.Settings;
            // a controller seen for the first time gets its entry (name, colour) here too, so its light bar can be chosen at once
            if (_lastPads.Any(p => settings.Controllers.All(c => c.Id != (string.IsNullOrWhiteSpace(p.Id) ? "slot:" + p.Name + ":1" : p.Id))))
                settings.Controllers = ControllerRoster.Merge(settings.Controllers, _lastPads);
            _lightbars.Apply(settings, _gamepad, _lastPads, _clock.Elapsed.TotalSeconds);
        }
        catch
        {
            // a controller that cannot be lit is simply left alone
        }
    }

    private void PollControllerStatus()
    {
        if (_controllerPollBusy || !_currentConfig.Settings.EnableGamepad)
            return;
        _controllerPollBusy = true;
        _ = Task.Run(() =>
        {
            try
            {
                var pads = _gamepad.GetConnectedControllers();
                var events = _controllerStatus.Update(pads);
                Dispatcher.UIThread.Post(() =>
                {
                    _lastPads = pads;
                    foreach (var e in events)
                        ShowToast(e.Title, e.Message, e.Kind);
                    ApplyLightbarsNow();
                });
            }
            catch
            {
                // the controller could not be read this time; the next look tries again
            }
            finally
            {
                _controllerPollBusy = false;
            }
        });
    }
}
