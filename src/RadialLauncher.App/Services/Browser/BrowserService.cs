using System.Diagnostics;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Services.Browser;

/// <summary>
/// Opens web pages the way the person chose (Settings → Features &amp; System → Browser): in the built-in browser window, in an app-style window of
/// an installed browser, or in the system's default browser. The built-in one falls back to the app window when its web engine cannot start.
/// </summary>
/// <summary>A window that can show the built-in browser as a page over itself (the console and launcher menus), so no second window opens.</summary>
public interface IBrowserHost
{
    bool BrowserVisible { get; }
    void ShowBrowser(BrowserView view);
    void HideBrowser();
}

public sealed class BrowserService
{
    private BrowserView? _hostView;
    private IBrowserHost? _host;

    private readonly Func<AppSettings> _settings;
    private readonly string _appDataDir;
    private readonly Action<string, string> _toast;
    private readonly Action<IReadOnlyList<BrowserBookmark>> _bookmarksChanged;
    private BrowserWindow? _window;
    private BrowserWindow? _privateWindow;

    /// <summary>How a tab gets its web engine; tests replace it with a fake.</summary>
    public Func<bool, IWebEngine> EngineFactory { get; set; } = _ => new AvaloniaWebViewEngine();
    /// <summary>How an installed browser is started in app mode; tests replace it.</summary>
    public Func<BrowserCommand, bool> StartCommand { get; set; } = AppWindowBrowser.Start;
    public Func<string, bool> StartSystem { get; set; } = StartSystemBrowser;
    public event Action? AddressBarRequested;

    private bool _externalLaunched;
    private static readonly string[] ExternalNames = ["msedge", "chrome", "chromium", "brave", "vivaldi", "firefox"];

    /// <summary>True while an app-window browser that this app started is the program in front: the controller then drives it.</summary>
    public bool ExternalActive(string? foregroundProcess) =>
        _externalLaunched && !string.IsNullOrWhiteSpace(foregroundProcess) && ExternalNames.Any(n => foregroundProcess.Contains(n, StringComparison.OrdinalIgnoreCase));

    private static void Chord(ISyntheticInputService input, string key, params string[] modifiers)
    {
        foreach (var m in modifiers) input.KeyEvent(m, true);
        input.SendKeyTap(key);
        foreach (var m in modifiers.Reverse()) input.KeyEvent(m, false);
    }

    /// <summary>
    /// Controller buttons for a browser app window of another program: LB / RB previous / next tab, B back, D-pad up / down scroll and left / right
    /// back / forward, L3 reload, R3 / Start full screen, Back closes the window. A, X, the triggers and the left stick are the mouse (gamepad mouse);
    /// Y is for the on-screen keyboard (the caller opens it). False when the button is not handled here.
    /// </summary>
    public bool HandleExternalButton(string button, ISyntheticInputService input)
    {
        switch (button)
        {
            case "LB": Chord(input, "Tab", "Ctrl", "Shift"); return true;
            case "RB": Chord(input, "Tab", "Ctrl"); return true;
            case "FaceRight": Chord(input, "Left", "Alt"); return true;
            case "DpadUp": input.MouseWheel(3); return true;
            case "DpadDown": input.MouseWheel(-3); return true;
            case "DpadLeft": Chord(input, "Left", "Alt"); return true;
            case "DpadRight": Chord(input, "Right", "Alt"); return true;
            case "L3": input.SendKeyTap("F5"); return true;
            case "R3":
            case "Start": input.SendKeyTap("F11"); return true;
            case "Back": Chord(input, "F4", "Alt"); return true;
            default: return false;
        }
    }

    /// <summary>Gives the menu that is on screen (when it can show a page over itself): the "inside the menu" browser mode always opens there.</summary>
    public Func<IBrowserHost?>? MenuHost { get; set; }

    public string HistoryPath => Path.Combine(_appDataDir, "browser-history.json");

    public BrowserService(Func<AppSettings> settings, string appDataDir, Action<string, string> toast, Action<IReadOnlyList<BrowserBookmark>> bookmarksChanged)
    {
        _settings = settings;
        _appDataDir = appDataDir;
        _toast = toast;
        _bookmarksChanged = bookmarksChanged;
        BrowserHistory.Shared.Load(HistoryPath);
    }

    /// <summary>The browser that has the focus (the controller drives it): the page over a menu, or a browser window; null when none.</summary>
    public BrowserView? ActiveView =>
        _host is { BrowserVisible: true } && _hostView is not null ? _hostView
        : _privateWindow is { IsVisible: true, IsActive: true } ? _privateWindow.View
        : _window is { IsVisible: true, IsActive: true } ? _window.View : null;

    public bool IsOpen => (_host?.BrowserVisible ?? false) || _window is { IsVisible: true } || _privateWindow is { IsVisible: true };

    /// <summary>True when the page should open inside the menu window (the built-in browser is chosen).</summary>
    public static bool WantsEmbedded(AppItemDetails? details, AppSettings settings) =>
        settings.BrowserMode is BrowserMode.Embedded or BrowserMode.InMenu && Wants(details, settings);

    /// <summary>True for items that should go through the chosen browser: "Open in browser" items, and web links without a browser of their own.</summary>
    public static bool Wants(AppItemDetails? details, AppSettings settings)
    {
        if (details is null)
            return false;
        if (details.LaunchType == LaunchType.OpenBrowser)
            return true;
        return details.LaunchType == LaunchType.OpenUrl
               && settings.BrowserOpenLinksInside
               && string.IsNullOrWhiteSpace(details.Arguments)
               && BrowserAddress.IsWebAddress(details.Command);
    }

    private Action? _hostClosed;

