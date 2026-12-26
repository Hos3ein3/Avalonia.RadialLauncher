using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public class ProfileFeatureTests
{
    [Fact]
    public void EachProfileDecidesWhetherItChangesTheMenuAndTheLook()
    {
        var s = new AppSettings { ContextProfilesChangeMenu = true, ContextProfilesChangeTheme = true };

        // the scenario: two people share one menu but have their own menu style
        var kako = new MenuProfile { Name = "Kako", ChangeMenu = ProfileChange.No, ChangeTheme = ProfileChange.Yes, MenuStyleOverride = MenuStyleMode.PlayStation5 };
        var lop = new MenuProfile { Name = "Lop Konjedi", ChangeMenu = ProfileChange.No, ChangeTheme = ProfileChange.Yes, MenuStyleOverride = MenuStyleMode.XboxOne };
        Assert.Equal(new ProfileEffects(false, true, MenuStyleMode.PlayStation5), ProfileEffects.Resolve(s, kako));
        Assert.Equal(new ProfileEffects(false, true, MenuStyleMode.XboxOne), ProfileEffects.Resolve(s, lop));

        // "same as the general switch" follows the two switches; a style only applies when the look may change
        var follow = new MenuProfile { MenuStyleOverride = MenuStyleMode.Spotlight };
        Assert.Equal(new ProfileEffects(true, true, MenuStyleMode.Spotlight), ProfileEffects.Resolve(s, follow));
        s.ContextProfilesChangeTheme = false;
        Assert.Equal(new ProfileEffects(true, false, null), ProfileEffects.Resolve(s, follow));
        Assert.Equal(new ProfileEffects(false, false, null), ProfileEffects.Resolve(s, null));
        Assert.Equal(MenuStyleMode.PlayStation5, ProfileEffects.Resolve(s, kako).StyleOverride);   // the profile itself says yes

        var copy = kako.Clone();
        Assert.Equal(MenuStyleMode.PlayStation5, copy.MenuStyleOverride);
        Assert.Equal(ProfileChange.No, copy.ChangeMenu);
    }

    [Fact]
    public void TheMenuStyleOfAProfileChangesTheMenuWithoutTouchingTheSavedSettings()
    {
        var config = new MenuConfig();
        config.Settings.MenuStyle = MenuStyleMode.PlayStation5;
        var vm = new App.ViewModels.RadialMenuViewModel { StyleOverride = MenuStyleMode.XboxOne };
        vm.LoadConfig(config);
        Assert.Equal(MenuStyleMode.XboxOne, vm.Settings.MenuStyle);
        Assert.Equal(MenuStyleMode.PlayStation5, config.Settings.MenuStyle);        // the saved style is untouched
    }

    [Fact]
    public void TheTwoNewBuiltInMenusAppearWhenSwitchedOnAndFollowTheirPlaceInTheMenu()
    {
        Assert.Contains(SystemCategoryCatalog.All, e => e.Key == "connected" && e.Name == "Connected devices");
        Assert.Contains(SystemCategoryCatalog.All, e => e.Key == "profile");
        Assert.Equal(SystemCategoryCatalog.All.Count, SystemCategoryCatalog.All.Select(e => e.Id).Distinct().Count());

        var config = new MenuConfig();
        config.Settings.ShowConnectedDevices = config.Settings.ShowGalleryMenu = true;
        foreach (var key in new[] { "gallery", "connected" })
            config.Root.Children.Add(SystemCategoryCatalog.CreatePlaceholder(SystemCategoryCatalog.All.First(e => e.Key == key)));
        MenuNode Cat(string name) => new() { Name = name, Type = MenuNodeType.Category, IsEnabled = true, Children = { new MenuNode { Name = "x", Type = MenuNodeType.App, IsEnabled = true, AppDetails = new AppItemDetails { LaunchType = LaunchType.EndTask } } } };
        var vm = new App.ViewModels.RadialMenuViewModel { ConnectedDevicesProvider = () => Cat("Connected devices"), GalleryProvider = () => Cat("Gallery") };
        vm.LoadConfig(config);
        var order = vm.OpenRingCategories[0].Children.Select(c => SystemCategoryCatalog.Find(c.Id)?.Key).Where(k => k is not null).ToList();
        Assert.Equal(new[] { "gallery", "connected" }, order);                       // the order the user chose in the Menu editor

        config.Settings.ShowConnectedDevices = false;
        vm.LoadConfig(config);
        Assert.DoesNotContain(vm.OpenRingCategories[0].Children, c => c.Id == SystemCategoryCatalog.All.First(e => e.Key == "connected").Id);
    }

    [Fact]
    public void BatteryRowsReadWellAndPeripheralsComeFromTheOs()
    {
        Assert.Equal("DualSense — 82% · charging", AppCoordinator.BatteryText("DualSense", 82, true));
        Assert.Equal("Mouse — 40%", AppCoordinator.BatteryText("Mouse", 40, false));
        Assert.Equal("Pad — connected", AppCoordinator.BatteryText("Pad", null, false));

        var root = Path.Combine(Path.GetTempPath(), "rl-power-" + Guid.NewGuid().ToString("N"));
        try
        {
            void Supply(string dir, string scope, string name, string cap, string status)
            {
                var d = Path.Combine(root, dir);
                Directory.CreateDirectory(d);
                File.WriteAllText(Path.Combine(d, "scope"), scope);
                File.WriteAllText(Path.Combine(d, "model_name"), name);
                File.WriteAllText(Path.Combine(d, "capacity"), cap);
                File.WriteAllText(Path.Combine(d, "status"), status);
            }

            Supply("BAT0", "System", "Laptop", "90", "Discharging");                     // the computer itself is not a peripheral
            Supply("hid-1", "Device", "MX Master 3", "64", "Discharging");
            Supply("hid-2", "Device", "Wireless Keyboard", "12", "Charging");
            Supply("hid-3", "Device", "DualSense Wireless Controller", "80", "Discharging");   // already listed as a controller
            var list = BatteryStatusService.ReadPeripherals(new[] { new ControllerBatteryInfo("DualSense Wireless Controller", 80, false) }, root);
            Assert.Equal(2, list.Count);
            Assert.Contains(list, d => d.Name == "MX Master 3" && d.BatteryPercent == 64 && !d.IsCharging);
            Assert.Contains(list, d => d.Name == "Wireless Keyboard" && d.IsCharging);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    [Fact]
    public void ProfilePicturesAreCopiedIntoOurFolderAndOnlyOurCopiesAreDeleted()
    {
        var dataDir = Path.Combine(Path.GetTempPath(), "rl-avatar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        try
        {
            var platform = new FakePlatform(dataDir);
            var source = Path.Combine(dataDir, "me.png");
            File.WriteAllBytes(source, new byte[] { 1, 2, 3 });
            var id = Guid.NewGuid();
            var copy = ProfilePictureStore.Import(platform, id, source)!;
            Assert.True(File.Exists(copy));
            Assert.StartsWith(Path.GetFullPath(ProfilePictureStore.Directory(platform)), Path.GetFullPath(copy));
            ProfilePictureStore.Delete(platform, source);                                  // the user's original is never deleted
            Assert.True(File.Exists(source));
            ProfilePictureStore.Delete(platform, copy);
            Assert.False(File.Exists(copy));
        }
        finally { Directory.Delete(dataDir, true); }
    }

    private sealed class FakePlatform(string dir) : IPlatformService
    {
        public bool IsWindows => false;
        public bool IsLinux => true;
        public bool IsMacOS => false;
        public bool IsRunningInFlatpak => false;
        public string GetAppDataDirectory() => dir;
        public string GetConfigFilePath() => Path.Combine(dir, "menu.json");
        public string GetLogsDirectory() => Path.Combine(dir, "logs");
        public string GetRuntimeDirectory() => dir;
        public (int X, int Y)? TryGetCursorPosition() => null;
        public bool TrySnapCursorTo(int x, int y) => false;
    }
}

public class ProfilePickerTests
{
    private static List<ProfilePickerEntry> Entries(string? imagePath = null) => new()
    {
        new(ProfileEntryKind.User, Guid.NewGuid().ToString(), "Kako", imagePath, true, "User"),
        new(ProfileEntryKind.User, Guid.NewGuid().ToString(), "Lop Konjedi", null, false, "User"),
        new(ProfileEntryKind.Automatic, "", "Automatic", null, false, "Chosen by context"),
        new(ProfileEntryKind.Look, Guid.NewGuid().ToString(), "Night", null, false, "Look: Xbox One"),
        new(ProfileEntryKind.AddNew, "", "Add profile", null, false, "Create a new profile"),
    };

    [AvaloniaFact]
    public void EveryThemeHasAProfilePageThatWorksWithTheController()
    {
        var layouts = new HashSet<ProfilePageLayout>();
        foreach (var style in Enum.GetValues<MenuStyleMode>().Where(s => s != MenuStyleMode.Auto))
        {
            var chosen = new List<ProfilePickerEntry>();
            var w = new ProfilePickerWindow(new AppSettings(), style, Entries(), chosen.Add) { Width = 1600, Height = 900 };
            layouts.Add(w.Layout);
            w.Show();
            for (var i = 0; i < 2; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            Assert.Equal(0, w.SelectedIndex);                       // starts on the profile in use

            DialogOverlay.HandleButton("DpadRight");                // Sidebar lists move with up / down, but left / right also works
            DialogOverlay.HandleButton("DpadDown");
            Assert.True(w.SelectedIndex is 1 or 2, $"{style}: {w.SelectedIndex}");
            DialogOverlay.HandleButton("DpadLeft");
            DialogOverlay.HandleButton("DpadUp");
            Assert.Equal(0, w.SelectedIndex);
            DialogOverlay.HandleButton("DpadRight");
            DialogOverlay.HandleButton("FaceBottom");               // A chooses and closes
            Dispatcher.UIThread.RunJobs();
            Assert.Single(chosen);
            Assert.False(w.IsVisible);
            Assert.Equal("Lop Konjedi", chosen[0].Name);

            var b = new ProfilePickerWindow(new AppSettings(), style, Entries(), _ => throw new InvalidOperationException("B must not choose")) { Width = 1600, Height = 900 };
            b.Show();
            Dispatcher.UIThread.RunJobs();
            DialogOverlay.HandleButton("FaceRight");                // B closes without choosing
            Dispatcher.UIThread.RunJobs();
            Assert.False(b.IsVisible);
        }

        Assert.Equal(Enum.GetValues<ProfilePageLayout>().Length, layouts.Count);    // every layout is used by some theme
    }

    [AvaloniaFact]
    public void TheProfilePageMatchesItsThemeAndShowsUserPictures()
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        var png = Path.Combine(Path.GetTempPath(), "rl-me-" + Guid.NewGuid().ToString("N") + ".png");
        using (var bmp = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(64, 64), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul))
            bmp.Save(png);
        try
        {
            foreach (var style in new[] { MenuStyleMode.PlayStation5, MenuStyleMode.XboxOne, MenuStyleMode.PlayStation3, MenuStyleMode.SteamBigPicture, MenuStyleMode.XboxApp, MenuStyleMode.Radial })
            {
                var w = new ProfilePickerWindow(new AppSettings(), style, Entries(png), _ => { }) { Width = 1600, Height = 900 };
                w.Show();
                for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
                if (!string.IsNullOrEmpty(dir))
                    w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"profile-{style}.png"));
                w.Close();
            }
        }
        finally { File.Delete(png); }
    }
}

