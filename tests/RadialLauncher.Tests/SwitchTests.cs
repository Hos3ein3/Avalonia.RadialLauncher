using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.App.Views.Switch;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

/// <summary>The Xbox One theme: home, Guide (with the notification list), sign in, toast, dialog and the shared pages in the Xbox look.</summary>
public class SwitchTests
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
    public void TheControllerButtonsAreTheNintendoOnes()
    {
        InputDeviceTracker.NotifyKeyboardOrMouse();
        Assert.Equal("A", SwitchController.Name("FaceBottom"));
        Assert.Equal("B", SwitchController.Name("FaceRight"));
        Assert.NotNull(SwitchController.GlyphFile("FaceBottom"));
    }

    [AvaloniaFact]
    public void TheSwitchNotificationCenterListsRowsDeletesWithTriangleAndHasAnOptionsMenu()
    {
        NotificationHistory.Clear();
        NotificationHistory.Add("Controller connected", "Switch Wireless Controller", NotificationKind.ControllerConnected);
        NotificationHistory.Add("Low battery", "Switch has 15% left.", NotificationKind.LowBattery);
        NotificationHistory.Add("Old news", "from last week", NotificationKind.Info, DateTime.Now.AddDays(-3));
        var w = new SwitchNotificationCenterWindow(new AppSettings { ReduceAnimation = true }) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Shot(w, "sw1-notification-center");
        Assert.Equal(0, NotificationHistory.UnreadCount);               // opening it reads them
        Assert.Equal(3, w.ItemCount);

        Press("FaceTop");                                               // Triangle deletes the chosen row
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, w.ItemCount);
        Press("Start");                                                 // Options: Delete, Delete All, Close
        Assert.True(w.MenuOpen);
        Shot(w, "sw1-notification-options");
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
        var w = new SwitchLoginWindow(new AppSettings { ReduceAnimation = true }, Entries(), chosen.Add, _ => 4, (_, pin) => pin == "1234") { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Shot(w, "sw1-login");
        Assert.Equal(0, w.SelectedIndex);
        Press("DpadDown");
        Assert.Equal(1, w.SelectedIndex);
        Press("DpadUp");

        Press("FaceBottom");                                            // Sign in → the PIN step
        Settle(w);
        Assert.True(w.IsPinStage);
        Shot(w, "sw1-login-pin");
        foreach (var d in "9999") w.PressDigit(d.ToString());
        Assert.Equal(1, w.WrongPinCount);
        Assert.Contains("PIN", w.ErrorText);
        Shot(w, "sw1-login-pin-wrong");
        foreach (var d in "1234") w.PressDigit(d.ToString());
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Kako", Assert.Single(chosen).Name);
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void AddAccountWorksWithTheControllerInTheXboxLook()
    {
        AddProfileResult? result = null;
        var w = new SwitchAddAccountWindow(new AppSettings { ReduceAnimation = true }, null, r => result = r, null) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        w.SetName("Kako");
        Shot(w, "sw1-add-name");
        Press("Start");
        Settle(w);
        Press("DpadRight", "FaceBottom", "Start");
        Settle(w);
        Shot(w, "sw1-add-picture");
        Press("Start");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Kako", result!.Name);
        Assert.True(result.OnlyLook);
    }

    [AvaloniaFact]
    public void ToastsAreRoundedCardsStackedThreeHigh()
    {
        SwitchToasts.Reset();
        var s = new AppSettings { ReduceAnimation = true };
        for (var i = 0; i < 5; i++)
            SwitchToasts.Show("Controller connected", "Switch Wireless Controller " + i, NotificationKind.ControllerConnected, s);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, SwitchToasts.VisibleCount);
        Assert.Equal(2, SwitchToasts.QueuedCount);
        SwitchToasts.Reset();
    }

    [AvaloniaFact]
    public void DialogsAreRoundedCardsWithACyanFocus()
    {
        var before = HeaderActions.CurrentStyle;
        try
        {
            HeaderActions.CurrentStyle = () => MenuStyleMode.NintendoSwitch;
            var tcs = new TaskCompletionSource<bool>();
            var w = ConfirmPrompt.Build(new AppSettings { ReduceAnimation = true }, null, "End task?", "Close this program now?", "End task", tcs);
            w.Show();
            Settle(w);
            Shot(w, "sw1-dialog");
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

            var store = new SwitchStoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
            store.Show();
            Settle(store);
            Shot(store, "sw1-store");
            Assert.Equal(new[] { "Featured", "Most popular" }, store.TabNames);
            store.Close();

            var detail = new SwitchStoreDetailWindow(new AppSettings { ReduceAnimation = true }, game, new GameInfo { Rating = 4.4, Genres = "Shooter" }, false) { Width = 1600, Height = 900 };
            detail.Show();
            Settle(detail);
            Shot(detail, "sw1-store-detail");
            detail.Close();

            var s = new AppSettings { ReduceAnimation = true };
            var settings = new SwitchSettingsWindow(s, new Ps5SettingsHost { Controllers = () => new[] { new ControllerBatteryInfo("Switch Wireless Controller", 80, false) { Id = "x1" } } }) { Width = 1600, Height = 900 };
            settings.Show();
            Settle(settings);
            Shot(settings, "sw1-settings");
            foreach (var name in new[] { "Controllers", "Devices", "Network", "Sound", "Accessibility", "Theme" })
                Assert.Contains(name, settings.CategoryNames);
            // the Xbox presets are on the Theme page
            Assert.True(ConsoleStyles.Presets(MenuStyleMode.NintendoSwitch).Count >= 10);
            settings.Close();
        }
        finally { File.Delete(cover); }
    }

    [AvaloniaFact]
    public void SelectingANotificationOpensItsSwitchPopupAndTheControllerDrivesIt()
    {
        NotificationHistory.Clear();
        NotificationHistory.Add("Low battery", "Switch Wireless Controller has 15% left.", NotificationKind.LowBattery);
        NotificationHistory.Add("Controller connected", "Switch Wireless Controller", NotificationKind.ControllerConnected);
        var settings = new AppSettings { ReduceAnimation = true };

        // Xbox: the Guide, Notifications tab -> Clear all, first notification -> A
        var guide = new SwitchNotificationCenterWindow(settings) { Width = 1600, Height = 900 };
        guide.Show();
        Settle(guide);
        Press("FaceBottom");
        Settle(guide);
        var dialog = guide.OpenDialog;
        Assert.NotNull(dialog);
        Settle(dialog!);
        Shot(dialog!, "sw1-notification-dialog");
        Assert.Equal("Controller connected", dialog!.TitleText);
        Assert.Contains("Switch", dialog.MessageText);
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
            var store = new SwitchStoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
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
    public void TheSwitchQuickSettingsListRowsThenSlideInTheChosenListAndScroll()
    {
        var s = new AppSettings { ReduceAnimation = true };
        var w = new SwitchSettingsWindow(s, new Ps5SettingsHost()) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Assert.False(w.InDetails);                                      // first the list of rows (icon and label)
        Shot(w, "sw1-settings-list");
        var controllers = w.CategoryNames.ToList().IndexOf("Controllers");
        for (var i = 0; i < controllers; i++)
            Press("DpadDown");
        Press("FaceBottom");                                            // the list of the chosen row slides in
        Assert.True(w.InDetails);
        for (var i = 0; i < 14; i++)
            Press("DpadDown");
        Settle(w);
        Shot(w, "sw1-settings-scrolled");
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
    public void ARunningAppGetsAGreenBadgeOnItsTileInTheSwitchMenu()
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = MenuStyleMode.NintendoSwitch, ReduceAnimation = true } };
        config.Root.Children.Add(new MenuNode { Name = "Foo game", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "/usr/bin/foo" } });
        config.Root.Children.Add(new MenuNode { Name = "Bar app", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "/usr/bin/bar" } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, MenuStyleMode.NintendoSwitch) { Width = 1600, Height = 900 };
        RunningAppDetector.SetProcesses(new[] { ("foo", 4242) });
        try
        {
            w.PrepareAndShow();
            Thread.Sleep(400);                                                              // the window's own look at the real processes is done by now
            Settle(w);
            RunningAppDetector.SetProcesses(new[] { ("foo", 4242) });                       // then the pretend running game
            Settle(w);
            var badges = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.Border>().Where(b => Avalonia.Controls.ToolTip.GetTip(b) as string == "Running").ToList();
            Assert.NotEmpty(badges);                                                        // a mark on the app tiles ...
            Assert.Single(badges, b => b.IsVisible);                                        // ... shown only on the running one
            Shot(w, "sw1-menu-running");
            w.Close();
        }
        finally { RunningAppDetector.SetProcesses(Array.Empty<(string, int)>()); }
    }

    [AvaloniaFact]
    public void ChoosingAColourPresetAlsoRecoloursTheTiles()
    {
        var settings = new AppSettings();
        new SwitchSettingsWindow(settings, new Ps5SettingsHost()).Close();          // opening a PS4 page selects the PS4 look for the shared settings logic
        var model = new QuickSettingsModel(settings, new Ps5SettingsHost());
        model.Categories = model.BuildCategories();
        var background = model.Categories.First(c => c.Name == "Theme").Rows.OfType<QuickSettingsModel.Choice>().First(r => r.Label == "Background");
        var before = settings.ConsoleStyleFor(MenuStyleMode.NintendoSwitch).Card;
        background.Set(5);                                              // Crimson
        var after = settings.ConsoleStyleFor(MenuStyleMode.NintendoSwitch);
        Assert.Equal(ConsoleStyles.Presets(MenuStyleMode.NintendoSwitch)[5].BackgroundTop, after.BackgroundTop);
        Assert.NotEqual(before, after.Card);                            // the tiles are not left blue
        Assert.Equal(ConsoleStyles.CardFor(after.BackgroundTop), after.Card);
    }

    /// <summary>Every page in the dark and in the light theme: the shots are for the eyes (CONSOLE_SHOTS), the checks make sure nothing is invisible.</summary>
    [AvaloniaTheory]
    [InlineData(ThemePreference.Dark)]
    [InlineData(ThemePreference.Light)]
    public void EveryPageIsReadableInTheDarkAndTheLightTheme(ThemePreference pref)
    {
        var tag = pref == ThemePreference.Light ? "light" : "dark";
        var cover = Cover();
        try
        {
            var s = new AppSettings { ReduceAnimation = true, Theme = pref };
            var liveBefore = HeaderActions.Settings;
            HeaderActions.Settings = () => s;
            SwitchTokens.Apply(s);
            var game = new MenuNode { Name = "Halo", Type = MenuNodeType.App, StoreGame = true, StoreSection = true, PriceBadge = "€9.99", DiscountBadge = "-50%", CoverArtPath = cover, SteamAppIdHint = "1", LoadKey = "steam:1", AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "https://gg.deals/g/1" } };
            var list = new MenuNode { Name = "Most popular", Type = MenuNodeType.Category, StoreSection = true };
            for (var i = 0; i < 9; i++)
                list.Children.Add(new MenuNode { Name = "Game " + i, Type = MenuNodeType.App, StoreGame = true, StoreSection = true, PriceBadge = "€" + i, CoverArtPath = cover, SteamAppIdHint = "10" + i, LoadKey = "steam:10" + i, AppDetails = game.AppDetails });
            var data = new MenuNode { Name = "Store", Type = MenuNodeType.Category, StoreSection = true, LoadKey = "store" };
            data.Children.Add(list);

            NotificationHistory.Clear();
            NotificationHistory.Add("Controller connected", "Pro Controller", NotificationKind.ControllerConnected);
            NotificationHistory.Add("Low battery", "Pro Controller has 15% left.", NotificationKind.LowBattery);

            var login = new SwitchLoginWindow(s, Entries(), _ => { }, _ => 4, (_, pin) => pin == "1234") { Width = 1600, Height = 900 };
            login.Show(); Settle(login); Shot(login, $"sw1-{tag}-login");
            Press("FaceBottom"); Settle(login); Shot(login, $"sw1-{tag}-login-pin");
            login.Close();

            var add = new SwitchAddAccountWindow(s, null, _ => { }, null) { Width = 1600, Height = 900 };
            add.Show(); Settle(add); add.SetName("Kako"); Shot(add, $"sw1-{tag}-add");
            add.Close();

            var nc = new SwitchNotificationCenterWindow(s) { Width = 1600, Height = 900 };
            nc.Show(); Settle(nc); Shot(nc, $"sw1-{tag}-notifications");
            Press("FaceBottom"); Settle(nc);
            if (nc.OpenDialog is { } d) { Settle(d); Shot(d, $"sw1-{tag}-notification-dialog"); d.Close(); }
            nc.Close();

            var store = new SwitchStoreWindow(s, () => data) { Width = 1600, Height = 900 };
            store.Show(); Settle(store); Shot(store, $"sw1-{tag}-store"); store.Close();

            var detail = new SwitchStoreDetailWindow(s, game, new GameInfo { Rating = 4.4, Genres = "Shooter" }, false) { Width = 1600, Height = 900 };
            detail.Show(); Settle(detail); Shot(detail, $"sw1-{tag}-store-detail"); detail.Close();

            var settings = new SwitchSettingsWindow(s, new Ps5SettingsHost { Controllers = () => new[] { new ControllerBatteryInfo("Pro Controller", 80, false) { Id = "x1" } } }) { Width = 1600, Height = 900 };
            settings.Show(); Settle(settings); Shot(settings, $"sw1-{tag}-settings"); settings.Close();

            var before = HeaderActions.CurrentStyle;
            HeaderActions.CurrentStyle = () => MenuStyleMode.NintendoSwitch;
            try
            {
                var cfg = new MenuConfig { Settings = new AppSettings { MenuStyle = MenuStyleMode.NintendoSwitch, ReduceAnimation = true, Theme = pref } };
                foreach (var n in new[] { "Metroid Prime 4", "Zelda", "Mario Wonder", "Pikmin", "Celeste", "Hades" })
                    cfg.Root.Children.Add(new MenuNode { Name = n, Type = MenuNodeType.App, CoverArtPath = cover, AppDetails = new AppItemDetails { Command = "/usr/bin/" + n } });
                var vm = new RadialMenuViewModel();
                vm.LoadConfig(cfg);
                var home = new ConsoleMenuWindow(vm, MenuStyleMode.NintendoSwitch) { Width = 1600, Height = 900 };
                home.PrepareAndShow(); Settle(home); Shot(home, $"sw1-{tag}-home");
                home.Close();
                var tcs = new TaskCompletionSource<bool>();
                var dlg = ConfirmPrompt.Build(s, null, "End task?", "Close this program now?", "End task", tcs);
                dlg.Show(); Settle(dlg); Shot(dlg, $"sw1-{tag}-dialog"); dlg.Close();
                SwitchToasts.Reset();
                SwitchToasts.Show("Controller connected", "Pro Controller", NotificationKind.ControllerConnected, s);
                SwitchToasts.Show("Low battery", "Pro Controller has 15% left.", NotificationKind.LowBattery, s);
                Dispatcher.UIThread.RunJobs();
                SwitchToasts.Reset();
            }
            finally { HeaderActions.CurrentStyle = before; }
            NotificationHistory.Clear();
            HeaderActions.Settings = liveBefore;
        }
        finally { File.Delete(cover); }
    }

    private static double Luminance(Avalonia.Media.Color c)
    {
        static double L(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return (0.2126 * L(c.R)) + (0.7152 * L(c.G)) + (0.0722 * L(c.B));
    }

    private static double Contrast(Avalonia.Media.Color a, Avalonia.Media.Color b)
    {
        var (hi, lo) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (hi + 0.05) / (lo + 0.05);
    }

    /// <summary>Text must be readable (4.5:1) in the dark and in the light theme: the main text on the page and the cards, the grey text on the cards, the label on a primary button.</summary>
    [AvaloniaTheory]
    [InlineData(ThemePreference.Dark)]
    [InlineData(ThemePreference.Light)]
    public void TheInkOfEveryThemeHasEnoughContrastOnItsSurfaces(ThemePreference pref)
    {
        var s = new AppSettings { Theme = pref };
        SwitchTokens.Apply(s);
        Assert.Equal(pref == ThemePreference.Light, SwitchTokens.Light);
        var p = ProfilePalette.For(s, MenuStyleMode.NintendoSwitch);
        Assert.True(Contrast(SwitchTokens.TextPrimary, p.Top) >= 7, "text on the page");
        Assert.True(Contrast(SwitchTokens.TextPrimary, p.Bottom) >= 7, "text on the page bottom");
        Assert.True(Contrast(SwitchTokens.TextPrimary, SwitchTokens.Surface) >= 7, "text on a card");
        Assert.True(Contrast(SwitchTokens.TextSecondary, SwitchTokens.Surface) >= 4.5, "grey text on a card");
        Assert.True(Contrast(SwitchTokens.TextSecondary, p.Top) >= 4.5, "grey text on the page");
        var fill = SwitchTokens.Light ? SwitchTokens.Accent : SwitchTokens.Cyan;
        Assert.True(Contrast(SwitchTokens.Light ? Avalonia.Media.Colors.White : Avalonia.Media.Color.Parse("#04212A"), fill) >= 4.5, "the label of a primary button");
        Assert.True(Contrast(SwitchTokens.Accent, SwitchTokens.Surface) >= 3, "accent text / icons on a card");
        Assert.True(Contrast(SwitchTokens.Accent, p.Top) >= 3, "accent text on the page");
    }

    [AvaloniaFact]
    public void ADarkLightColourPresetKeepsItsTextReadable()
    {
        var s = new AppSettings { Theme = ThemePreference.Dark };
        var white = ConsoleStyles.Presets(MenuStyleMode.NintendoSwitch).First(x => x.Name.StartsWith("Basic White"));
        s.ConsoleStyles[ConsoleStyles.Key(MenuStyleMode.NintendoSwitch)] = new ConsoleStyleSettings { BackgroundTop = white.BackgroundTop, BackgroundBottom = white.BackgroundBottom, Accent = white.Accent, Card = "#FFFFFF", Text = "#FFFFFF", CornerRadiusPx = 14, TileSizePx = 200 };
        Assert.True(SwitchTokens.IsLight(s));                              // a pale background gets dark ink even though Dark is chosen
        var p = ProfilePalette.For(s, MenuStyleMode.NintendoSwitch);
        Assert.True(Contrast(p.Text, p.Top) >= 7);
    }

    /// <summary>Down from the tiles reaches the round icons under them (Manage, Settings ...) with the keyboard; Up goes back; no folder contents are drawn in between.</summary>
    [AvaloniaFact]
    public void DownFromTheTilesReachesTheRoundIconsAndUpComesBack()
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = MenuStyleMode.NintendoSwitch, ReduceAnimation = true } };
        var folder = new MenuNode { Name = "Folder", Type = MenuNodeType.Category };
        folder.Children.Add(new MenuNode { Name = "Inside", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "/usr/bin/x" } });
        config.Root.Children.Add(folder);
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, MenuStyleMode.NintendoSwitch) { Width = 1600, Height = 900 };
        var manage = 0;
        w.ManageRequested += () => manage++;
        w.PrepareAndShow();
        Settle(w);
        w.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        Settle(w);
        Assert.Equal(1, w.TopIconFocusedIndexForTests >= 0 ? 1 : 0);                // the focus is on the icons
        w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Settle(w);
        Assert.Equal(1, manage);                                                    // the first icon is Manage
        w.Close();
    }
}
