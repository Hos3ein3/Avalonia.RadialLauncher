using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using RadialLauncher.App.Services.Browser;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.GameArt;
using Xunit;

namespace RadialLauncher.Tests;

internal sealed class FakeEngine : IWebEngine, IBrowserEngineFailure
{
    public Control View { get; } = new Border { Width = 100, Height = 100 };
    public string? CurrentUrl { get; private set; }
    public bool CanGoBack => Back.Count > 0;
    public bool CanGoForward => Forward.Count > 0;
    public bool IsLoading { get; set; }
    public List<string> Back = new(), Forward = new(), Scripts = new();
    public string Title = "Fake page";
    public bool Disposed, Cleared, DevTools;
    public bool SupportsScripts { get; set; } = true;
    public string? PageTitle => null;
    public event Action? StateChanged;
    public event Action? Loaded;
    public event Action<string>? NewWindowRequested;
    public event Action<string>? Failed;

    public void Navigate(string url)
    {
        if (CurrentUrl is not null) Back.Add(CurrentUrl);
        Forward.Clear();
        CurrentUrl = url;
        StateChanged?.Invoke();
        Loaded?.Invoke();
    }

    public bool GoBack() { if (Back.Count == 0) return false; Forward.Add(CurrentUrl!); CurrentUrl = Back[^1]; Back.RemoveAt(Back.Count - 1); StateChanged?.Invoke(); Loaded?.Invoke(); return true; }
    public bool GoForward() { if (Forward.Count == 0) return false; Back.Add(CurrentUrl!); CurrentUrl = Forward[^1]; Forward.RemoveAt(Forward.Count - 1); StateChanged?.Invoke(); Loaded?.Invoke(); return true; }
    public void Reload() { Scripts.Add("reload"); }
    public void Stop() { IsLoading = false; Scripts.Add("stop"); }
    public Task<string?> ScriptAsync(string script)
    {
        Scripts.Add(script);
        return Task.FromResult<string?>(script == "document.title" ? System.Text.Json.JsonSerializer.Serialize(Title) : script == "location.href" ? System.Text.Json.JsonSerializer.Serialize(CurrentUrl) : null);
    }

    public void OpenDevTools() => DevTools = true;
    public Task ClearCookiesAsync() { Cleared = true; return Task.CompletedTask; }
    public void Dispose() => Disposed = true;
    public void RaiseNewWindow(string url) => NewWindowRequested?.Invoke(url);
    public void RaiseFailed(string message) => Failed?.Invoke(message);
}

public class BrowserAddressTests
{
    [Theory]
    [InlineData("youtube.com", "https://youtube.com")]
    [InlineData("https://example.org/a?b=1", "https://example.org/a?b=1")]
    [InlineData("localhost:8080/x", "https://localhost:8080/x")]
    [InlineData("cats and dogs", "https://duckduckgo.com/?q=cats%20and%20dogs")]
    [InlineData("hades", "https://duckduckgo.com/?q=hades")]
    [InlineData("", "about:blank")]
    [InlineData("about:blank", "about:blank")]
    public void WhatIsTypedBecomesAnAddressOrASearch(string typed, string expected) =>
        Assert.Equal(expected, BrowserAddress.Normalize(typed, "https://duckduckgo.com/?q={0}"));

    [Fact]
    public void OnlyWebAddressesBelongToTheBrowser()
    {
        Assert.True(BrowserAddress.IsWebAddress("https://gg.deals/game/x/"));
        Assert.False(BrowserAddress.IsWebAddress("steam://rungameid/620"));
        Assert.False(BrowserAddress.IsWebAddress("heroic://launch/a/b"));
        Assert.Equal("gg.deals", BrowserAddress.DisplayHost("https://www.gg.deals/x"));
    }

    [Fact]
    public void HistoryKeepsPagesWithoutRepeatingTheSameOne()
    {
        var h = new BrowserHistory { Capacity = 3 };
        h.Add("A", "https://a.test/");
        h.Add("A again", "https://a.test/");
        h.Add("B", "https://b.test/");
        h.Add("steam", "steam://x");                         // not a web page
        h.Add("C", "https://c.test/");
        h.Add("D", "https://d.test/");
        Assert.Equal(new[] { "D", "C", "B" }, h.Recent().Select(i => i.Title));          // newest first, capacity 3
        Assert.Equal("C", Assert.Single(h.Search("c.test")).Title);
        var file = Path.Combine(Path.GetTempPath(), "bh-" + Guid.NewGuid().ToString("N") + ".json");
        h.Save(file);
        var again = new BrowserHistory();
        again.Load(file);
        Assert.Equal(3, again.Count);
        File.Delete(file);
    }
}

