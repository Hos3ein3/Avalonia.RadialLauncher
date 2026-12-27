using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using Xunit;

namespace RadialLauncher.Tests;

public class ControllerStatusTrackerTests
{
    private static ControllerBatteryInfo Pad(string name, int? percent = 80, bool charging = false, string id = "") => new(name, percent, charging) { Id = id };

    [Fact]
    public void TheFirstLookOnlyLearnsThenConnectDisconnectAndLowBatteryAreTold()
    {
        var t = new ControllerStatusTracker();
        Assert.Empty(t.Update(new[] { Pad("DualSense", 80, id: "a") }));                       // already connected at start: silent

        var connected = Assert.Single(t.Update(new[] { Pad("DualSense", 80, id: "a"), Pad("Xbox", 90, id: "b") }));
        Assert.Equal(NotificationKind.ControllerConnected, connected.Kind);
        Assert.Contains("Xbox", connected.Message);

        var gone = Assert.Single(t.Update(new[] { Pad("DualSense", 80, id: "a") }));
        Assert.Equal(NotificationKind.ControllerDisconnected, gone.Kind);
        Assert.Equal("Xbox", gone.Message);

        var low = Assert.Single(t.Update(new[] { Pad("DualSense", 15, id: "a") }));
        Assert.Equal(NotificationKind.LowBattery, low.Kind);
        Assert.Contains("15%", low.Message);
        Assert.Empty(t.Update(new[] { Pad("DualSense", 14, id: "a") }));                      // said once
        Assert.Empty(t.Update(new[] { Pad("DualSense", 25, id: "a") }));                      // not yet recovered (needs 30 %)
        Assert.Empty(t.Update(new[] { Pad("DualSense", 14, id: "a") }));
        t.Update(new[] { Pad("DualSense", 60, id: "a") });                                    // charged: armed again
        Assert.Single(t.Update(new[] { Pad("DualSense", 18, id: "a") }));
    }

    [Fact]
    public void AChargingControllerIsNotLowAndTwoOfTheSameModelAreTold()
    {
        var t = new ControllerStatusTracker();
        t.Update(new[] { Pad("Pad", 10, charging: true, id: "1") });
        Assert.Empty(t.Update(new[] { Pad("Pad", 10, charging: true, id: "1") }));
        var events = t.Update(new[] { Pad("Pad", 10, charging: true, id: "1"), Pad("Pad", 50, id: "2") });
        Assert.Equal(NotificationKind.ControllerConnected, Assert.Single(events).Kind);       // same name, different id
    }
}

public class NotificationHistoryTests
{
    [Fact]
    public void KeepsTheNewestFirstCountsUnreadAndForgets()
    {
        NotificationHistory.Clear();
        var changes = 0;
        void Count() => changes++;
        NotificationHistory.Changed += Count;
        try
        {
            var a = NotificationHistory.Add("A", "first");
            NotificationHistory.Add("B", "second", NotificationKind.LowBattery);
            Assert.Equal("B", NotificationHistory.Items[0].Title);
            Assert.Equal(2, NotificationHistory.UnreadCount);
            NotificationHistory.MarkAllRead();
            Assert.Equal(0, NotificationHistory.UnreadCount);
            Assert.True(NotificationHistory.Remove(a.Id));
            Assert.False(NotificationHistory.Remove(a.Id));
            Assert.True(changes >= 4);
            for (var i = 0; i < NotificationHistory.Capacity + 20; i++)
                NotificationHistory.Add("n" + i, "x");
            Assert.Equal(NotificationHistory.Capacity, NotificationHistory.Items.Count);
            NotificationHistory.Clear();
            Assert.Empty(NotificationHistory.Items);
        }
        finally { NotificationHistory.Changed -= Count; NotificationHistory.Clear(); }
    }
}

