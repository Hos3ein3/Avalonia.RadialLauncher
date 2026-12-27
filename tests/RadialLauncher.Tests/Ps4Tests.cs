using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.App.Views.PS4;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

/// <summary>The Xbox One theme: home, Guide (with the notification list), sign in, toast, dialog and the shared pages in the Xbox look.</summary>
public class Ps4Tests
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
        InputDeviceTracker.NotifyKeyboardOrMouse();
    }

    private static string Cover()
    {
        var png = Path.Combine(Path.GetTempPath(), "rl-xcover-" + Guid.NewGuid().ToString("N") + ".png");
        using var bmp = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(280, 160), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        bmp.Save(png);
        return png;
    }

    private static List<ProfilePickerEntry> Entries() => new()
    {
        new(ProfileEntryKind.User, Guid.NewGuid().ToString(), "Kako", null, true, "User"),
        new(ProfileEntryKind.User, Guid.NewGuid().ToString(), "Lop Konjedi", null, false, "User"),
        new(ProfileEntryKind.AddNew, "", "Add profile", null, false, "Create a new profile"),
    };

    [Fact]
    public void TheControllerButtonsAreThePlayStation4Ones()
    {
        InputDeviceTracker.NotifyKeyboardOrMouse();
        Assert.Equal("Cross", Ps4Controller.Name("FaceBottom"));
        Assert.Equal("Circle", Ps4Controller.Name("FaceRight"));
        Assert.Equal("Square", Ps4Controller.Name("FaceLeft"));
        Assert.Equal("Triangle", Ps4Controller.Name("FaceTop"));
        Assert.Equal("L1", Ps4Controller.Name("LB"));
        Assert.EndsWith("ps-Cross-Color.svg", Ps4Controller.GlyphFile("FaceBottom"));
        Assert.Contains("ps4", Ps4Controller.GlyphFile("Start")!, StringComparison.OrdinalIgnoreCase);     // Options of the DualShock 4
        Assert.Contains("ps4", Ps4Controller.GlyphFile("Back")!, StringComparison.OrdinalIgnoreCase);      // its Share button
    }

    [AvaloniaFact]
    public void ThePs4NotificationCenterListsRowsDeletesWithTriangleAndHasAnOptionsMenu()
    {
        NotificationHistory.Clear();
        NotificationHistory.Add("Controller connected", "DualShock 4 Wireless Controller", NotificationKind.ControllerConnected);
        NotificationHistory.Add("Low battery", "DualShock 4 has 15% left.", NotificationKind.LowBattery);
        NotificationHistory.Add("Old news", "from last week", NotificationKind.Info, DateTime.Now.AddDays(-3));
        var w = new Ps4NotificationCenterWindow(new AppSettings { ReduceAnimation = true }) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Shot(w, "ps4-notification-center");
        Assert.Equal(0, NotificationHistory.UnreadCount);               // opening it reads them
        Assert.Equal(3, w.ItemCount);

        Press("FaceTop");                                               // Triangle deletes the chosen row
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, w.ItemCount);
        Press("Start");                                                 // Options: Delete, Delete All, Close
        Assert.True(w.MenuOpen);
        Shot(w, "ps4-notification-options");
        Press("DpadDown", "FaceBottom");                                // Delete All
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.MenuOpen);
        Assert.Empty(NotificationHistory.Items);
        Press("FaceRight");
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
        NotificationHistory.Clear();
    }

    [AvaloniaFact]
    public void SignInPicksAUserAsksForThePinAndShakesWhenItIsWrong()
    {
        var chosen = new List<ProfilePickerEntry>();
        var w = new Ps4LoginWindow(new AppSettings { ReduceAnimation = true }, Entries(), chosen.Add, _ => 4, (_, pin) => pin == "1234") { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Shot(w, "ps4-login");
        Assert.Equal(0, w.SelectedIndex);
        Press("DpadDown");
        Assert.Equal(1, w.SelectedIndex);
        Press("DpadUp");

        Press("FaceBottom");                                            // Sign in → the PIN step
        Settle(w);
        Assert.True(w.IsPinStage);
        Shot(w, "ps4-login-pin");
        foreach (var d in "9999") w.PressDigit(d.ToString());
        Assert.Equal(1, w.WrongPinCount);
        Assert.Contains("PIN", w.ErrorText);
        Shot(w, "ps4-login-pin-wrong");
        foreach (var d in "1234") w.PressDigit(d.ToString());
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Kako", Assert.Single(chosen).Name);
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void AddAccountWorksWithTheControllerInTheXboxLook()
    {
        AddProfileResult? result = null;
        var w = new Ps4AddAccountWindow(new AppSettings { ReduceAnimation = true }, null, r => result = r, null) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        w.SetName("Kako");
        Shot(w, "ps4-add-name");
        Press("Start");
        Settle(w);
        Press("DpadRight", "FaceBottom", "Start");
        Settle(w);
        Shot(w, "ps4-add-picture");
        Press("Start");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Kako", result!.Name);
        Assert.True(result.OnlyLook);
    }

    [AvaloniaFact]
    public void ToastsAreNavyBarsAtTheTopLeftStackedThreeHigh()
    {
        Ps4Toasts.Reset();
        var s = new AppSettings { ReduceAnimation = true };
        for (var i = 0; i < 5; i++)
            Ps4Toasts.Show("Controller connected", "DualShock 4 Wireless Controller " + i, NotificationKind.ControllerConnected, s);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, Ps4Toasts.VisibleCount);
        Assert.Equal(2, Ps4Toasts.QueuedCount);
        Ps4Toasts.Reset();
    }

    [AvaloniaFact]
    public void DialogsAreDarkBluePanelsWithAThinWhiteTopLine()
    {
        var before = HeaderActions.CurrentStyle;
        try
        {
            HeaderActions.CurrentStyle = () => MenuStyleMode.PlayStation4;
            var tcs = new TaskCompletionSource<bool>();
            var w = ConfirmPrompt.Build(new AppSettings { ReduceAnimation = true }, null, "End task?", "Close this program now?", "End task", tcs);
            w.Show();
            Settle(w);
            Shot(w, "ps4-dialog");
            var card = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.Border>().First(b => b.CornerRadius.TopLeft == 0 && b.Width > 400 && b.Background is Avalonia.Media.SolidColorBrush { Color.B: 78 });
            Assert.Equal(2, card.BorderThickness.Top);                                      // the thin white line along the top
            Assert.True(((Avalonia.Media.SolidColorBrush)w.Background!).Color.A is >= 120 and <= 140);      // dimmed by about 50 %
            Assert.All(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.Button>(), b => Assert.Null(b.FocusAdorner));
            Press("FaceRight");
            Dispatcher.UIThread.RunJobs();
            Assert.False(tcs.Task.IsCompleted && tcs.Task.Result);
        }
        finally { HeaderActions.CurrentStyle = before; }
    }

    [AvaloniaFact]
    public void StoreDetailAndSettingsPagesWearTheXboxLookAndKeepTheirFeatures()
    {
        var cover = Cover();
        try
        {
            var game = new MenuNode { Name = "Halo", Type = MenuNodeType.App, StoreGame = true, StoreSection = true, PriceBadge = "€9.99", DiscountBadge = "-50%", CoverArtPath = cover, SteamAppIdHint = "1", LoadKey = "steam:1", AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "https://gg.deals/g/1" } };
            var list = new MenuNode { Name = "Most popular", Type = MenuNodeType.Category, StoreSection = true };
            for (var i = 0; i < 9; i++)
                list.Children.Add(new MenuNode { Name = "Game " + i, Type = MenuNodeType.App, StoreGame = true, StoreSection = true, PriceBadge = "€" + i, CoverArtPath = cover, SteamAppIdHint = "10" + i, LoadKey = "steam:10" + i, AppDetails = game.AppDetails });
            var data = new MenuNode { Name = "Store", Type = MenuNodeType.Category, StoreSection = true, LoadKey = "store" };
            data.Children.Add(list);

            var store = new Ps4StoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
            store.Show();
            Settle(store);
            Shot(store, "ps4-store");
            Assert.Equal(new[] { "Featured", "Most popular" }, store.TabNames);
            store.Close();

            var detail = new Ps4StoreDetailWindow(new AppSettings { ReduceAnimation = true }, game, new GameInfo { Rating = 4.4, Genres = "Shooter" }, false) { Width = 1600, Height = 900 };
            detail.Show();
            Settle(detail);
            Shot(detail, "ps4-store-detail");
            detail.Close();

            var s = new AppSettings { ReduceAnimation = true };
            var settings = new Ps4SettingsWindow(s, new Ps5SettingsHost { Controllers = () => new[] { new ControllerBatteryInfo("DualShock 4 Wireless Controller", 80, false) { Id = "x1" } } }) { Width = 1600, Height = 900 };
            settings.Show();
            Settle(settings);
            Shot(settings, "ps4-settings");
            foreach (var name in new[] { "Controllers", "Devices", "Network", "Sound", "Accessibility", "Theme" })
                Assert.Contains(name, settings.CategoryNames);
            // the Xbox presets are on the Theme page
            Assert.True(ConsoleStyles.Presets(MenuStyleMode.PlayStation4).Count >= 10);
            settings.Close();
        }
        finally { File.Delete(cover); }
    }

    [AvaloniaFact]
    public void SelectingANotificationOpensItsPs4PopupAndTheControllerDrivesIt()
    {
        NotificationHistory.Clear();
        NotificationHistory.Add("Low battery", "DualShock 4 Wireless Controller has 15% left.", NotificationKind.LowBattery);
        NotificationHistory.Add("Controller connected", "DualShock 4 Wireless Controller", NotificationKind.ControllerConnected);
        var settings = new AppSettings { ReduceAnimation = true };

        // Xbox: the Guide, Notifications tab -> Clear all, first notification -> A
        var guide = new Ps4NotificationCenterWindow(settings) { Width = 1600, Height = 900 };
        guide.Show();
        Settle(guide);
        Press("FaceBottom");
        Settle(guide);
        var dialog = guide.OpenDialog;
        Assert.NotNull(dialog);
        Settle(dialog!);
        Shot(dialog!, "ps4-notification-dialog");
        Assert.Equal("Controller connected", dialog!.TitleText);
        Assert.Contains("DualShock", dialog.MessageText);
        Assert.Equal(0, dialog.FocusedIndex);                           // Dismiss
        Press("DpadRight");
        Assert.Equal(1, dialog.FocusedIndex);                           // Close
        Press("FaceBottom");
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.IsVisible);
        Assert.False(dialog.Dismissed);
        Assert.Equal(2, NotificationHistory.Items.Count);
        Press("FaceBottom");                                            // open again, Dismiss it
        Settle(guide);
        var again = guide.OpenDialog!;
        Press("FaceBottom");
        Dispatcher.UIThread.RunJobs();
        Assert.True(again.Dismissed);
        Assert.Single(NotificationHistory.Items);
        guide.Close();

        NotificationHistory.Clear();
    }

    [AvaloniaFact]
    public void ChoosingAGameInTheXboxStoreAsksForItsDetailFromTheHeroAShelfAndTheMouse()
    {
        var cover = Cover();
        try
        {
            var ad = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "https://gg.deals/g/1" };
            var list = new MenuNode { Name = "Most popular", Type = MenuNodeType.Category, StoreSection = true };
            for (var i = 0; i < 9; i++)
                list.Children.Add(new MenuNode { Name = "Game " + i, Type = MenuNodeType.App, StoreGame = true, StoreSection = true, PriceBadge = "€" + i, CoverArtPath = cover, SteamAppIdHint = "10" + i, LoadKey = "steam:10" + i, AppDetails = ad });
            var data = new MenuNode { Name = "Store", Type = MenuNodeType.Category, StoreSection = true, LoadKey = "store" };
            data.Children.Add(list);
            var store = new Ps4StoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
            var asked = new List<string>();
            store.DetailRequested += n => asked.Add(n.Name);
            store.Show();
            Settle(store);
            Press("FaceBottom");                                            // the hero
            Assert.Single(asked);
            Press("DpadDown", "DpadDown", "FaceBottom");                    // a poster of a shelf
            Assert.Equal(2, asked.Count);
            store.Close();
        }
        finally { File.Delete(cover); }
    }

    [Fact]
    public void TheTestNotificationButtonExistsOnlyWhenTheHostOffersIt_AndALogoSurvivesTheManageRoundTrip()
    {
        var without = new QuickSettingsModel(new AppSettings(), new Ps5SettingsHost());
        without.Categories = without.BuildCategories();
        Assert.DoesNotContain(without.Categories.First(c => c.Name == "Notifications").Rows, r => r.Label.StartsWith("Send a test"));
        var sent = 0;
        var with = new QuickSettingsModel(new AppSettings(), new Ps5SettingsHost { SendTestNotification = () => sent++ });
        with.Categories = with.BuildCategories();
        var row = Assert.Single(with.Categories.First(c => c.Name == "Notifications").Rows.OfType<QuickSettingsModel.ActionRow>(), r => r.Label.StartsWith("Send a test"));
        row.Run!();
        Assert.Equal(1, sent);

        var node = new MenuNode { Name = "Games", Type = MenuNodeType.Category, LogoPath = "/x/logo.png", CoverArtPath = "/x/c.png", IconPath = "/x/i.png" };
        var back = new MenuNodeViewModel(node).ToModel();
        Assert.Equal("/x/logo.png", back.LogoPath);
        Assert.Equal("/x/c.png", back.CoverArtPath);
        Assert.Equal("/x/i.png", back.IconPath);
    }

    [AvaloniaFact]
    public void ThePs4QuickSettingsListRowsThenSlideInTheChosenListAndScroll()
    {
        var s = new AppSettings { ReduceAnimation = true };
        var w = new Ps4SettingsWindow(s, new Ps5SettingsHost()) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Assert.False(w.InDetails);                                      // first the list of rows (icon and label)
        Shot(w, "ps4-settings-list");
        var controllers = w.CategoryNames.ToList().IndexOf("Controllers");
        for (var i = 0; i < controllers; i++)
            Press("DpadDown");
        Press("FaceBottom");                                            // the list of the chosen row slides in
        Assert.True(w.InDetails);
        for (var i = 0; i < 14; i++)
            Press("DpadDown");
        Settle(w);
        Shot(w, "ps4-settings-scrolled");
        Assert.True(w.ScrollOffset < -50, "scroll " + w.ScrollOffset);
        Press("FaceRight");                                             // B goes back to the list, not out
        Assert.False(w.InDetails);
        Assert.True(w.IsVisible);
        w.Close();
    }

    [Fact]
    public void PromptsNameTheRealInputNotAnAssumedController()
    {
        InputDeviceTracker.NotifyKeyboardOrMouse();
        Assert.Equal("Enter", InputPrompts.Name("FaceBottom"));         // no controller yet: the key, not "Cross"
        Assert.Equal("Press Enter", InputPrompts.Press("FaceBottom"));
        Assert.Equal("Esc", InputPrompts.Name("FaceRight"));
        Assert.Equal("A", InputPrompts.PadName(ControllerButtonLabels.Family.Xbox, "FaceBottom"));
        Assert.Equal("Cross", InputPrompts.PadName(ControllerButtonLabels.Family.PlayStation, "FaceBottom"));
        Assert.Equal("Circle", InputPrompts.PadName(ControllerButtonLabels.Family.PlayStation, "FaceRight"));
        Assert.Equal("Options", InputPrompts.PadName(ControllerButtonLabels.Family.PlayStation, "Start"));
    }

    [AvaloniaFact]
    public void ARunningAppGetsAGreenBadgeOnItsTileInThePs4Menu()
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = MenuStyleMode.PlayStation4, ReduceAnimation = true } };
        config.Root.Children.Add(new MenuNode { Name = "Foo game", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "/usr/bin/foo" } });
        config.Root.Children.Add(new MenuNode { Name = "Bar app", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "/usr/bin/bar" } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, MenuStyleMode.PlayStation4) { Width = 1600, Height = 900 };
        RunningAppDetector.SetProcesses(new[] { ("foo", 4242) });
        try
        {
            w.PrepareAndShow();
            Thread.Sleep(400);                                                              // the window's own look at the real processes is done by now
            Settle(w);
            RunningAppDetector.SetProcesses(new[] { ("foo", 4242) });                       // then the pretend running game
            Settle(w);
            var badges = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.Border>().Where(b => Avalonia.Controls.ToolTip.GetTip(b) as string == "Running").ToList();
            Assert.Equal(2, badges.Count);                                                  // one mark per app tile ...
            Assert.Single(badges, b => b.IsVisible);                                        // ... shown only on the running one
            Shot(w, "ps4-menu-running");
            w.Close();
        }
        finally { RunningAppDetector.SetProcesses(Array.Empty<(string, int)>()); }
    }

    [AvaloniaFact]
    public void ChoosingAColourPresetAlsoRecoloursTheTiles()
    {
        var settings = new AppSettings();
        new Ps4SettingsWindow(settings, new Ps5SettingsHost()).Close();          // opening a PS4 page selects the PS4 look for the shared settings logic
        var model = new QuickSettingsModel(settings, new Ps5SettingsHost());
        model.Categories = model.BuildCategories();
        var background = model.Categories.First(c => c.Name == "Theme").Rows.OfType<QuickSettingsModel.Choice>().First(r => r.Label == "Background");
        var before = settings.ConsoleStyleFor(MenuStyleMode.PlayStation4).Card;
        background.Set(5);                                              // Crimson
        var after = settings.ConsoleStyleFor(MenuStyleMode.PlayStation4);
        Assert.Equal(ConsoleStyles.Presets(MenuStyleMode.PlayStation4)[5].BackgroundTop, after.BackgroundTop);
        Assert.NotEqual(before, after.Card);                            // the tiles are not left blue
        Assert.Equal(ConsoleStyles.CardFor(after.BackgroundTop), after.Card);
    }

    [AvaloniaFact]
    public void TheQuickSettingsOfEveryThemeHaveUpdatesTheThemeDropdownProfileAtStartupAndTheBrowserChoice()
    {
        var settings = new AppSettings();
        new Ps4SettingsWindow(settings, new Ps5SettingsHost()).Close();
        var chosen = new List<MenuStyleMode>();
        var checks = 0;
        var host = new Ps5SettingsHost { CurrentVersion = () => "9.8.7", CheckForUpdates = () => checks++, ChangeMenuStyle = m => chosen.Add(m) };
        var model = new QuickSettingsModel(settings, host);
        model.Categories = model.BuildCategories();
        QuickSettingsModel.Category Cat(string name) => model.Categories.First(c => c.Name == name);

        // System: the version and "Check for updates"
        Assert.Contains(Cat("System").Rows.OfType<QuickSettingsModel.Info>(), r => r.Label.Contains("9.8.7"));
        Cat("System").Rows.OfType<QuickSettingsModel.ActionRow>().First(r => r.Label == "Check for updates").Run!();
        Assert.Equal(1, checks);

        // Theme: the real dropdown; choosing another theme only asks (the setting stays until the answer is yes)
        var theme = Cat("Theme").Rows.OfType<QuickSettingsModel.Choice>().First(r => r.Label == "Theme");
        var other = Enum.GetValues<MenuStyleMode>().First(m => m != settings.MenuStyle);
        theme.Set(Array.IndexOf(Enum.GetValues<MenuStyleMode>(), other));
        Assert.Empty(chosen);                                          // picking one asks nothing yet: the page lets the user browse the list first
        Assert.Equal(other, model.PendingMenuStyle);                   // "Apply and restart" is then offered in the hint bar
        Assert.Equal(Array.IndexOf(Enum.GetValues<MenuStyleMode>(), other), theme.Get());
        model.ApplyPendingStyle();                                     // only that asks (the dialog), and only yes changes the theme
        Assert.Equal(new[] { other }, chosen);
        Assert.Equal(MenuStyleMode.Auto, settings.MenuStyle);
        var dark = Cat("Theme").Rows.OfType<QuickSettingsModel.Choice>().First(r => r.Label == "Dark / Light");
        dark.Set(2);
        Assert.Equal(ThemePreference.Dark, settings.Theme);

        // Users and Accounts: Profile at startup (the main setting's switch)
        var ask = Cat("Users and Accounts").Rows.OfType<QuickSettingsModel.Toggle>().First(r => r.Label.Contains("every time it starts"));
        ask.Set(true);
        Assert.True(settings.AskForProfileAtStartup);

        // Store and Games: how web pages open, including "inside the menu"
        var browser = Cat("Store and Games").Rows.OfType<QuickSettingsModel.Choice>().First(r => r.Label == "Open web pages in");
        Assert.Equal(4, browser.Options.Count);
        browser.Set(3);
        Assert.Equal(BrowserMode.InMenu, settings.BrowserMode);
        Assert.True(RadialLauncher.App.Services.Browser.BrowserService.WantsEmbedded(new AppItemDetails { LaunchType = LaunchType.OpenBrowser, Command = "https://x.test" }, settings));
    }
}