public class AppWindowBrowserTests
{
    private static BrowserCommand? Find(AppWindowBrowser.Os os, Func<string, bool> exists, Func<string, string?> onPath, Func<string, bool>? flatpak = null, bool fullscreen = true) =>
        AppWindowBrowser.Find(os, "https://gg.deals/", fullscreen, "/profile", exists, onPath, flatpak ?? (_ => false), _ => null);

    [Fact]
    public void ChromiumOpensTheAddressAsAnAppWithItsOwnProfile()
    {
        var cmd = Find(AppWindowBrowser.Os.Linux, _ => false, n => n == "chromium" ? "/usr/bin/chromium" : null)!;
        Assert.Equal("Chromium", cmd.Name);
        Assert.Equal("/usr/bin/chromium", cmd.FileName);
        Assert.Contains("--app=https://gg.deals/", cmd.Arguments);
        Assert.Contains("--user-data-dir=/profile", cmd.Arguments);
        Assert.Contains("--start-fullscreen", cmd.Arguments);
        Assert.DoesNotContain("--start-fullscreen", Find(AppWindowBrowser.Os.Linux, _ => false, n => n == "chromium" ? "/usr/bin/chromium" : null, fullscreen: false)!.Arguments);
    }

    [Fact]
    public void AFlatpakBrowserIsStartedThroughFlatpakWithoutAProfileFolder()
    {
        var cmd = Find(AppWindowBrowser.Os.Linux, _ => false, n => n == "flatpak" ? "/usr/bin/flatpak" : null, id => id == "com.brave.Browser")!;
        Assert.Equal("/usr/bin/flatpak", cmd.FileName);
        Assert.Equal(new[] { "run", "com.brave.Browser" }, cmd.Arguments.Take(2));
        Assert.DoesNotContain(cmd.Arguments, a => a.StartsWith("--user-data-dir"));
    }

    [Fact]
    public void WindowsPrefersEdgeAndFirefoxIsTheFallbackWithKiosk()
    {
        Assert.Equal("Microsoft Edge", Find(AppWindowBrowser.Os.Windows, p => p.EndsWith("msedge.exe"), _ => null)!.Name);
        var firefox = Find(AppWindowBrowser.Os.Linux, _ => false, n => n == "firefox" ? "/usr/bin/firefox" : null)!;
        Assert.Equal(new[] { "--kiosk", "https://gg.deals/" }, firefox.Arguments);
        Assert.Null(Find(AppWindowBrowser.Os.Linux, _ => false, _ => null));
    }

    [Fact]
    public void OnlyWebLinksWithoutABrowserOfTheirOwnGoThroughTheChosenBrowser()
    {
        var s = new AppSettings { BrowserOpenLinksInside = true };
        Assert.True(BrowserService.Wants(new AppItemDetails { LaunchType = LaunchType.OpenBrowser, Command = "home" }, s));
        Assert.True(BrowserService.Wants(new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "https://gg.deals/" }, s));
        Assert.False(BrowserService.Wants(new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "steam://rungameid/620" }, s));
        Assert.False(BrowserService.Wants(new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "https://x.test", Arguments = "firefox" }, s));
        s.BrowserOpenLinksInside = false;
        Assert.False(BrowserService.Wants(new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "https://gg.deals/" }, s));
        Assert.True(BrowserService.Wants(new AppItemDetails { LaunchType = LaunchType.OpenBrowser, Command = "https://a.test" }, s));
    }
}