public class AddProfileEntryTests
{
    [AvaloniaFact]
    public void EveryThemesProfilePageEndsWithAnAddProfileCardThatTheControllerCanChoose()
    {
        foreach (var style in new[] { MenuStyleMode.PlayStation5, MenuStyleMode.XboxOne, MenuStyleMode.Radial, MenuStyleMode.SteamBigPicture, MenuStyleMode.XboxApp, MenuStyleMode.PlayStation3 })
        {
            var entries = new List<ProfilePickerEntry>
            {
                new(ProfileEntryKind.User, Guid.NewGuid().ToString(), "Kako", null, true, "User"),
                new(ProfileEntryKind.AddNew, "", "Add profile", null, false, "Create a new profile"),
            };
            var chosen = new List<ProfilePickerEntry>();
            var w = new ProfilePickerWindow(new AppSettings(), style, entries, chosen.Add) { Width = 1600, Height = 900 };
            w.Show();
            for (var i = 0; i < 2; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            DialogOverlay.HandleButton("DpadRight");
            DialogOverlay.HandleButton("DpadDown");
            if (w.SelectedIndex != 1)
                DialogOverlay.HandleButton("DpadRight");
            Assert.Equal(1, w.SelectedIndex);
            DialogOverlay.HandleButton("FaceBottom");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(ProfileEntryKind.AddNew, Assert.Single(chosen).Kind);
        }
    }
}

public class AddProfilePageTests
{
    [AvaloniaFact]
    public void TheBuiltInPicturesAreThereAndThePageCreatesAProfileWithAChosenPicture()
    {
        Assert.True(ProfilePictureStore.DefaultAvatars().Count >= 25);

        AddProfileResult? result = null;
        var cancelled = 0;
        var w = new AddProfileWindow(new AppSettings(), MenuStyleMode.PlayStation5, null, r => result = r, () => cancelled++) { Width = 1600, Height = 900 };
        w.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.True(w.DefaultPictureButtons.Count >= 25);

        w.Submit();                                                              // no name yet: nothing is created
        Assert.Null(result);
        Assert.True(w.IsVisible);

        w.NameBox.Text = "Lop Konjedi";
        w.LookOption.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Assert.True(w.LookOption.IsChecked);
        Assert.False(w.OwnOption.IsChecked);
        w.ChooseDefault(w.DefaultPictureButtons.ElementAt(3));
        w.Submit();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Lop Konjedi", result!.Name);
        Assert.True(result.OnlyLook);
        Assert.NotNull(result.DefaultPicture);
        Assert.Equal(0, cancelled);
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void BCancelsAndReturnsToTheProfilePage()
    {
        var cancelled = 0;
        var w = new AddProfileWindow(new AppSettings(), MenuStyleMode.XboxOne, null, _ => { }, () => cancelled++) { Width = 1600, Height = 900 };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        DialogOverlay.HandleButton("FaceRight");
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
        Assert.Equal(1, cancelled);
    }

    [AvaloniaFact]
    public void TheHintsShowKeyboardKeysOrTheConnectedControllersButtons()
    {
        var bar = new RadialLauncher.App.Controls.PageHintsBar();
        bar.Set(new RadialLauncher.App.Controls.PageHintsBar.Hint("Select", "Enter", "FaceBottom"), new RadialLauncher.App.Controls.PageHintsBar.Hint("Close", "Esc", "FaceRight"));
        var win = new Window { Content = bar };
        win.Show();
        InputDeviceTracker.NotifyKeyboardOrMouse();
        Dispatcher.UIThread.RunJobs();
        Assert.False(bar.ShowsController);
        Assert.Contains(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(bar).OfType<TextBlock>(), t => t.Text == "Enter");
        Assert.Empty(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(bar).OfType<RadialLauncher.App.Controls.ControllerButtonGlyph>());

        InputDeviceTracker.NotifyGamepad("PS5", new List<ControllerBatteryInfo> { new("DualSense Wireless Controller", 80, false) });   // a PlayStation pad is pressed
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
        Assert.True(bar.ShowsController);
        var glyphs = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(bar).OfType<RadialLauncher.App.Controls.ControllerButtonGlyph>().ToList();
        Assert.Equal(2, glyphs.Count);
        Assert.All(glyphs, g => Assert.Equal(ControllerButtonLabels.Family.PlayStation, g.Family));     // Cross / Circle, not A / B
        Assert.DoesNotContain(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(bar).OfType<TextBlock>(), t => t.Text == "Enter");

        InputDeviceTracker.NotifyKeyboardOrMouse();
        win.Close();
    }

    [AvaloniaFact]
    public void RenderPagesWhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        foreach (var style in new[] { MenuStyleMode.PlayStation5, MenuStyleMode.XboxOne })
        {
            var w = new AddProfileWindow(new AppSettings(), style, null, _ => { }, null) { Width = 1600, Height = 900 };
            w.Show();
            w.NameBox.Text = "Kako";
            w.ChooseDefault(w.DefaultPictureButtons.ElementAt(5));
            for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"addprofile-{style}.png"));
            w.Close();
        }
    }
}

