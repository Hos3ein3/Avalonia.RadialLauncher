using Avalonia.Controls;
using Avalonia.VisualTree;
using AvaloniaWebView;
using WebViewCore.Enums;

namespace RadialLauncher.App.Services.Browser;

/// <summary>The built-in browser engine: the system's own web view (WebView2 on Windows, WebKitGTK on Linux) through WebView.Avalonia.</summary>
public sealed class AvaloniaWebViewEngine : IWebEngine, RadialLauncher.App.Views.IBrowserEngineFailure
{
    private readonly WebView _view;
    private string? _url;
    private bool _loading;
    private bool _created;
    private Uri? _pending;
    private bool _navigated;
    private bool _loadedOnce;

    public AvaloniaWebViewEngine()
    {
        _view = new WebView();
        _view.NavigationStarting += (_, e) =>
        {
            _navigated = true;
            _url = e.Url?.AbsoluteUri ?? _url;
            _loading = true;
            StateChanged?.Invoke();
        };
        _view.NavigationCompleted += (_, _) =>
        {
            _loadedOnce = true;
            _loading = false;
            try { _url = _view.Url?.AbsoluteUri ?? _url; }
            catch { }
            StateChanged?.Invoke();
            Loaded?.Invoke();
        };
        _view.WebViewCreated += (_, e) =>
        {
            if (!e.IsSucceed)
            {
                Failed?.Invoke(string.IsNullOrWhiteSpace(e.Message) ? "the web engine is missing" : e.Message);
                return;
            }

            _created = true;
            ApplyPending();                    // the page asked for before the engine existed is loaded now
        };
        // an engine whose "created" signal was missed still gets the page: once the view is on screen the address is applied (and once more shortly after)
        _view.AttachedToVisualTree += (_, _) =>
        {
            Avalonia.Threading.DispatcherTimer.RunOnce(ApplyPending, TimeSpan.FromMilliseconds(400));
            Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (!_navigated && _pending is null && _url is not null) ApplyUrl(_url); }, TimeSpan.FromMilliseconds(2500));
        };
        _view.WebViewNewWindowRequested += (_, e) =>
        {
            if (e.Url is null)
                return;
            var address = e.Url.AbsoluteUri;
            // The web view also reports the page we ourselves asked for (and redirects of it) as a "new window": those load right here. Cancelling them
            // was why pages did not load. Only a link that really wants another window, from a page that has loaded, becomes a new tab.
            var thisPage = !_loadedOnce || string.Equals(address.TrimEnd('/'), (_url ?? string.Empty).TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
            if (thisPage)
            {
                e.UrlLoadingStrategy = UrlRequestStrategy.OpenInWebView;
                return;
            }

            e.UrlLoadingStrategy = UrlRequestStrategy.CancelLoad;
            NewWindowRequested?.Invoke(address);
        };
    }

    public Control View => _view;
    // The web view of the platform (WebKitGTK on Linux) does not exist until the control is on screen and its "created" signal came; before that, and
    // when it failed to start, its members can throw (a NullReferenceException inside the package). The browser's chrome asks these on every change, so
    // none of them may throw: an engine that is not ready simply says "no" / does nothing.
    public string? CurrentUrl
    {
        get
        {
            try { return _url ?? _view.Url?.AbsoluteUri; }
            catch { return _url; }
        }
    }

    public bool CanGoBack
    {
        get
        {
            try { return _view.IsCanGoBack; }
            catch { return false; }
        }
    }

    public bool CanGoForward
    {
        get
        {
            try { return _view.IsCanGoForward; }
            catch { return false; }
        }
    }
    public bool IsLoading => _loading;
    public event Action? StateChanged;
    public event Action? Loaded;
    public event Action<string>? NewWindowRequested;
    public event Action<string>? Failed;

    public void Navigate(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return;
        _url = uri.AbsoluteUri;
        _navigated = false;
        if (_created || _view.IsAttachedToVisualTree())
            ApplyUrl(uri.AbsoluteUri);
        else
            _pending = uri;                    // the web view does not exist until it is on screen
    }

    private void ApplyPending()
    {
        if (_pending is { } p)
        {
            _pending = null;
            ApplyUrl(p.AbsoluteUri);
        }
    }

    private void ApplyUrl(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            try { _view.Url = uri; }
            catch { }
        }
    }

    public bool GoBack()
    {
        try { return _view.GoBack(); }
        catch { return false; }
    }

    public bool GoForward()
    {
        try { return _view.GoForward(); }
        catch { return false; }
    }

    public void Reload()
    {
        try { _view.Reload(); }
        catch { }
    }

    public void Stop()
    {
        try { _view.Stop(); }
        catch { }
    }

    /// <summary>
    /// Wraps a script so it always returns a value (an empty string instead of undefined / null) and never throws. The macOS web view
    /// package reads the script's result without checking it for null in a native callback, so a script that returned nothing
    /// (window.print(), scrollBy ...) crashed the whole app with a NullReferenceException that no try / catch of ours could catch.
    /// </summary>
    public static string SafeScript(string script) => "(function(){ try { var r = (" + script + "); return (r === undefined || r === null) ? '' : r; } catch (e) { return ''; } })()";

    // The macOS web view of the package runs every script through an injected Blazor helper that returns nothing and then dereferences that
    // result in a native callback: every ExecuteScriptAsync there crashes the whole app (NullReferenceException that no catch can stop).
    public bool SupportsScripts => !OperatingSystem.IsMacOS();

    public string? PageTitle
    {
        get
        {
            try
            {
                // macOS: WKWebView.Title, found by reflection through the package's platform view
                var core = _view.PlatformWebView?.PlatformViewContext;
                var web = core?.GetType().GetProperty("WebView")?.GetValue(core);
                return web?.GetType().GetProperty("Title")?.GetValue(web) as string;
            }
            catch
            {
                return null;
            }
        }
    }

    public async Task<string?> ScriptAsync(string script)
    {
        if (!SupportsScripts)
            return null;
        try { return await _view.ExecuteScriptAsync(SafeScript(script)); }
        catch { return null; }
    }

    public void OpenDevTools()
    {
        try { _view.OpenDevToolsWindow(); }
        catch { }
    }

    public async Task ClearCookiesAsync()
    {
        try { await _view.ClearCookies(); }
        catch { }
    }

    public void Dispose()
    {
        try { _view.Stop(); } catch { }
    }
}