[Collection("StaticCaches")]
public class BrowserServiceAndWindowTests
{
    private static (BrowserService Service, List<FakeEngine> Engines, List<string> Started, List<string> Toasts, AppSettings Settings) Make(BrowserMode mode)
    {
        var settings = new AppSettings { BrowserMode = mode, BrowserFullscreen = false };
        var engines = new List<FakeEngine>();
        var started = new List<string>();
        var toasts = new List<string>();
        var service = new BrowserService(() => settings, Path.GetTempPath(), (t, m) => toasts.Add(m), _ => { })
        {
            EngineFactory = _ => { var e = new FakeEngine(); engines.Add(e); return e; },
            StartCommand = c => { started.Add("app:" + c.Arguments.FirstOrDefault(a => a.StartsWith("--app=") || a.StartsWith("http"))); return true; },
            StartSystem = u => { started.Add("system:" + u); return true; }
        };
        return (service, engines, started, toasts, settings);
    }

    [AvaloniaFact]
    public async Task TheChosenModeDecidesWhereAPageOpens()
    {
        var (system, _, startedSystem, _, _) = Make(BrowserMode.System);
        await system.OpenAsync("https://gg.deals/");
        Assert.Equal(new[] { "system:https://gg.deals/" }, startedSystem);

        var (embedded, engines, startedEmbedded, _, _) = Make(BrowserMode.Embedded);
        await embedded.OpenAsync("https://gg.deals/");
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(startedEmbedded);
        Assert.Single(engines);
        Assert.Equal("https://gg.deals/", engines[0].CurrentUrl);
        await embedded.OpenAsync("steam deck");                        // a second page = a second tab of the same window
        Assert.Equal(2, engines.Count);
        Assert.StartsWith("https://duckduckgo.com/?q=steam%20deck", engines[1].CurrentUrl);
        Assert.True(embedded.IsOpen);
    }

    private sealed class FakeHost : RadialLauncher.App.Services.Browser.IBrowserHost
    {
        public bool BrowserVisible { get; private set; }
        public int Shown { get; private set; }
        public void ShowBrowser(RadialLauncher.App.Views.BrowserView view) { BrowserVisible = true; Shown++; }
        public void HideBrowser() => BrowserVisible = false;
    }