/// <summary>The PS5 toast, Notification Center, quick Settings, Store, Store detail and dialog: every one usable with the controller alone.</summary>
public class Ps5ThemePagesTests
{
    private static void Settle(Avalonia.Controls.Window w)
    {
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    private static void Shot(Avalonia.Controls.Window w, string name)
    {
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Settle(w);
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
            w.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
    }

    private static void Press(params string[] buttons)
    {
        foreach (var b in buttons)
            Assert.True(DialogOverlay.HandleButton(b), b);
        InputDeviceTracker.NotifyKeyboardOrMouse();            // the pad presses are pretend: later tests start on the keyboard again
    }

    private static string Cover()
    {
        var png = Path.Combine(Path.GetTempPath(), "rl-cover-" + Guid.NewGuid().ToString("N") + ".png");
        using var bmp = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(220, 330), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        bmp.Save(png);
        return png;
    }

    private static MenuNode Game(string name, string price, string? cover, string id) => new()
    {
        Name = name, Type = MenuNodeType.App, StoreGame = true, StoreSection = true, PriceBadge = price, DiscountBadge = "-50%", SteamAppIdHint = id, CoverArtPath = cover,
        LoadKey = "steam:" + id, AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "https://gg.deals/game/" + id }
    };

    private static MenuNode Store(string? cover, params (string Name, int Games)[] lists)
    {
        var store = new MenuNode { Name = "Store", Type = MenuNodeType.Category, StoreSection = true, LoadKey = "store" };
        var n = 0;
        foreach (var (name, games) in lists)
        {
            var list = new MenuNode { Name = name, Type = MenuNodeType.Category, StoreSection = true };
            for (var i = 0; i < games; i++, n++)
                list.Children.Add(Game($"Game {n}", "€" + (n + 5) + ".99", cover, (100 + n).ToString()));
            store.Children.Add(list);
        }

        return store;
    }

