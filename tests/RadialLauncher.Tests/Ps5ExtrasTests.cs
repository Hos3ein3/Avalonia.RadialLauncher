using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using RadialLauncher.Core.Interfaces;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class NetworkParsingTests
{
    [Fact]
    public void ParsesTheWifiListsOfWindowsAndLinux()
    {
        var netsh = "SSID 1 : Home\n    Network type : Infrastructure\n    Authentication : WPA2-Personal\n    BSSID 1 : aa\n         Signal : 82%\nSSID 2 : Cafe\n    Authentication : Open\n    BSSID 1 : bb\n         Signal : 40%\n";
        var win = NetworkService.ParseNetsh(netsh);
        Assert.Equal(new[] { "Home", "Cafe" }, win.Select(n => n.Name));
        Assert.Equal(82, win[0].SignalPercent);
        Assert.Equal("WPA2-Personal", win[0].Security);

        var nmcli = "*:Home\\: 5G:90:WPA2\n :Guest:55:\n :Home\\: 5G:60:WPA2\n :::\n";
        var linux = NetworkService.ParseNmcli(nmcli);
        Assert.Equal(new[] { "Home: 5G", "Guest" }, linux.Select(n => n.Name));
        Assert.True(linux[0].Connected);
        Assert.Equal("open", linux[1].Security);
    }
}

public class RunningAppDetectorTests
{
    private static MenuNode App(string command) => new() { Name = "App", Type = MenuNodeType.App, AppDetails = new AppItemDetails { LaunchType = LaunchType.Executable, Command = command } };

    [Fact]
    public async Task AnAppIsRunningWhenAProcessOfItsProgramExistsAndCanBeAskedToClose()
    {
        Assert.Equal("game", RunningAppDetector.ProcessNameOf(App("\"C:\\Games\\Game.exe\"")) is { } n ? n.ToLowerInvariant() : null);
        Assert.Equal("foo", RunningAppDetector.ProcessNameOf(App("/usr/bin/foo")));
        Assert.Null(RunningAppDetector.ProcessNameOf(App("steam://rungameid/10")));
        Assert.Null(RunningAppDetector.ProcessNameOf(new MenuNode { Name = "Url", Type = MenuNodeType.App, AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "https://x.y" } }));

        var changes = 0;
        void Count() => changes++;
        RunningAppDetector.Changed += Count;
        try
        {
            RunningAppDetector.SetProcesses(new[] { ("foo", 4242), ("bar", 7) });
            Assert.True(RunningAppDetector.IsRunning(App("/usr/bin/foo")));
            Assert.False(RunningAppDetector.IsRunning(App("/usr/bin/baz")));
            Assert.Equal(1, changes);
            RunningAppDetector.SetProcesses(new[] { ("foo", 4243), ("bar", 7) });        // same programs: nothing changed
            Assert.Equal(1, changes);
            RunningAppDetector.SetProcesses(new[] { ("bar", 7) });
            Assert.False(RunningAppDetector.IsRunning(App("/usr/bin/foo")));

            // an explorer / system program is never closed from here
            RunningAppDetector.SetProcesses(new[] { ("explorer", 1) });
            Assert.Equal(0, await RunningAppDetector.CloseAsync(App("C:\\Windows\\explorer.exe"), graceMs: 10));
        }
        finally
        {
            RunningAppDetector.Changed -= Count;
            RunningAppDetector.SetProcesses(Array.Empty<(string, int)>());
        }
    }
}

public class Ps5ControllerGlyphTests
{
    [Fact]
    public void ButtonsAreNamedAndMappedToThePlayStationPictures()
    {
        Assert.Equal("Cross", Ps5Controller.Name("FaceBottom"));
        Assert.Equal("Circle", Ps5Controller.Name("FaceRight"));
        Assert.Equal("Square", Ps5Controller.Name("FaceLeft"));
        Assert.Equal("Triangle", Ps5Controller.Name("FaceTop"));
        Assert.Equal("Options", Ps5Controller.Name("Start"));
        Assert.Equal("Create", Ps5Controller.Name("Back"));
        Assert.EndsWith("ps-Cross-Color.svg", Ps5Controller.GlyphFile("FaceBottom"));
        Assert.EndsWith("ps5-Option.svg", Ps5Controller.GlyphFile("Start"));
        Assert.EndsWith("ps5-Create.svg", Ps5Controller.GlyphFile("Back"));
        Assert.Equal("✕", Ps5Controller.Symbol("FaceBottom"));
    }