    [AvaloniaFact]
    public async Task InsideTheMenuAlwaysOpensAsAPageOfTheMenuOnScreenNeverAWindow()
    {
        var (service, engines, started, _, _) = Make(BrowserMode.InMenu);
        var menu = new FakeHost();
        service.MenuHost = () => menu;
        await service.OpenAsync("https://gg.deals/");                  // no host given (opened from a launch, a link ...): the menu on screen holds it
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, menu.Shown);
        Assert.True(menu.BrowserVisible);
        Assert.Single(engines);
        Assert.Empty(started);                                         // no app window, no system browser
        await service.OpenAsync("https://example.test/");              // a second page: loads in the same page, the menu shows no tabs
        Assert.Equal(1, menu.Shown);
        Assert.Single(engines);
        Assert.True(BrowserService.WantsEmbedded(new AppItemDetails { LaunchType = LaunchType.OpenBrowser, Command = "https://gg.deals/" }, new AppSettings { BrowserMode = BrowserMode.InMenu }));
    }

    [AvaloniaFact]
    public async Task AnEngineThatCannotStartFallsBackToAnAppWindow()
    {
        var (service, engines, started, toasts, _) = Make(BrowserMode.Embedded);
        await service.OpenAsync("https://gg.deals/");
        Dispatcher.UIThread.RunJobs();
        engines[0].RaiseFailed("WebView2 runtime not found");
        Dispatcher.UIThread.RunJobs();
        Assert.Single(started);                                        // an app window (or, with no browser installed, the system browser)
        Assert.Contains("gg.deals", started[0]);
        Assert.Contains(toasts, t => t.Contains("web engine"));
    }

    private static (BrowserWindow Window, List<FakeEngine> Engines, List<IReadOnlyList<BrowserBookmark>> Saved, BrowserHistory History) Open(bool isPrivate = false)
    {
        var settings = new AppSettings { BrowserFullscreen = false };
        var engines = new List<FakeEngine>();
        var saved = new List<IReadOnlyList<BrowserBookmark>>();
        var history = new BrowserHistory();
        var w = new BrowserWindow(settings, _ => { var e = new FakeEngine(); engines.Add(e); return e; }, history, saved.Add, isPrivate);
        w.Show();
        w.OpenTab("https://start.test/");
        Dispatcher.UIThread.RunJobs();
        return (w, engines, saved, history);
    }

    private static async Task Idle() { for (var i = 0; i < 4; i++) { await Task.Delay(15); Dispatcher.UIThread.RunJobs(); } }

    [AvaloniaFact]
    public async Task TabsAddressBarAndHistoryWorkLikeABrowser()
    {
        var (w, engines, _, history) = Open();
        await Idle();
        Assert.Equal("Fake page", w.CurrentTitle);
        Assert.Equal(1, history.Count);

        w.KeyPress(Key.T, RawInputModifiers.Control, PhysicalKey.T, null);                  // Ctrl+T
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, w.TabCount);
        w.Navigate("cats and dogs");
        await Idle();
        Assert.StartsWith("https://duckduckgo.com/?q=cats%20and%20dogs", engines[1].CurrentUrl);

        w.StepTab(-1);
        Assert.Equal("https://start.test/", w.CurrentUrl);
        Assert.True(engines[0].View.IsVisible && !engines[1].View.IsVisible);

        engines[0].RaiseNewWindow("https://popup.test/");                                   // target=_blank opens a new tab
        await Idle();
        Assert.Equal(3, w.TabCount);

        w.KeyPress(Key.W, RawInputModifiers.Control, PhysicalKey.W, null);                  // Ctrl+W
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, w.TabCount);
        Assert.True(engines[2].Disposed);
        w.Close();
    }

    [AvaloniaFact]
    public async Task BookmarksZoomFindAndPrintUseThePage()
    {
        var (w, engines, saved, _) = Open();
        await Idle();
        w.ToggleBookmark();
        Assert.Contains(w.Bookmarks, b => b.Url == "https://start.test/" && b.Title == "Fake page");
        Assert.Single(saved);
        w.ToggleBookmark();
        Assert.DoesNotContain(w.Bookmarks, b => b.Url == "https://start.test/");

        w.Zoom(+0.25);
        Assert.Equal(1.25, w.CurrentZoom);
        Assert.Contains(engines[0].Scripts, s => s.Contains("style.zoom = '1.25'"));
        w.ZoomReset();
        Assert.Equal(1.0, w.CurrentZoom);

        w.OpenFind();
        await w.FindAsync(false);                                                            // nothing typed: nothing runs
        Assert.DoesNotContain(engines[0].Scripts, s => s.StartsWith("window.find"));

        w.KeyPress(Key.P, RawInputModifiers.Control, PhysicalKey.P, null);                  // Ctrl+P
        await Idle();
        Assert.Contains("window.print()", engines[0].Scripts);
        w.KeyPress(Key.F12, RawInputModifiers.None, PhysicalKey.F12, null);
        Assert.True(engines[0].DevTools);
        w.Close();
    }

    [AvaloniaFact]
    public async Task TheControllerSwitchesTabsGoesBackAndScrolls()
    {
        var (w, engines, _, _) = Open();
        await Idle();
        w.Navigate("second.test");
        await Idle();
        Assert.True(w.HandleButton("FaceRight"));                      // B = back
        Assert.Equal("https://start.test/", w.CurrentUrl);
        Assert.True(w.HandleButton("FaceLeft"));                       // X = new tab
        Assert.Equal(2, w.TabCount);
        Assert.True(w.HandleButton("LB"));
        Assert.Equal("https://start.test/", w.CurrentUrl);
        Assert.True(w.HandleButton("RB"));
        Assert.True(w.HandleButton("DpadDown"));
        await Idle();
        Assert.Contains(engines[1].Scripts, s => s.StartsWith("window.scrollBy") && s.Contains("320"));
        var asked = false;
        w.AddressBarRequested += () => asked = true;
        Assert.True(w.HandleButton("FaceTop"));                        // Y = type an address (on-screen keyboard)
        Assert.True(asked);
        Assert.False(w.HandleButton("FaceBottom"));                    // A is the mouse click, handled elsewhere
        Assert.True(w.HandleButton("FaceRight"));                      // nothing to go back to in tab 2 -> closes it
        Assert.Equal(1, w.TabCount);
        w.Close();
    }

    [AvaloniaFact]
    public async Task AnEngineWithoutScriptsIsNeverAskedToRunOne()
    {
        var settings = new AppSettings { BrowserFullscreen = false };
        var engines = new List<FakeEngine>();
        var w = new BrowserWindow(settings, _ => { var e = new FakeEngine { SupportsScripts = false }; engines.Add(e); return e; }, new BrowserHistory(), _ => { });
        w.Show();
        w.OpenTab("https://start.test/");
        for (var i = 0; i < 4; i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
        w.Zoom(+0.1);
        w.OpenFind();
        w.Scroll(300);
        w.KeyPress(Key.P, RawInputModifiers.Control, PhysicalKey.P, null);
        await Task.Delay(30);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(engines[0].Scripts);                      // (the macOS web view crashes the app on any script)
        Assert.Equal(1.0, w.CurrentZoom);
        Assert.False(w.HandleButton("DpadDown"));              // left to the gamepad mouse, which sends arrow keys
        Assert.Equal("start.test", w.CurrentTitle);            // the title falls back to the host name
        w.Close();
    }

    [AvaloniaFact]
    public async Task PrivateWindowsKeepNoHistoryAndClearCookiesWhenClosed()
    {
        var (w, engines, _, history) = Open(isPrivate: true);
        await Idle();
        Assert.Equal(0, history.Count);
        Assert.Contains("private", w.Title, StringComparison.OrdinalIgnoreCase);
        w.Close();
        await Idle();
        Assert.True(engines[0].Cleared);
    }

    [Fact]
    public void BrowserSettingsAreCopiedAndTheCategoryListsHomeBookmarksAndHistory()
    {
        var s = new AppSettings { BrowserMode = BrowserMode.AppWindow, BrowserHomeUrl = "https://home.test/", ShowBrowserMenu = true };
        s.BrowserBookmarks = [new("Site", "https://site.test/")];
        var copy = s.Clone();
        Assert.Equal(BrowserMode.AppWindow, copy.BrowserMode);
        Assert.Equal("Site", copy.BrowserBookmarks[0].Title);
        BrowserHistory.Shared.Clear();
        BrowserHistory.Shared.Add("Seen", "https://seen.test/");
        var category = RadialMenuViewModel.BuildBrowserCategory(s);
        Assert.Equal(new[] { "Home page", "Bookmarks", "History" }, category.Children.Select(c => c.Name));
        Assert.Equal(LaunchType.OpenBrowser, category.Children[0].AppDetails!.LaunchType);
        Assert.Equal("https://site.test/", category.Children[1].Children[0].AppDetails!.Command);
        BrowserHistory.Shared.Clear();
        Assert.NotNull(SystemCategoryCatalog.All.FirstOrDefault(e => e.Key == "browser"));
    }

    [Fact]
    public void TheStoreListsLiveInsideTheStoreCategoryNotAsMenusOfTheirOwn()
    {
        DealCache.Clear();
        DealCache.Set(new DealInfo { AppId = "620", Title = "Portal 2", Url = "https://gg.deals/game/portal-2/", CurrentRetail = 1.99m, PricesUtc = DateTime.UtcNow });
        DealCache.SetList("popular", ["620"]);
        var settings = new AppSettings { ShowStore = true, StoreWishlist = "620", StoreIncludeSteamWishlist = false };
        var config = new MenuConfig { Settings = settings };
        config.Root.Children.Add(SystemCategoryCatalog.CreatePlaceholder(SystemCategoryCatalog.All.First(e => e.Key == "store")));
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var top = vm.CurrentItems.Select(c => c.Name).ToList();
        Assert.Contains("Store", top);
        Assert.DoesNotContain("Your wishlist", top);
        Assert.DoesNotContain("Most popular", top);
        var store = vm.CurrentItems.First(c => c.Name == "Store");
        Assert.Contains(store.Children, c => c.Name == "Your wishlist");
        Assert.Contains(store.Children, c => c.Name == "Most popular");
        DealCache.Clear();
    }
}