    /// <param name="closed">Called when the page of the menu that holds the browser is closed (or at once when the browser could not open there), so what stepped aside can come back.</param>
    public async Task OpenAsync(string? target, IBrowserHost? host = null, Action? closed = null)
    {
        var settings = _settings();
        var url = string.IsNullOrWhiteSpace(target) || target.Trim() == "home" ? settings.BrowserHomeUrl : BrowserAddress.Normalize(target, settings.BrowserSearchUrl);
        switch (settings.BrowserMode)
        {
            case BrowserMode.Embedded:
                if (host is not null && OpenInHost(url, host))
                    break;
                if (!OpenEmbedded(url, privateWindow: false))
                    OpenAppWindow(url, settings);
                break;
            case BrowserMode.InMenu:
                // a page of the menu, never a window of its own; Back / Esc returns to the menu
                if ((host ?? MenuHost?.Invoke()) is { } menu && OpenInHost(url, menu, closed))
                    break;
                closed?.Invoke();                  // it could not open in the menu: nothing is holding the page's place any more
                // no menu on screen to hold it: the window of the built-in browser this time
                if (!OpenEmbedded(url, privateWindow: false))
                    OpenAppWindow(url, settings);
                break;
            case BrowserMode.AppWindow:
                OpenAppWindow(url, settings);
                break;
            default:
                OpenSystem(url);
                break;
        }

        await Task.CompletedTask;
    }

    /// <summary>The browser as a page over the menu window: no second window.</summary>
    private bool OpenInHost(string url, IBrowserHost host, Action? closed = null)
    {
        try
        {
            if (_hostView is not null && _host == host && host.BrowserVisible)
            {
                _hostView.OpenTab(url);
                if (closed is not null)
                    _hostClosed = closed;
                return true;
            }

            _hostClosed = closed;

            var view = new BrowserView(_settings(), EngineFactory, BrowserHistory.Shared, _bookmarksChanged, false, address => FallBackToAppWindow(address))
            {
                EscapeCloses = true,
                IsFullscreen = () => true,
                SingleTab = _settings().BrowserMode == BrowserMode.InMenu
            };
            view.AddressBarRequested += () => AddressBarRequested?.Invoke();
            view.PrivateWindowRequested += () => _ = OpenPrivateAsync();
            view.CloseRequested += () =>
            {
                host.HideBrowser();
                view.Shutdown();
                BrowserHistory.Shared.Save(HistoryPath);
                if (ReferenceEquals(_hostView, view)) { _hostView = null; _host = null; }
                var back = _hostClosed;
                _hostClosed = null;
                back?.Invoke();
            };
            _hostView = view;
            _host = host;
            host.ShowBrowser(view);
            view.OpenTab(url);
            return true;
        }
        catch (Exception ex)
        {
            _toast("Browser", "The built-in browser could not start (" + ex.Message + "). Using an app window instead.");
            return false;
        }
    }

    private bool OpenEmbedded(string url, bool privateWindow)
    {
        try
        {
            var existing = privateWindow ? _privateWindow : _window;
            if (existing is { IsVisible: true })
            {
                existing.OpenTab(url);
                existing.Activate();
                return true;
            }

            var window = new BrowserWindow(_settings(), EngineFactory, BrowserHistory.Shared, _bookmarksChanged, privateWindow, address => FallBackToAppWindow(address));
            window.AddressBarRequested += () => AddressBarRequested?.Invoke();
            window.PrivateWindowRequested += () => _ = OpenPrivateAsync();
            window.Closed += (_, _) =>
            {
                if (!privateWindow)
                    BrowserHistory.Shared.Save(HistoryPath);
            };
            if (privateWindow) _privateWindow = window; else _window = window;
            window.Show();
            window.OpenTab(url);
            window.Activate();
            return true;
        }
        catch (Exception ex)
        {
            _toast("Browser", "The built-in browser could not start (" + ex.Message + "). Using an app window instead.");
            return false;
        }
    }

    public Task OpenPrivateAsync()
    {
        var settings = _settings();
        if (settings.BrowserMode == BrowserMode.InMenu)
            return OpenAsync(settings.BrowserHomeUrl);                    // a private window would leave the menu: a new tab in the menu instead
        if (settings.BrowserMode == BrowserMode.Embedded && OpenEmbedded(settings.BrowserHomeUrl, privateWindow: true))
            return Task.CompletedTask;
        OpenAppWindow(settings.BrowserHomeUrl, settings);
        return Task.CompletedTask;
    }

    private void FallBackToAppWindow(string url)
    {
        var settings = _settings();
        _toast("Browser", "The built-in browser's web engine is not available on this computer (Windows needs WebView2, Linux WebKitGTK). Opening an app window instead.");
        OpenAppWindow(url, settings);
    }

    private void OpenAppWindow(string url, AppSettings settings)
    {
        var command = AppWindowBrowser.Find(AppWindowBrowser.CurrentOs, url, settings.BrowserFullscreen, Path.Combine(_appDataDir, "browser-profile"),
            File.Exists, AppWindowBrowser.OnPathReal, AppWindowBrowser.FlatpakInstalledReal);
        if (command is not null && StartCommand(command))
        {
            _externalLaunched = true;
            return;
        }
        _toast("Browser", "No supported browser (Edge, Chrome, Brave, Chromium, Firefox) was found for an app window. Opening the default browser.");
        OpenSystem(url);
    }

    private void OpenSystem(string url)
    {
        if (!StartSystem(url))
            _toast("Browser", "The web address could not be opened.");
    }

    private static bool StartSystemBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return true;
        }
        catch
        {
            return false;
        }
    }
}