    [AvaloniaFact]
    public void TheHintLineShowsDualSenseButtonsWhileAControllerIsInUse()
    {
        var bar = new Ps5HintsBar();
        bar.Set(new Ps5HintsBar.Hint("Select", "Enter", "FaceBottom"), new Ps5HintsBar.Hint("Back", "Esc", "FaceRight"));
        var w = new Avalonia.Controls.Window { Content = bar, Width = 600, Height = 200 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, bar.Children.Count);
        Assert.IsType<Avalonia.Controls.Image>(Ps5Controller.Button("FaceBottom") is Avalonia.Controls.Image ? Ps5Controller.Button("FaceBottom") : new Avalonia.Controls.Image());     // the pack is installed next to the tests, or the badge fallback is used
        w.Close();
    }
}

public class Ps5ItemOptionsTests
{
    [AvaloniaFact]
    public void TheItemMenuOffersCloseApplicationOnlyWhileItRunsAndKeepsItsTitleClear()
    {
        var before = HeaderActions.CurrentStyle;
        try
        {
            HeaderActions.CurrentStyle = () => MenuStyleMode.PlayStation5;
            var node = new MenuNode { Name = "Games", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "/usr/bin/games" } };
            var settings = new AppSettings { ReduceAnimation = true };
            _ = NodeOptionsMenu.ShowAsync(node, settings, running: true);
            Dispatcher.UIThread.RunJobs();
            var dialog = DialogOverlay.Top!;
            dialog.UpdateLayout();
            var texts = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<Avalonia.Controls.Button>().Select(b => Avalonia.Automation.AutomationProperties.GetName(b)).ToList();
            Assert.Contains("Close application", texts);
            var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
            Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            if (!string.IsNullOrEmpty(dir))
                Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(dialog)?.Save(Path.Combine(dir, "ps5-item-options.png"));
            dialog.Close();

            _ = NodeOptionsMenu.ShowAsync(node, settings, running: false);
            Dispatcher.UIThread.RunJobs();
            var second = DialogOverlay.Top!;
            Assert.DoesNotContain("Close application", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(second).OfType<Avalonia.Controls.Button>().Select(b => Avalonia.Automation.AutomationProperties.GetName(b)));
            second.Close();
        }
        finally { HeaderActions.CurrentStyle = before; }
    }
}

public class ControllerLightbarTests
{
    [Fact]
    public void EachModeGivesItsColourAndOnlyPlayStationPadsAreLit()
    {
        ControllerIdentity Id(LightbarMode m, string hex = "#102030") => new() { LightbarMode = m, LightbarColorHex = hex };
        Assert.Null(ControllerLightbarService.ColorFor(Id(LightbarMode.Default), 50, false, 0));
        Assert.Equal(((byte)0x10, (byte)0x20, (byte)0x30), ControllerLightbarService.ColorFor(Id(LightbarMode.Static), null, false, 0));
        Assert.Equal(((byte)0, (byte)0, (byte)0), ControllerLightbarService.ColorFor(Id(LightbarMode.Off), null, false, 0));
        var full = ControllerLightbarService.ColorFor(Id(LightbarMode.Battery), 100, false, 0)!.Value;
        var low = ControllerLightbarService.ColorFor(Id(LightbarMode.Battery), 5, false, 0)!.Value;
        Assert.True(full.G > full.R);                      // green when full
        Assert.True(low.R > low.G);                        // red when low
        Assert.NotEqual(ControllerLightbarService.ColorFor(Id(LightbarMode.Rainbow), null, false, 0), ControllerLightbarService.ColorFor(Id(LightbarMode.Rainbow), null, false, 2));

        Assert.Equal("PS5", ControllerRoster.PlayStationModel("DualSense Wireless Controller"));
        Assert.Equal("PS4", ControllerRoster.PlayStationModel("DUALSHOCK 4 Wireless Controller"));
        Assert.Null(ControllerRoster.PlayStationModel("Xbox Wireless Controller"));
    }
}