public class BrowserShotTests
{
    [AvaloniaFact]
    public async Task BrowserShot()
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        var settings = new AppSettings { BrowserFullscreen = false };
        var w = new BrowserWindow(settings, _ => new FakeEngine(), new BrowserHistory(), _ => { });
        w.Show();
        w.Width = 1280; w.Height = 600;
        w.OpenTab("https://gg.deals/");
        w.OpenTab("https://store.steampowered.com/");
        w.OpenTab("https://www.wikipedia.org/");
        for (var i = 0; i < 6; i++) { await Task.Delay(30); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, "browser.png"));
        w.Close();
    }
}

public class ExternalBrowserAndStoreSitesTests
{
    private sealed class RecordingInput : RadialLauncher.Core.Interfaces.ISyntheticInputService
    {
        public List<string> Log = new();
        public void MoveMouseRelative(int dx, int dy) { }
        public void MouseButton(bool isRightButton, bool isDown) { }
        public void MouseWheel(int delta) => Log.Add("wheel:" + delta);
        public void SendKeyTap(string keyName) => Log.Add("tap:" + keyName);
        public void SendText(string text) => Log.Add("text:" + text);
        public void KeyEvent(string keyName, bool isDown) => Log.Add((isDown ? "down:" : "up:") + keyName);
        public void MouseButtonEx(int button, bool isDown) { }
    }

