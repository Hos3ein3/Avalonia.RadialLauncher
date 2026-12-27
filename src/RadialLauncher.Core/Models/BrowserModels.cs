namespace RadialLauncher.Core.Models;

public enum BrowserMode
{
    /// <summary>A real browser inside the app window (WebView2 on Windows, WebKitGTK on Linux).</summary>
    Embedded = 0,
    /// <summary>An app-style window (no tabs / address bar) of an installed Chromium browser or Firefox, with its own profile.</summary>
    AppWindow = 1,
    /// <summary>The system's default browser.</summary>
    System = 2,
    /// <summary>The built-in browser, always as a page inside the menu itself: it never opens a window of its own and never leaves the menu (Back / Esc returns to it).</summary>
    InMenu = 3
}

public sealed record BrowserBookmark(string Title, string Url);
