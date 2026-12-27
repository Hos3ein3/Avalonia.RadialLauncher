using Avalonia.Controls;
using RadialLauncher.App.Services.Browser;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Views;

/// <summary>A window around a <see cref="BrowserView"/>: used where a menu window cannot host the browser as a page.</summary>
public sealed class BrowserWindow : Window
{
    public BrowserView View { get; }

    public BrowserWindow(AppSettings settings, Func<bool, IWebEngine> engineFactory, BrowserHistory history, Action<IReadOnlyList<BrowserBookmark>> bookmarksChanged,
        bool isPrivate = false, Action<string>? engineFailed = null)
    {
        View = new BrowserView(settings, engineFactory, history, bookmarksChanged, isPrivate, engineFailed) { IsFullscreen = () => WindowState == WindowState.FullScreen };
        Title = isPrivate ? "RadialLauncher Browser (private)" : "RadialLauncher Browser";
        Width = 1280;
        Height = 800;
        MinWidth = 640;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (settings.BrowserFullscreen)
            WindowState = WindowState.FullScreen;
        Content = View;
        View.TitleChanged += t => Title = t;
        View.CloseRequested += Close;
        View.FullscreenRequested += () => WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
        Closed += (_, _) => View.Shutdown();
    }

    public bool IsPrivate => View.IsPrivate;
    public event Action? AddressBarRequested { add => View.AddressBarRequested += value; remove => View.AddressBarRequested -= value; }
    public event Action? PrivateWindowRequested { add => View.PrivateWindowRequested += value; remove => View.PrivateWindowRequested -= value; }
    public int TabCount => View.TabCount;
    public string? CurrentUrl => View.CurrentUrl;
    public string CurrentTitle => View.CurrentTitle;
    public IReadOnlyList<BrowserBookmark> Bookmarks => View.Bookmarks;
    public double CurrentZoom => View.CurrentZoom;
    public void OpenTab(string? urlOrText, bool select = true) => View.OpenTab(urlOrText, select);
    public void Navigate(string? text) => View.Navigate(text);
    public bool GoBack() => View.GoBack();
    public bool GoForward() => View.GoForward();
    public void StepTab(int delta) => View.StepTab(delta);
    public void CloseCurrentTab() => View.CloseCurrentTab();
    public void ToggleBookmark() => View.ToggleBookmark();
    public void Zoom(double delta) => View.Zoom(delta);
    public void ZoomReset() => View.ZoomReset();
    public void OpenFind() => View.OpenFind();
    public Task FindAsync(bool backwards) => View.FindAsync(backwards);
    public void Scroll(double pixels) => View.Scroll(pixels);
    public bool HandleButton(string button) => View.HandleButton(button);
    public Task ClearBrowsingDataAsync() => View.ClearBrowsingDataAsync();
}