    [Fact]
    public async Task AnAppWindowBrowserThatWeStartedIsDrivenByTheController()
    {
        var settings = new AppSettings { BrowserMode = BrowserMode.AppWindow };
        var service = new BrowserService(() => settings, Path.GetTempPath(), (_, _) => { }, _ => { })
        {
            StartCommand = _ => true,
            StartSystem = _ => true
        };
        Assert.False(service.ExternalActive("msedge"));              // nothing was started yet
        await service.OpenAsync("https://gg.deals/");
        // with no supported browser installed the page goes to the system browser, which the controller cannot drive: only a started app window counts
        var input = new RecordingInput();
        if (service.ExternalActive("msedge"))
        {
            Assert.False(service.ExternalActive("notepad"));
            Assert.True(service.HandleExternalButton("LB", input));
            Assert.Equal(new[] { "down:Ctrl", "down:Shift", "tap:Tab", "up:Shift", "up:Ctrl" }, input.Log);
        }

        input.Log.Clear();
        Assert.True(service.HandleExternalButton("FaceRight", input));
        Assert.Equal(new[] { "down:Alt", "tap:Left", "up:Alt" }, input.Log);
        input.Log.Clear();
        Assert.True(service.HandleExternalButton("DpadDown", input));
        Assert.Equal(new[] { "wheel:-3" }, input.Log);
        Assert.False(service.HandleExternalButton("FaceBottom", input));          // A is the mouse click
    }

    [Fact]
    public void EveryShopTrackerAndInfoSiteIsInTheStoreAsAnIconInItsGroup()
    {
        Assert.Contains(StoreSites.All, s => s.Name == "Steam" && s.Group == StoreSites.Stores);
        Assert.Contains(StoreSites.All, s => s.Name.StartsWith("Epic Games") && s.Group == StoreSites.Stores);
        Assert.Contains(StoreSites.All, s => s.Name == "GOG");
        Assert.Contains(StoreSites.All, s => s.Name == "Ubisoft Store");
        Assert.Contains(StoreSites.All, s => s.Name == "EA");
        Assert.Contains(StoreSites.All, s => s.Name == "IsThereAnyDeal" && s.Group == StoreSites.Deals);
        Assert.Contains(StoreSites.All, s => s.Name == "ProtonDB" && s.Group == StoreSites.Info);
        Assert.All(StoreSites.All, s => Assert.True(BrowserAddress.IsWebAddress(s.Url), s.Name));
        Assert.Equal(StoreSites.All.Count, StoreSites.All.Select(s => s.Url).Distinct().Count());

        var folder = Directory.CreateTempSubdirectory().FullName;
        StoreSites.IconFolder = folder;
        File.WriteAllBytes(Path.Combine(folder, "store.steampowered.com.png"), new byte[100]);
        var sites = RadialMenuViewModel.BuildStoreSites();
        Assert.Equal(new[] { "Game stores", "Deals and price trackers", "Game information" }, sites.Children.Select(c => c.Name));
        var steam = sites.Children[0].Children.First(c => c.Name == "Steam");
        Assert.Equal(Path.Combine(folder, "store.steampowered.com.png"), steam.IconPath);        // the site's own icon once fetched
        Assert.Equal("builtin:store", sites.Children[0].Children.First(c => c.Name == "GOG").IconPath);   // until then the group's icon
        Assert.Equal(LaunchType.OpenBrowser, steam.AppDetails!.LaunchType);
        StoreSites.IconFolder = null;

        var store = RadialMenuViewModel.BuildStoreCategory(new AppSettings { ShowStore = true, StoreShowSites = true });
        Assert.Contains(store.Children, c => c.Name == "Stores and sites");
        Assert.DoesNotContain(RadialMenuViewModel.BuildStoreCategory(new AppSettings { ShowStore = true, StoreShowSites = false }).Children, c => c.Name == "Stores and sites");
    }