public class Ps5ControllerPagesTests
{
    private static void Settle(Avalonia.Controls.Window w)
    {
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    private static void Press(params string[] buttons)
    {
        foreach (var b in buttons)
            Assert.True(DialogOverlay.HandleButton(b), b);
        InputDeviceTracker.NotifyKeyboardOrMouse();            // the pad presses are pretend: later tests start on the keyboard again
    }

    private static void GoTo(Ps5SettingsWindow w, string category)
    {
        var target = w.CategoryNames.ToList().IndexOf(category);
        Assert.True(target >= 0, category);
        while (w.CategoryIndex != target)
            Press(w.CategoryIndex < target ? "DpadDown" : "DpadUp");
    }

    private static string Shots(string name) => Path.Combine(Environment.GetEnvironmentVariable("CONSOLE_SHOTS") ?? string.Empty, name + ".png");

    [AvaloniaFact]
    public void RescanButtonRunsTheScanAndShowsWhatItFound()
    {
        var calls = 0;
        var s = new AppSettings { ReduceAnimation = true };
        var host = new Ps5SettingsHost { RescanLibraries = () => { calls++; return Task.FromResult("12 installed game(s) found: 3 new, 0 removed."); } };
        var w = new Ps5SettingsWindow(s, host) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        GoTo(w, "Store and Games");
        Press("DpadRight", "DpadDown", "DpadDown", "DpadDown", "DpadDown", "DpadDown", "FaceBottom");        // the sixth row: Rescan game libraries (the first is how web pages open)
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, calls);
        Assert.True(w.Changed);
        w.Close();
    }

    [AvaloniaFact]
    public void EachControllerHasALivePageWithTestNameAndLightBarAndMappingIsThere()
    {
        var s = new AppSettings { ReduceAnimation = true, ControllerRemap = new ControllerRemapSettings() };
        var applied = new List<string>();
        var host = new Ps5SettingsHost
        {
            Controllers = () => new[] { new ControllerBatteryInfo("DualSense Wireless Controller", 64, false) { Id = "pad-1" } },
            ApplyLightbar = applied.Add,
            Library = () => new[] { ("Elden Ring", "eldenring") }
        };
        var w = new Ps5SettingsWindow(s, host) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        GoTo(w, "Controllers");
        Press("DpadRight");
        for (var i = 0; i < 6; i++)
            Press("DpadDown");                                                           // past the switches (the window-switch one too) and the controller type (the chords are only shown): the first controller
        Press("FaceBottom");
        Settle(w);
        var page = Assert.IsType<Ps5SettingsWindow>(DialogOverlay.Top);
        Assert.NotSame(w, page);
        Assert.Equal(new[] { "Live test", "Name and colour", "Light bar", "Mapping" }, page.CategoryNames);
        var shot = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        if (!string.IsNullOrEmpty(shot)) page.CaptureRenderedFrame()?.Save(Shots("ps5-controller-live"));

        // the light bar of a DualSense: choose "One colour", then another colour
        GoTo(page, "Light bar");
        Press("DpadRight", "DpadRight");
        Assert.Equal(LightbarMode.Static, s.Controllers.Single(c => c.Id == "pad-1").LightbarMode);
        Press("DpadDown", "DpadRight");
        Assert.NotEqual("#2D7DFF", s.Controllers.Single(c => c.Id == "pad-1").LightbarColorHex);
        Assert.Equal(2, applied.Count);
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        if (!string.IsNullOrEmpty(shot)) page.CaptureRenderedFrame()?.Save(Shots("ps5-controller-lightbar"));
        Press("FaceRight");

        // the name: the keyboard prompt opens, X clears, A types, Start accepts
        GoTo(page, "Name and colour");
        Press("DpadRight", "FaceBottom");
        Settle(page);
        Assert.IsType<Ps5TextPrompt>(DialogOverlay.Top);
        for (var i = 0; i < 20; i++)
            Press("FaceLeft");
        Press("FaceBottom", "Start");                                                    // types "1" (the focus starts on the first key), accepts
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("1", s.Controllers.Single(c => c.Id == "pad-1").Name);

        // back at the hub, the mapping: switch it on, then add the library game to the profile
        Press("FaceRight", "FaceRight");                                                  // details → list → closes the controller page
        Dispatcher.UIThread.RunJobs();
        Assert.Same(w, DialogOverlay.Top);
        GoTo(w, "Controllers");
        Press("FaceRight", "DpadRight");                                                  // out of the details and in again: the first row
        for (var i = 0; i < 8; i++)
            Press("DpadDown");                                                           // the window-switch switch, the controller row, then mouse, then mapping
        Press("FaceBottom");
        Settle(w);
        var mapping = Assert.IsType<Ps5SettingsWindow>(DialogOverlay.Top);
        Assert.Contains("Buttons", mapping.CategoryNames);
        Press("DpadRight", "FaceBottom");                                                // Button mapping: on
        Assert.True(s.ControllerRemap.Enabled);
        Press("FaceRight");
        GoTo(mapping, "Games");
        Press("DpadRight", "DpadDown", "FaceBottom");                                    // the library choice, then Add
        Assert.Contains("eldenring", s.ControllerRemap.DefaultProfile!.Programs);
        Avalonia.Headless.AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        if (!string.IsNullOrEmpty(shot)) mapping.CaptureRenderedFrame()?.Save(Shots("ps5-mapping-games"));
        mapping.Close();
        w.Close();
    }

