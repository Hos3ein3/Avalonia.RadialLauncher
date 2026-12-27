using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.App.Views.XboxOne;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

/// <summary>The Xbox One theme: home, Guide (with the notification list), sign in, toast, dialog and the shared pages in the Xbox look.</summary>
public class XboxOneTests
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
    public void TheControllerButtonsAreTheXboxOnes()
    {
        Assert.Equal("A", XboxOneController.Name("FaceBottom"));
        Assert.Equal("B", XboxOneController.Name("FaceRight"));
        Assert.Equal("X", XboxOneController.Name("FaceLeft"));
        Assert.Equal("Y", XboxOneController.Name("FaceTop"));
        Assert.Equal("View", XboxOneController.Name("Back"));
        Assert.Equal("Menu", XboxOneController.Name("Start"));
        Assert.EndsWith("A-Color.svg", XboxOneController.GlyphFile("FaceBottom"));
        Assert.EndsWith("xbox-Menu.svg", XboxOneController.GlyphFile("Start"));
        Assert.EndsWith("xbox-View.svg", XboxOneController.GlyphFile("Back"));
    }

    [AvaloniaFact]
    public void TheXboxOneNotificationCenterIsOnlyTheListWithClearAllNotTheXboxSeriesTabs()
    {
        NotificationHistory.Clear();
        NotificationHistory.Add("Controller connected", "Xbox Wireless Controller", NotificationKind.ControllerConnected);
        NotificationHistory.Add("Low battery", "Xbox Wireless Controller has 15% left.", NotificationKind.LowBattery);
        NotificationHistory.Add("Old news", "from last week", NotificationKind.Info, DateTime.Now.AddDays(-3));
        var w = new XboxOneGuideWindow(new AppSettings { ReduceAnimation = true }, new XboxOneGuideHost(), 1) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Shot(w, "xb1-guide-notifications");
        Assert.Equal(new[] { "Notifications" }, w.Tabs);                // no Home / Profile tabs: that is the Series X Guide
        Assert.Equal(0, NotificationHistory.UnreadCount);               // opening it reads them
        Assert.Equal(3, w.ItemCount);

        Press("DpadDown");                                              // the first notification
        Press("FaceLeft");                                              // X dismisses it
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, w.ItemCount);
        Press("DpadUp", "FaceBottom");                                  // Clear all, at the top
        Dispatcher.UIThread.RunJobs();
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
        var w = new XboxOneLoginWindow(new AppSettings { ReduceAnimation = true }, Entries(), chosen.Add, _ => 4, (_, pin) => pin == "1234") { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Shot(w, "xb1-login");
        Assert.Equal(0, w.SelectedIndex);
        Press("DpadDown");
        Assert.Equal(1, w.SelectedIndex);
        Press("DpadUp");

        Press("FaceBottom");                                            // Sign in → the PIN step
        Settle(w);
        Assert.True(w.IsPinStage);
        Shot(w, "xb1-login-pin");
        foreach (var d in "9999") w.PressDigit(d.ToString());
        Assert.Equal(1, w.WrongPinCount);
        Assert.Contains("PIN", w.ErrorText);
        Shot(w, "xb1-login-pin-wrong");
        foreach (var d in "1234") w.PressDigit(d.ToString());
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Kako", Assert.Single(chosen).Name);
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void AddAccountWorksWithTheControllerInTheXboxLook()
    {
        AddProfileResult? result = null;
        var w = new XboxOneAddAccountWindow(new AppSettings { ReduceAnimation = true }, null, r => result = r, null) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        w.SetName("Kako");
        Shot(w, "xb1-add-name");
        Press("Start");
        Settle(w);
        Press("DpadRight", "FaceBottom", "Start");
        Settle(w);
        Shot(w, "xb1-add-picture");
        Press("Start");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Kako", result!.Name);
        Assert.True(result.OnlyLook);
    }

    [AvaloniaFact]
    public void ToastsAreDarkCardsAtTheTopCentreStackedThreeHigh()
    {
        XboxOneToasts.Reset();
        var s = new AppSettings { ReduceAnimation = true };
        for (var i = 0; i < 5; i++)
            XboxOneToasts.Show("Controller connected", "Xbox Wireless Controller " + i, NotificationKind.ControllerConnected, s);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, XboxOneToasts.VisibleCount);
        Assert.Equal(2, XboxOneToasts.QueuedCount);
        XboxOneToasts.Reset();
    }

    [AvaloniaFact]
    public void DialogsAreDarkGreyPanelsWithSquareCornersAndFlatButtons()
    {
        var before = HeaderActions.CurrentStyle;
        try
        {
            HeaderActions.CurrentStyle = () => MenuStyleMode.XboxOne;
            var tcs = new TaskCompletionSource<bool>();
            var w = ConfirmPrompt.Build(new AppSettings { ReduceAnimation = true }, null, "End task?", "Close this program now?", "End task", tcs);
            w.Show();
            Settle(w);
            Shot(w, "xb1-dialog");
            var card = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.Border>().First(b => b.CornerRadius.TopLeft == 0 && b.Width > 400 && b.Background is Avalonia.Media.SolidColorBrush { Color.R: 45 });
            Assert.Equal(0, card.CornerRadius.TopLeft);
            Assert.True(((Avalonia.Media.SolidColorBrush)w.Background!).Color.A >= 153);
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

            var store = new XboxOneStoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
            store.Show();
            Settle(store);
            Shot(store, "xb1-store");
            Assert.Equal(new[] { "Featured", "Most popular" }, store.TabNames);
            store.Close();

            var detail = new XboxOneStoreDetailWindow(new AppSettings { ReduceAnimation = true }, game, new GameInfo { Rating = 4.4, Genres = "Shooter" }, false) { Width = 1600, Height = 900 };
            detail.Show();
            Settle(detail);
            Shot(detail, "xb1-store-detail");
            detail.Close();

            var s = new AppSettings { ReduceAnimation = true };
            var settings = new XboxOneSettingsWindow(s, new Ps5SettingsHost { Controllers = () => new[] { new ControllerBatteryInfo("Xbox Wireless Controller", 80, false) { Id = "x1" } } }) { Width = 1600, Height = 900 };
            settings.Show();
            Settle(settings);
            Shot(settings, "xb1-settings");
            foreach (var name in new[] { "Controllers", "Devices", "Network", "Sound", "Accessibility", "Theme" })
                Assert.Contains(name, settings.CategoryNames);
            // the Xbox presets are on the Theme page
            Assert.True(ConsoleStyles.Presets(MenuStyleMode.XboxOne).Count >= 10);
            settings.Close();
        }
        finally { File.Delete(cover); }
    }

    [AvaloniaFact]
    public void SelectingANotificationOpensItsPopupInBothThemesAndTheControllerDrivesIt()
    {
        NotificationHistory.Clear();
        NotificationHistory.Add("Low battery", "Xbox Wireless Controller has 15% left.", NotificationKind.LowBattery);
        NotificationHistory.Add("Controller connected", "Xbox Wireless Controller", NotificationKind.ControllerConnected);
        var settings = new AppSettings { ReduceAnimation = true };

        // Xbox: the Guide, Notifications tab -> Clear all, first notification -> A
        var guide = new XboxOneGuideWindow(settings, new XboxOneGuideHost(), 1) { Width = 1600, Height = 900 };
        guide.Show();
        Settle(guide);
        Press("DpadDown", "FaceBottom");
        Settle(guide);
        var dialog = guide.OpenDialog;
        Assert.NotNull(dialog);
        Settle(dialog!);
        Shot(dialog!, "xb1-notification-dialog");
        Assert.Equal("Controller connected", dialog!.TitleText);
        Assert.Contains("Xbox Wireless", dialog.MessageText);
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

        // PS5: the Notification Center row opens the same kind of popup
        var center = new Ps5NotificationCenterWindow(settings) { Width = 1600, Height = 900 };
        center.Show();
        Settle(center);
        Press("DpadDown", "FaceBottom");
        Settle(center);
        var ps5 = center.OpenDialog;
        Assert.NotNull(ps5);
        Settle(ps5!);
        Shot(ps5!, "ps5-notification-dialog");
        Assert.Equal("Low battery", ps5!.TitleText);
        Press("DpadRight", "FaceBottom");                               // Close
        Dispatcher.UIThread.RunJobs();
        Assert.False(ps5.IsVisible);
        Assert.Single(NotificationHistory.Items);
        center.Close();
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
            var store = new XboxOneStoreWindow(new AppSettings { ReduceAnimation = true }, () => data) { Width = 1600, Height = 900 };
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
    public void TheXboxOneQuickSettingsScrollToTheLastOptionsAndKeepLongLabelsWhole()
    {
        var s = new AppSettings { ReduceAnimation = true };
        var w = new XboxOneSettingsWindow(s, new Ps5SettingsHost()) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        var sound = w.CategoryNames.ToList().IndexOf("Controllers");
        for (var i = 0; i < sound; i++)
            Press("DpadDown");
        Press("FaceBottom");                                            // into the options
        Assert.True(w.InDetails);
        for (var i = 0; i < 12; i++)
            Press("DpadDown");
        Settle(w);
        Shot(w, "xb1-settings-scrolled");
        Assert.True(w.ScrollOffset < -50, "scroll " + w.ScrollOffset);
        // a slider's label is not squeezed into a narrow column: it is on its own line, over the slider
        var labels = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.TextBlock>().Where(t => t.Text is { Length: > 12 } && t.Bounds.Width > 0);
        Assert.All(labels.Where(t => t.FontSize >= 26 && t.Text!.Contains(' ')), t => Assert.True(t.Bounds.Height < 80, t.Text + " is " + t.Bounds.Height));
        w.Close();
    }

    [Fact]
    public void PromptsNameTheRealInputNotAnAssumedController()
    {
        InputDeviceTracker.NotifyKeyboardOrMouse();
        Assert.Equal("Enter", InputPrompts.Name("FaceBottom"));         // no controller yet: the key, not "A"
        Assert.Equal("Press Enter", InputPrompts.Press("FaceBottom"));
        Assert.Equal("Esc", InputPrompts.Name("FaceRight"));
        Assert.Equal("A", InputPrompts.PadName(ControllerButtonLabels.Family.Xbox, "FaceBottom"));
        Assert.Equal("Cross", InputPrompts.PadName(ControllerButtonLabels.Family.PlayStation, "FaceBottom"));
        Assert.Equal("Circle", InputPrompts.PadName(ControllerButtonLabels.Family.PlayStation, "FaceRight"));
        Assert.Equal("Options", InputPrompts.PadName(ControllerButtonLabels.Family.PlayStation, "Start"));
    }

    [AvaloniaFact]
    public void ARunningAppGetsAGreenBadgeOnItsTileInTheXboxOneMenu()
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = MenuStyleMode.XboxOne, ReduceAnimation = true } };
        config.Root.Children.Add(new MenuNode { Name = "Foo game", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "/usr/bin/foo" } });
        config.Root.Children.Add(new MenuNode { Name = "Bar app", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "/usr/bin/bar" } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, MenuStyleMode.XboxOne) { Width = 1600, Height = 900 };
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
            Shot(w, "xb1-menu-running");
            w.Close();
        }
        finally { RunningAppDetector.SetProcesses(Array.Empty<(string, int)>()); }
    }
}