    [Fact]
    public void ASiteIconIsFoundInThePagesLinksOrByTheCommonNames()
    {
        var html = "<html><head><link rel=\"icon\" href=\"/small.png\" sizes=\"16x16\"><link rel=\"apple-touch-icon\" href=\"/touch.png\" sizes=\"180x180\"><link rel=\"icon\" href=\"/f.ico\"><link rel='shortcut icon' href='https://cdn.x.test/s.svg'></head></html>";
        var links = SiteIconService.IconLinks(html, new Uri("https://shop.test/"));
        Assert.Equal("https://shop.test/touch.png", links[0]);                       // the apple-touch-icon is preferred
        Assert.Equal("https://shop.test/small.png", links[1]);
        Assert.DoesNotContain(links, l => l.EndsWith(".ico") || l.EndsWith(".svg"));   // not shown by the image control
        Assert.Contains("https://shop.test/apple-touch-icon.png", links);               // common file names are tried last
    }

    [Fact]
    public void EveryHttpRequestComesFromTheClientFactory()
    {
        // no source file builds its own HttpClient any more (the factory class itself excepted)
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src"));
        var offenders = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
            .Where(f => !f.EndsWith("HttpFactory.cs"))
            .Where(f => File.ReadAllText(f).Contains("new HttpClient"))
            .ToList();
        Assert.Empty(offenders);
    }
}