public class AvatarCatalogTests
{
    [Fact]
    public void AtLeastOneHundredDistinctBuiltInPicturesAndNoTwoAreTheSameImage()
    {
        var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RadialLauncher.App", "Assets", "Avatars"));
        var files = Directory.GetFiles(dir, "*.png");
        Assert.True(files.Length >= 100, $"{files.Length} pictures");
        var hashes = files.Select(f => Convert.ToHexString(System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(f)))).ToList();
        Assert.Equal(hashes.Count, hashes.Distinct().Count());                                    // no duplicate images
        Assert.Equal(files.Length, files.Select(f => Path.GetFileNameWithoutExtension(f).ToLowerInvariant()).Distinct().Count());   // nor duplicate names
    }

    [AvaloniaFact]
    public void TheChangePicturePromptReturnsABuiltInPictureOrRemoves()
    {
        var task = AvatarPickerWindow.ShowAsync(null, new AppSettings(), canRemove: true);
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
        var dialog = DialogOverlay.Top!;
        var buttons = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<Button>().ToList();
        Assert.True(buttons.Count(b => b.Width == 76) >= 100);                                     // every built-in picture is offered
        Assert.Contains(buttons, b => (b.Content as string) == "Upload a picture…");
        var remove = buttons.First(b => (b.Content as string) == "Remove picture");
        remove.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.True(task.IsCompleted);
        Assert.True(task.Result!.Remove);

        var task2 = AvatarPickerWindow.ShowAsync(null, new AppSettings(), canRemove: false);
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
        var d2 = DialogOverlay.Top!;
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(d2).OfType<Button>().First(b => b.Width == 76).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(task2.Result!.Default);

        var task3 = AvatarPickerWindow.ShowAsync(null, new AppSettings(), canRemove: false);
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
        DialogOverlay.HandleButton("FaceRight");                                                   // B cancels
        Dispatcher.UIThread.RunJobs();
        Assert.Null(task3.Result);
    }
}
