using Avalonia.Controls;

namespace RadialLauncher.App.Services.Browser;

/// <summary>The web view of one tab. The real one wraps WebView2 / WebKitGTK; tests use a fake.</summary>
public interface IWebEngine : IDisposable
{
    /// <summary>The control that shows the page (added to the tab area).</summary>
    Control View { get; }
    string? CurrentUrl { get; }
    bool CanGoBack { get; }
    bool CanGoForward { get; }
    bool IsLoading { get; }
    /// <summary>The state (address, loading, back / forward) changed.</summary>
    event Action? StateChanged;
    /// <summary>A page finished loading.</summary>
    event Action? Loaded;
    /// <summary>The page asked for a new window / tab (target=_blank, window.open): the address.</summary>
    event Action<string>? NewWindowRequested;
    void Navigate(string url);
    bool GoBack();
    bool GoForward();
    void Reload();
    void Stop();
    /// <summary>False where the engine cannot run page scripts safely (the macOS web view of the package crashes the app on every script): zoom, find, print and scrolling by script are then unavailable.</summary>
    bool SupportsScripts { get; }
    /// <summary>The title of the page when the engine can say it without scripts, else null.</summary>
    string? PageTitle { get; }
    /// <summary>Runs a script in the page; the result is the JSON text the page returned (null when it could not run).</summary>
    Task<string?> ScriptAsync(string script);
    void OpenDevTools();
    Task ClearCookiesAsync();
}