public class BrowserInsideTheMenuTests
{
    private static (ConsoleMenuWindow Window, BrowserService Service, List<FakeEngine> Engines, AppSettings Settings) Open(BrowserMode mode = BrowserMode.Embedded)
    {
        var settings = new AppSettings { MenuStyle = MenuStyleMode.PlayStation5, BrowserMode = mode, BrowserFullscreen = false };
        var config = new MenuConfig { Settings = settings };
        config.Root.Children.Add(new MenuNode { Name = "Sites", Type = MenuNodeType.Category, Children = { new MenuNode { Name = "Steam", Type = MenuNodeType.App, AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenBrowser, Command = "https://store.steampowered.com/" } } } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var window = new ConsoleMenuWindow(vm, MenuStyleMode.PlayStation5) { Width = 1400, Height = 800 };
        window.PrepareAndShow();
        var engines = new List<FakeEngine>();
        var service = new BrowserService(() => settings, Path.GetTempPath(), (_, _) => { }, _ => { })
        {
            EngineFactory = _ => { var e = new FakeEngine(); engines.Add(e); return e; },
            StartCommand = _ => true,
            StartSystem = _ => true
        };
        window.BrowserRequested += url => _ = service.OpenAsync(url, window);
        for (var i = 0; i < 3; i++) { System.Threading.Thread.Sleep(30); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
        return (window, service, engines, settings);
    }

    private static void Press(Window w, Key k, PhysicalKey p) { w.KeyPress(k, RawInputModifiers.None, p, null); Dispatcher.UIThread.RunJobs(); }

    [AvaloniaFact]
    public async Task InsideTheMenuTheBrowserIsAPanelUnderTheTopRowNotACoverOverTheWholeScreen()
    {
        var (w, service, engines, settings) = Open(BrowserMode.InMenu);
        await service.OpenAsync("https://store.steampowered.com/", w);
        for (var i = 0; i < 4; i++) { await Task.Delay(30); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.True(w.BrowserVisible);
        var view = service.ActiveView;
        Assert.NotNull(view);
        var at = Avalonia.VisualExtensions.TranslatePoint(view!, new Avalonia.Point(0, 0), w);
        Assert.True(at is { X: > 20, Y: > 20 }, "the browser starts at " + at);                        // a card in the centre, not a cover
        Assert.True(view.Bounds.Width < w.Bounds.Width - 40 && view.Bounds.Height < w.Bounds.Height - 40);
        service.OpenAsync("https://store.steampowered.com/a", w).GetAwaiter().GetResult();
        Assert.Equal(1, view.TabCount);                                                              // no tabs inside the menu: links open in the same page
        Assert.Single(engines);
        w.Close();
    }

    [AvaloniaFact]
    public async Task ChoosingASiteOpensTheBrowserAsAPageOverTheMenuNotAnotherWindow()
    {
        var (w, service, engines, _) = Open();
        var windowsBefore = Avalonia.Application.Current is { } ? 1 : 1;
        Press(w, Key.Down, PhysicalKey.ArrowDown);                      // into the cards of the first folder
        Press(w, Key.Enter, PhysicalKey.Enter);                         // the Steam card
        for (var i = 0; i < 4; i++) { await Task.Delay(30); Dispatcher.UIThread.RunJobs(); }
        Assert.True(w.BrowserVisible);
        Assert.Single(engines);
        Assert.Equal("https://store.steampowered.com/", engines[0].CurrentUrl);
        Assert.NotNull(service.ActiveView);                             // the controller drives it
        Assert.True(service.IsOpen);
        Assert.True(w.IsVisible);                                       // the menu stays under it

        Assert.True(service.ActiveView!.HandleButton("FaceLeft"));      // X = another tab, inside the same page
        Assert.Equal(2, service.ActiveView.TabCount);
        Press(w, Key.Escape, PhysicalKey.Escape);                       // Esc closes the page and returns to the menu
        Assert.False(w.BrowserVisible);
        Assert.Null(service.ActiveView);
        Assert.True(engines.All(e => e.Disposed));
        w.Close();
    }

    [AvaloniaFact]
    public async Task AnAppWindowChoiceKeepsTheMenuOutOfIt()
    {
        var (w, service, engines, _) = Open(BrowserMode.AppWindow);
        Press(w, Key.Down, PhysicalKey.ArrowDown);
        Press(w, Key.Enter, PhysicalKey.Enter);
        for (var i = 0; i < 4; i++) { await Task.Delay(30); Dispatcher.UIThread.RunJobs(); }
        Assert.False(w.BrowserVisible);                                 // only the built-in browser is a page over the menu
        Assert.Empty(engines);
        w.Close();
    }

    [AvaloniaFact]
    public async Task APageThatReportsItselfAsANewWindowDoesNotOpenTabAfterTab()
    {
        var settings = new AppSettings { BrowserFullscreen = false };
        var engines = new List<FakeEngine>();
        var view = new BrowserView(settings, _ => { var e = new FakeEngine(); engines.Add(e); return e; }, new BrowserHistory(), _ => { });
        var host = new Window { Content = view, Width = 900, Height = 600 };
        host.Show();
        view.OpenTab("https://start.test/");
        engines[0].RaiseNewWindow("https://start.test/");               // the page we asked for, reported as a new window, before it loaded
        for (var i = 0; i < 4; i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
        Assert.Equal(1, view.TabCount);

        engines[0].RaiseNewWindow("https://start.test");                // the same page again after loading
        engines[0].RaiseNewWindow("https://popup.test/a");              // a real pop-up
        engines[0].RaiseNewWindow("https://popup.test/a");              // reported twice
        for (var i = 0; i < 4; i++) { await Task.Delay(20); Dispatcher.UIThread.RunJobs(); }
        Assert.Equal(2, view.TabCount);
        host.Close();
    }
}

public class WebViewScriptSafetyTests
{
    [Fact]
    public void EveryScriptIsWrappedSoItNeverReturnsNothingOrThrows()
    {
        var wrapped = AvaloniaWebViewEngine.SafeScript("window.print()");
        Assert.Contains("window.print()", wrapped);
        Assert.Contains("try", wrapped);                                   // a script that throws returns '' instead
        Assert.Contains("r === undefined || r === null", wrapped);         // nothing returned becomes ''
        Assert.StartsWith("(function(){", wrapped);
        Assert.EndsWith("})()", wrapped);
    }
}