    [AvaloniaFact]
    public void ToastsStackThreeHighAndQueueTheRest()
    {
        Ps5Toasts.Reset();
        var s = new AppSettings { ReduceAnimation = true };
        for (var i = 0; i < 5; i++)
            Ps5Toasts.Show("Controller connected", "DualSense " + i, NotificationKind.ControllerConnected, s);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, Ps5Toasts.VisibleCount);
        Assert.Equal(2, Ps5Toasts.QueuedCount);
        Ps5Toasts.Reset();
        Assert.Equal(0, Ps5Toasts.VisibleCount);
    }

    [AvaloniaFact]
    public void NotificationCenterListsGroupsDeletesAndClearsWithTheController()
    {
        NotificationHistory.Clear();
        NotificationHistory.Add("Controller connected", "DualSense", NotificationKind.ControllerConnected);
        NotificationHistory.Add("Low battery", "DualSense has 15% left.", NotificationKind.LowBattery);
        NotificationHistory.Add("Old news", "from last week", NotificationKind.Info, DateTime.Now.AddDays(-3));
        var w = new Ps5NotificationCenterWindow(new AppSettings { ReduceAnimation = true }) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Shot(w, "ps5-notification-center");
        Assert.Equal(3, w.ItemCount);
        Assert.Equal(0, NotificationHistory.UnreadCount);              // opening marks them read

        Press("DpadDown");                                              // first notification
        Assert.Equal(1, w.FocusedRow);
        Press("FaceLeft");                                              // X deletes it
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, w.ItemCount);
        Press("FaceBottom");                                            // A on a row: its popup (icon, title, message, time, Dismiss / Close)
        Assert.NotNull(w.OpenDialog);
        Press("FaceRight");                                             // B closes the popup
        Dispatcher.UIThread.RunJobs();
        Assert.Null(w.OpenDialog);
        Press("DpadUp", "FaceBottom");                                  // the round Options button: the menu
        Assert.True(w.MenuOpen);
        Shot(w, "ps5-notification-options");
        Press("FaceBottom");                                            // Clear all
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.MenuOpen);
        Assert.Equal(0, w.ItemCount);
        Press("FaceRight");
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
        NotificationHistory.Clear();
    }

    private static void GoTo(Ps5SettingsWindow w, string category)
    {
        var target = w.CategoryNames.ToList().IndexOf(category);
        while (w.CategoryIndex != target)
            Press(w.CategoryIndex < target ? "DpadDown" : "DpadUp");
        Assert.Equal(category, w.CategoryNames[w.CategoryIndex]);
    }

    [AvaloniaFact]
    public void QuickSettingsAreChangedWithTheDpadAndWrittenAtOnce()
    {
        var s = new AppSettings { ReduceAnimation = false, EnableSoundFeedback = false, UiScalePercent = 100 };
        var opened = new List<string>();
        var host = new Ps5SettingsHost
        {
            Controllers = () => new[] { new ControllerBatteryInfo("DualSense", 72, false) },
            OpenAllSettings = () => opened.Add("all"),
            RefreshStore = () => opened.Add("refresh")
        };
        var w = new Ps5SettingsWindow(s, host) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Shot(w, "ps5-settings");
        foreach (var name in new[] { "Controllers", "Devices", "Network", "Sound", "Screen and Video", "Accessibility", "Theme", "Notifications", "Store and Games", "Users and Accounts", "System" })
            Assert.Contains(name, w.CategoryNames);

        GoTo(w, "Sound");
        Press("DpadRight");                                             // into its details
        Assert.True(w.InDetails);
        var volume = s.SoundVolumePercent;
        Press("DpadRight");                                             // the page has one row (the volume): right raises it ...
        Assert.NotEqual(volume, s.SoundVolumePercent);
        Press("FaceBottom");                                            // ... and A (confirm) puts the cursor back in the list
        Assert.False(w.InDetails);

        GoTo(w, "Screen and Video");
        Press("DpadRight", "DpadRight", "DpadRight");                   // the first row is a slider: +10 each
        Assert.Equal(120, s.UiScalePercent);
        Press("DpadLeft");
        Assert.Equal(110, s.UiScalePercent);
        Shot(w, "ps5-settings-screen");
        Press("FaceRight");                                             // B: back to the list
        Assert.False(w.InDetails);
        Assert.True(w.Changed);

        // an action row runs its action: System → All settings…
        GoTo(w, "System");
        Press("DpadRight", "DpadDown", "DpadDown", "DpadDown", "DpadDown", "FaceBottom");       // three switches, Check for updates, then All settings (the version line is only text)
        Assert.Equal("all", Assert.Single(opened));
        Press("FaceRight", "FaceRight");
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void SettingsHaveBackgroundMusicDevicesNetworkAccessibilityAndThemePresets()
    {
        var music = Path.Combine(Path.GetTempPath(), "rl-music-" + Guid.NewGuid().ToString("N") + ".mp3");
        File.WriteAllBytes(music, new byte[] { 0 });
        try
        {
            var s = new AppSettings { ReduceAnimation = true };
            var host = new Ps5SettingsHost
            {
                Devices = () => new[] { "This computer — 84% · charging", "DualSense — 72%" },
                Sounds = () => new[] { ("Lobby", music) },
                Network = new NetworkService()
            };
            var w = new Ps5SettingsWindow(s, host) { Width = 1600, Height = 900 };
            w.Show();
            Settle(w);

            // the music choices moved under Theme (Off, System general, Theme related, Random + the theme's own file): same media entry as Settings → Themes
            var model = new RadialLauncher.App.Views.QuickSettingsModel(s, host);
            var themeRows = model.BuildCategories().First(c => c.Name == "Theme").Rows.OfType<RadialLauncher.App.Views.QuickSettingsModel.Choice>().ToList();
            var bgChoice = themeRows.First(r => r.Label == "Background music while the menu is open");
            bgChoice.Set(1);
            Assert.Equal(ThemeSoundKind.General, s.ThemeMedia["PlayStation5"].BackgroundSound);
            bgChoice.Set(0);
            Assert.Equal(ThemeSoundKind.None, s.ThemeMedia["PlayStation5"].BackgroundSound);
            themeRows.First(r => r.Label == "Theme music for the menu (a file)").Set(1);
            Assert.Equal(ThemeSoundKind.File, s.ThemeMedia["PlayStation5"].BackgroundSound);
            Assert.Equal(music, s.ThemeMedia["PlayStation5"].BackgroundSoundPath);
            GoTo(w, "Sound");
            Press("DpadRight");                                           // the Sound page keeps the switch and the volume
            Shot(w, "ps5-settings-sound");
            Press("FaceRight");

            GoTo(w, "Devices");
            Press("DpadRight");
            Shot(w, "ps5-settings-devices");
            Press("FaceRight");

            GoTo(w, "Network");
            Press("DpadRight");
            Shot(w, "ps5-settings-network");
            Press("FaceRight");

            GoTo(w, "Accessibility");
            Press("DpadRight", "FaceBottom");                             // High contrast
            Assert.True(s.HighContrastTheme);
            Press("DpadDown", "DpadRight", "DpadRight");                  // text size 100 → 120
            Assert.Equal(120, s.FontScalePercent);
            Press("DpadDown", "DpadDown", "DpadRight");                   // colour blindness: Blue
            Assert.Equal(ColorBlindAccentPreset.OkabeItoBlue, s.ColorBlindAccent);
            Shot(w, "ps5-settings-accessibility");
            Press("FaceRight");

            GoTo(w, "Theme");
            Press("DpadRight", "DpadDown", "DpadDown");                   // into the list; the first rows are the Theme and Dark / Light dropdowns, the third Background
            Press("DpadRight");                                           // Background: step to the next preset
            var after = s.ConsoleStyleFor(MenuStyleMode.PlayStation5);
            var presets = ConsoleStyles.Presets(MenuStyleMode.PlayStation5);
            Assert.True(presets.Count >= 10);
            Assert.Equal(presets[1].BackgroundTop, after.BackgroundTop);
            Assert.Equal(presets[1].BackgroundBottom, after.BackgroundBottom);
            Shot(w, "ps5-settings-theme");
            w.Close();
        }
        finally { File.Delete(music); }
    }

    [AvaloniaFact]
    public void StoreHasTabsAHeroThatTurnsShelvesAndARefreshButton()
    {
        var cover = Cover();
        try
        {
            var data = Store(cover, ("Your wishlist", 3), ("Most popular", 9), ("Best deals", 4));
            var w = new Ps5StoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
            var details = new List<MenuNode>();
            var refreshed = 0;
            w.DetailRequested += details.Add;
            w.RefreshRequested += () => refreshed++;
            w.Show();
            Settle(w);
            Shot(w, "ps5-store");
            Assert.Equal(new[] { "Home", "Your wishlist", "Most popular", "Best deals" }, w.TabNames);
            Assert.True(w.HeroItems >= 2);

            Press("FaceTop");                                           // Y refreshes
            Assert.Equal(1, refreshed);

            Assert.Equal(1, w.FocusedRow);                              // the page opens on its content (the hero), the tabs are above
            var hero = w.HeroIndex;
            Press("DpadRight");                                         // left / right turns its pages
            Assert.NotEqual(hero, w.HeroIndex);
            w.AdvanceHeroNow();                                         // the 6-second timer does the same
            Press("FaceBottom");                                        // A: the hero game's detail
            Assert.Single(details);

            Press("DpadDown", "DpadRight", "FaceBottom");               // a card of the first shelf
            Assert.Equal(2, details.Count);
            Press("FaceLeft");                                          // X on a card: detail too
            Assert.Equal(3, details.Count);
            Shot(w, "ps5-store-shelf");

            Press("RB");                                                // next tab: the wishlist only
            Assert.Equal(1, w.TabIndex);
            Press("DpadDown");
            Assert.Equal(0, w.HeroItems);
            Shot(w, "ps5-store-tab");
            Press("FaceRight");
            Dispatcher.UIThread.RunJobs();
            Assert.False(w.IsVisible);
        }
        finally { File.Delete(cover); }
    }

    [AvaloniaFact]
    public void StoreShowsSkeletonsWhileItLoadsAndOnTheCardsBeingFetched()
    {
        // nothing yet and the first fetch is running: skeleton shelves, not an empty page
        var empty = new MenuNode { Name = "Store", Type = MenuNodeType.Category, StoreSection = true, LoadKey = "store" };
        using (CardLoading.Begin("store"))
        {
            var w = new Ps5StoreWindow(new AppSettings { ReduceAnimation = true }, () => empty) { Width = 1600, Height = 900 };
            w.Show();
            Settle(w);
            Shot(w, "ps5-store-loading");
            Assert.True(w.SkeletonCount > 0);
            Assert.Equal(0, w.CardCount);
            w.Close();
        }

        // a card whose game is being fetched shimmers
        var cover = Cover();
        try
        {
            var data = Store(cover, ("Most popular", 3));
            using (CardLoading.Begin("steam:101"))
            {
                var w = new Ps5StoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
                w.Show();
                Settle(w);
                Assert.Equal(1, w.SkeletonCount);
                Shot(w, "ps5-store-card-loading");
                w.Close();
            }
        }
        finally { File.Delete(cover); }
    }

    [AvaloniaFact]
    public void StoreDetailHasTheTabsAWishlistButtonAndFillsInWhenTheDetailsArrive()
    {
        var cover = Cover();
        try
        {
            var game = Game("Hollow Knight", "€7.49", cover, "367520");
            game.HistoricalLow = true;
            var w = new Ps5StoreDetailWindow(new AppSettings { ReduceAnimation = true }, game, new GameInfo { Rating = 4.4, Metacritic = 87, Genres = "Platformer, Indie", Developers = "Team Cherry", Released = "2017-02-24" }, onWishlist: false) { Width = 1600, Height = 900 };
            var links = new List<string>();
            var wishes = new List<MenuNode>();
            w.LinkRequested += links.Add;
            w.WishlistToggleRequested += wishes.Add;
            w.Show();
            Settle(w);
            Shot(w, "ps5-store-detail-loading");
            Assert.True(w.Loading);

            w.ShowDetails(new GameDetails
            {
                Name = "Hollow Knight", Description = "Forge your own path in Hallownest, an ancient kingdom of insects and heroes.",
                RatingPercent = 96, RatingCount = 12000, PlaytimeMedianHours = 27,
                Offers = new List<GameOffer> { new() { Store = "Steam", Price = "€7.49", DiscountPercent = 50, Url = "https://store.steampowered.com/app/367520" }, new() { Store = "GOG", Price = "€7.99", Url = "https://gog.com/hk" } },
                Similar = new List<SimilarGame> { new() { Id = 1, Name = "Ori", Link = "https://example.org/ori" } }
            });
            Settle(w);
            Assert.False(w.Loading);
            Shot(w, "ps5-store-detail");

            Press("FaceBottom");                                        // the big pill: the deal
            Assert.Equal("https://gg.deals/game/367520", Assert.Single(links));
            Press("DpadRight", "FaceBottom");                           // the wishlist button
            Assert.Single(wishes);
            w.SetWishlist(true);
            Assert.True(w.OnWishlist);

            Press("DpadDown");                                          // onto the tabs (under the wishlist button): Offers shows at once
            Assert.Equal(1, w.TabIndex);
            Press("DpadDown", "DpadDown");                              // second offer
            Shot(w, "ps5-store-detail-offers");
            Press("FaceBottom");
            Assert.Equal("https://gog.com/hk", links[^1]);

            Press("RB", "RB");
            Assert.Equal(3, w.TabIndex);                                // Ratings
            Press("FaceRight");
            Dispatcher.UIThread.RunJobs();
            Assert.False(w.IsVisible);
        }
        finally { File.Delete(cover); }
    }

    [AvaloniaFact]
    public void StoreShelvesOfAnyLengthScrollAndHaveNoSimilarGamesTab()
    {
        var cover = Cover();
        try
        {
            var data = Store(cover, ("Most popular", 30), ("Historical low", 5));
            var similar = new MenuNode { Name = "Similar games", Type = MenuNodeType.Category, StoreSection = true, LoadKey = "store:similar" };
            similar.Children.Add(Game("Like it", "€1", cover, "999"));
            data.Children.Add(similar);
            var w = new Ps5StoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
            var details = new List<MenuNode>();
            w.DetailRequested += details.Add;
            w.Show();
            Settle(w);
            Assert.DoesNotContain("Similar games", w.TabNames);
            Assert.Equal(new[] { "Home", "Most popular", "Historical low" }, w.TabNames);

            Press("DpadDown");                                          // hero → first shelf
            for (var i = 0; i < 27; i++)
                Press("DpadRight");
            Assert.Equal(27, w.FocusedColumn);                          // far beyond the first screenful
            Shot(w, "ps5-store-scrolled");
            Press("FaceBottom");
            Assert.Equal("Game 27", Assert.Single(details).Name);
            w.Close();
        }
        finally { File.Delete(cover); }
    }

    [AvaloniaFact]
    public void TheStoreRefreshButtonWorksFromTheKeyboardToo()
    {
        var data = Store(null, ("Most popular", 3));
        var w = new Ps5StoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
        var refreshed = 0;
        w.RefreshRequested += () => refreshed++;
        w.Show();
        Settle(w);
        w.KeyPressQwerty(PhysicalKey.F5, RawInputModifiers.None);
        w.KeyPressQwerty(PhysicalKey.R, RawInputModifiers.None);
        Assert.Equal(2, refreshed);
        Press("FaceTop");
        Assert.Equal(3, refreshed);
        w.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);        // Tab: the next tab
        Assert.Equal(1, w.TabIndex);
        w.Close();                                                        // a page left open would take the buttons of later tests
    }

    [AvaloniaFact]
    public void EveryDialogGetsThePs5LookWhileThePs5ThemeIsOn()
    {
        var before = HeaderActions.CurrentStyle;
        try
        {
            HeaderActions.CurrentStyle = () => MenuStyleMode.PlayStation5;
            var tcs = new TaskCompletionSource<bool>();
            var w = ConfirmPrompt.Build(new AppSettings { ReduceAnimation = true }, null, "End task?", "Close this program now?", "End task", tcs);
            w.Show();
            Settle(w);
            Shot(w, "ps5-dialog");
            var card = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.Border>().First(b => b.CornerRadius.TopLeft == 20 && b.Width > 400);
            Assert.Equal(20, card.CornerRadius.TopLeft);                // radius 20
            Assert.True(((Avalonia.Media.SolidColorBrush)w.Background!).Color.A >= 153);      // the page behind is dimmed (60 %)

            Assert.All(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.Button>(), b => Assert.Null(b.FocusAdorner));      // no square frame
            Press("FaceRight");                                         // B closes: "no"
            Dispatcher.UIThread.RunJobs();
            Assert.False(await_(tcs));
        }
        finally { HeaderActions.CurrentStyle = before; }

        static bool await_(TaskCompletionSource<bool> t) => t.Task.IsCompleted && t.Task.Result;
    }

    [AvaloniaFact]
    public void OtherThemesKeepTheirDialogs()
    {
        var before = HeaderActions.CurrentStyle;
        try
        {
            HeaderActions.CurrentStyle = () => MenuStyleMode.SteamBigPicture;
            var w = ConfirmPrompt.Build(new AppSettings(), null, "End task?", "Close it?", "End task", new TaskCompletionSource<bool>());
            w.Show();
            Settle(w);
            var card = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.Border>().First(b => b.Width == 420);
            Assert.Equal(14, card.CornerRadius.TopLeft);
            w.Close();
        }
        finally { HeaderActions.CurrentStyle = before; }
    }
}