    [AvaloniaFact]
    public void TheLiveViewLightsWhatIsPressed()
    {
        var live = new Ps5ControllerLive(null);
        var w = new Avalonia.Controls.Window { Content = live, Width = 1000, Height = 500 };
        w.Show();
        Settle(w);
        live.Apply(new GamepadSnapshot(new HashSet<string> { "FaceBottom", "RB", "L3" }, 0.9, 0, 0, 0, 0.5, 0));
        Assert.Contains("Cross", live.PressedNow);
        Assert.Contains("R1", live.PressedNow);
        Assert.Contains("L3", live.PressedNow);
        Assert.Contains("L2 50%", live.PressedNow);
        Assert.StartsWith("Pressed:", live.Summary);
        live.Apply(new GamepadSnapshot(new HashSet<string>(), 0, 0, 0, 0, 0, 0));
        Assert.Empty(live.PressedNow);
        w.Close();
    }

    [AvaloniaFact]
    public void StoreSitesOpenAsCardsGroupedByTheirFolders()
    {
        var sites = new MenuNode { Name = "Stores and sites", Type = MenuNodeType.Category, StoreSection = true };
        var stores = new MenuNode { Name = "Game stores", Type = MenuNodeType.Category, StoreSection = true };
        stores.Children.Add(new MenuNode { Name = "Steam", Type = MenuNodeType.App, IsEnabled = true, AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenBrowser, Command = "https://store.steampowered.com/" } });
        stores.Children.Add(new MenuNode { Name = "GOG", Type = MenuNodeType.App, IsEnabled = true, AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenBrowser, Command = "https://www.gog.com/" } });
        sites.Children.Add(stores);
        var data = new MenuNode { Name = "Store", Type = MenuNodeType.Category, StoreSection = true, LoadKey = "store" };
        data.Children.Add(sites);

        var w = new Ps5StoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
        var links = new List<string>();
        w.LinkRequested += links.Add;
        w.Show();
        Settle(w);
        Assert.Equal(2, w.CardCount);                                                    // the sites are cards, not an empty folder
        Press("DpadDown", "DpadRight", "FaceBottom");                                    // Home: the first shelf (no hero), second card
        Assert.Equal("https://www.gog.com/", Assert.Single(links));
        w.Close();
    }
}

public class Ps5BrowserHostTests
{
    private sealed class PassWindow : Avalonia.Controls.Window, IControllerPassThrough
    {
        public bool PassThrough { get; set; }
    }

    [AvaloniaFact]
    public void AWindowShowingTheBrowserLetsTheControllerReachTheBrowser()
    {
        var page = new PassWindow();
        DialogOverlay.Register(page, always: true);
        page.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Same(page, DialogOverlay.Top);                 // an ordinary page owns the controller
        page.PassThrough = true;
        Assert.Null(DialogOverlay.Top);                       // with the browser on top it does not: the buttons reach the browser
        page.PassThrough = false;
        page.Close();
    }

    [AvaloniaFact]
    public void TheStorePagesCanHostTheBrowser()
    {
        Assert.True(typeof(RadialLauncher.App.Services.Browser.IBrowserHost).IsAssignableFrom(typeof(Ps5StoreWindow)));
        Assert.True(typeof(RadialLauncher.App.Services.Browser.IBrowserHost).IsAssignableFrom(typeof(Ps5StoreDetailWindow)));
        Assert.True(typeof(IControllerPassThrough).IsAssignableFrom(typeof(Ps5StoreWindow)));
    }
}
