using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class HeaderActionTests
{
    private static AppSettings Settings(MenuStyleMode style, bool tm = true, bool profile = true, bool power = true) =>
        new() { MenuStyle = style, ShowResourceMonitor = tm, ShowProfileMenu = profile, ShowPowerMenu = power };

    [Fact]
    public void TaskManagerProfileAndPowerAreButtonsNotCards()
    {
        Assert.True(SystemCategoryCatalog.IsHeaderOnly("monitor"));
        Assert.True(SystemCategoryCatalog.IsHeaderOnly("profile"));
        Assert.True(SystemCategoryCatalog.IsHeaderOnly("power"));
        Assert.False(SystemCategoryCatalog.IsHeaderOnly("gallery"));

        var s = Settings(MenuStyleMode.PlayStation5);
        Assert.All(HeaderActions.All, k => Assert.True(HeaderActions.Visible(s, MenuStyleMode.PlayStation5, k)));
        s.HiddenSystemCategoriesByStyle["PlayStation5"] = new List<string> { "power" };
        Assert.False(HeaderActions.Visible(s, MenuStyleMode.PlayStation5, HeaderActionKind.Power));
        Assert.True(HeaderActions.Visible(s, MenuStyleMode.XboxOne, HeaderActionKind.Power));       // other themes still show it
        Assert.False(HeaderActions.Visible(Settings(MenuStyleMode.Radial, tm: false), MenuStyleMode.Radial, HeaderActionKind.TaskManager));

        // none of the three is added to the menu as a card any more
        var config = new MenuConfig { Settings = s };
        s.ShowPowerMenu = true;
        var vm = new RadialMenuViewModel { TaskManagerProvider = () => new MenuNode { Name = "Task manager", Type = MenuNodeType.Category } };
        vm.LoadConfig(config);
        Assert.DoesNotContain(vm.OpenRingCategories[0].Children, c => SystemCategoryCatalog.Find(c.Id) is { } e && SystemCategoryCatalog.IsHeaderOnly(e.Key));
    }

    [AvaloniaFact]
    public void TheBarShowsTheEnabledButtonsAndRadialAndDockKeepProfileInIt()
    {
        var settings = Settings(MenuStyleMode.Radial);
        HeaderActions.Settings = () => settings;
        HeaderActions.CurrentStyle = () => MenuStyleMode.Radial;
        var invoked = new List<HeaderActionKind>();
        HeaderActions.Invoke = invoked.Add;

        var bar = new HeaderActionsBar();
        var host = new Window { Content = bar };
        host.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, bar.Children.Count);                                          // Task manager, Profile, Power
        bar.IncludeProfile = false;                                                  // every other menu has the picture in the corner
        bar.Rebuild();
        Assert.Equal(2, bar.Children.Count);
        Assert.Null(bar.ButtonFor(HeaderActionKind.Profile));
        bar.ButtonFor(HeaderActionKind.Power)!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(new[] { HeaderActionKind.Power }, invoked);

        settings.ShowPowerMenu = false;
        HeaderActions.NotifyChanged();
        Assert.Single(bar.Children.OfType<Button>().Where(b => b.Tag is HeaderActionKind.TaskManager));
        Assert.Null(bar.ButtonFor(HeaderActionKind.Power));

        var corner = new ProfileCornerButton();
        var host2 = new Window { Content = corner };
        host2.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(corner.IsVisible);
        settings.ShowProfileMenu = false;
        corner.Rebuild();
        Assert.False(corner.IsVisible);
        host.Close();
        host2.Close();
        HeaderActions.Invoke = null;
    }

    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5)]
    [InlineData(MenuStyleMode.XboxOne)]
    [InlineData(MenuStyleMode.PlayStation3)]
    [InlineData(MenuStyleMode.Xbox360)]
    [InlineData(MenuStyleMode.NintendoSwitch2)]
    [InlineData(MenuStyleMode.NintendoSwitch)]
    [InlineData(MenuStyleMode.XboxApp)]
    [InlineData(MenuStyleMode.SteamBigPicture)]
    public void TheUsersPictureInTheCornerCanBeReachedAndChosenWithTheController(MenuStyleMode style)
    {
        var config = new MenuConfig { Settings = Settings(style, tm: false, power: false) };
        foreach (var name in new[] { "Browsers", "Steam", "Spotify" })
            config.Root.Children.Add(new MenuNode { Name = name, Type = MenuNodeType.Category, Children = { new MenuNode { Name = name + " A", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } } } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var invoked = new List<HeaderActionKind>();
        HeaderActions.Settings = () => config.Settings;
        HeaderActions.CurrentStyle = () => style;
        HeaderActions.Invoke = invoked.Add;

        var window = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        window.PrepareAndShow();
        for (var i = 0; i < 4; i++) { System.Threading.Thread.Sleep(60); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

        window.KeyPress(Key.Up, RawInputModifiers.None, PhysicalKey.ArrowUp, null);      // up from the first row reaches the picture
        Dispatcher.UIThread.RunJobs();
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);     // and Enter / A opens the profile page
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[] { HeaderActionKind.Profile }, invoked);
        window.Close();
        HeaderActions.Invoke = null;
    }
}

public class HeaderButtonsReachableTests
{
    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5)]
    [InlineData(MenuStyleMode.Xbox360)]
    [InlineData(MenuStyleMode.NintendoSwitch2)]
    [InlineData(MenuStyleMode.NintendoSwitch)]
    [InlineData(MenuStyleMode.XboxApp)]
    [InlineData(MenuStyleMode.SteamBigPicture)]
    [InlineData(MenuStyleMode.RockstarLauncher)]
    [InlineData(MenuStyleMode.GogGalaxy)]
    [InlineData(MenuStyleMode.EpicGames)]
    [InlineData(MenuStyleMode.UbisoftConnect)]
    [InlineData(MenuStyleMode.EaApp)]
    [InlineData(MenuStyleMode.BattleNet)]
    public void ManageSettingsTaskManagerAndPowerCanBeReachedWithTheKeyboardAndController(MenuStyleMode style)
    {
        var s = new AppSettings { MenuStyle = style, ShowResourceMonitor = true, ShowPowerMenu = true, ShowProfileMenu = false };
        var config = new MenuConfig { Settings = s };
        foreach (var name in new[] { "Browsers", "Steam", "Spotify" })
            config.Root.Children.Add(new MenuNode { Name = name, Type = MenuNodeType.Category, Children = { new MenuNode { Name = name + " A", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } } } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var invoked = new List<HeaderActionKind>();
        HeaderActions.Settings = () => s;
        HeaderActions.CurrentStyle = () => style;
        HeaderActions.Invoke = invoked.Add;
        var window = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        var settingsOpened = false;
        window.SettingsRequested += () => settingsOpened = true;
        window.PrepareAndShow();
        for (var i = 0; i < 4; i++) { System.Threading.Thread.Sleep(60); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

        void Press(Key k, PhysicalKey p) { window.KeyPress(k, RawInputModifiers.None, p, null); Dispatcher.UIThread.RunJobs(); }
        Press(Key.Up, PhysicalKey.ArrowUp);                       // up from the first row: the round buttons (Manage first)
        Press(Key.Right, PhysicalKey.ArrowRight);                 // Settings
        Press(Key.Right, PhysicalKey.ArrowRight);                 // Task manager
        Press(Key.Enter, PhysicalKey.Enter);
        Assert.Equal(new[] { HeaderActionKind.TaskManager }, invoked);
        Press(Key.Right, PhysicalKey.ArrowRight);                 // Power
        Press(Key.Enter, PhysicalKey.Enter);
        Assert.Equal(new[] { HeaderActionKind.TaskManager, HeaderActionKind.Power }, invoked);
        window.Close();
        HeaderActions.Invoke = null;
    }
}

public class ProfileCornerLayoutTests
{
    [AvaloniaFact]
    public void TheUserNameIsNoLongerInTheStatusLineButUnderThePicture()
    {
        InputDeviceTracker.ActiveUserName = "Kako";
        var settings = new AppSettings { ShowProfileMenu = true, MenuStyle = MenuStyleMode.Classic };
        InputDeviceTracker.LatestSettings = settings;
        HeaderActions.Settings = () => settings;
        HeaderActions.CurrentStyle = () => MenuStyleMode.Classic;
        HeaderActions.UserName = () => "Kako";

        var hints = new InputHintsBar();
        var corner = new ProfileCornerButton();
        var win = new Window { Content = new StackPanel { Children = { hints, corner } } };
        win.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }
        var all = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(hints).OfType<TextBlock>().Select(t => t.Text + string.Concat(t.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text) ?? Array.Empty<string>())).ToList();
        Assert.DoesNotContain(all, t => t.Contains("User:") || t.Contains("Kako"));
        var names = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(corner).OfType<TextBlock>().Select(t => t.Text).ToList();
        Assert.Contains("Kako", names);                                  // the profile name sits under the picture
        win.Close();
        InputDeviceTracker.ActiveUserName = string.Empty;
        HeaderActions.UserName = null;
    }

    [Fact]
    public void BackComesBeforeTheProfilePictureAndThereIsNoBackOnHome()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RadialLauncher.App", "Views", "Menus"));
        foreach (var f in new[] { "ClassicMenuWindow", "TileMenuWindow", "SpotlightMenuWindow", "CarouselMenuWindow" })
        {
            var xaml = File.ReadAllText(Path.Combine(root, f + ".axaml"));
            Assert.True(xaml.IndexOf("x:Name=\"BackButton\"", StringComparison.Ordinal) < xaml.IndexOf("ProfileCornerButton", StringComparison.Ordinal), f + ": Back first");
        }

        foreach (var f in new[] { "ClassicMenuWindow", "TileMenuWindow", "CarouselMenuWindow", "SpotlightMenuWindow", "DockMenuWindow" })
            Assert.Contains("BackButton.IsVisible = _vm.CanGoBack", File.ReadAllText(Path.Combine(root, f + ".axaml.cs")));
    }
}

public class CornerShotTests
{
    [AvaloniaFact]
    public void RenderCornerWhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        foreach (var style in new[] { MenuStyleMode.PlayStation5, MenuStyleMode.XboxApp })
        {
            var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style, ShowProfileMenu = true, ShowPowerMenu = true } };
            foreach (var name in new[] { "Browsers", "Steam", "Movies" })
                config.Root.Children.Add(new MenuNode { Name = name, Type = MenuNodeType.Category, Children = { new MenuNode { Name = name + " A", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } } } });
            var vm = new RadialMenuViewModel();
            vm.LoadConfig(config);
            HeaderActions.Settings = () => config.Settings;
            HeaderActions.CurrentStyle = () => style;
            HeaderActions.UserName = () => "Kako";
            var window = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
            window.PrepareAndShow();
            for (var i = 0; i < 4; i++) { System.Threading.Thread.Sleep(60); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"corner-{style}-home.png"));
            vm.NavigateToBreadcrumb(vm.OpenRingCategories[0]);
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            for (var i = 0; i < 4; i++) { System.Threading.Thread.Sleep(60); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"corner-{style}-inside.png"));
            window.Close();
        }
        HeaderActions.UserName = null;
    }
}

public class HeaderOrderTests
{
    [Fact]
    public void NoMenuHasACloseButtonAndTaskManagerAndPowerFollowManageAndSettings()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RadialLauncher.App", "Views", "Menus"));
        var pairs = new[] { ("ClassicMenuWindow", "HdrManageBtn", "HdrSettingsBtn"), ("TileMenuWindow", "HdrManageBtn", "HdrSettingsBtn"), ("SpotlightMenuWindow", "SpotlightManageBtn", "SpotlightSettingsBtn"), ("CarouselMenuWindow", "ManageBtn", "SettingsBtn"), ("DockMenuWindow", "DockManageBtn", "DockSettingsBtn") };
        foreach (var (file, manage, settings) in pairs)
        {
            var xaml = File.ReadAllText(Path.Combine(root, file + ".axaml"));
            Assert.DoesNotContain("CloseBtn", xaml);
            var m = xaml.IndexOf($"x:Name=\"{manage}\"", StringComparison.Ordinal);
            var s = xaml.IndexOf($"x:Name=\"{settings}\"", StringComparison.Ordinal);
            var bar = xaml.IndexOf("<controls:HeaderActionsBar", StringComparison.Ordinal);
            Assert.True(m < s && s < bar, $"{file}: Manage, Settings, then Task manager / Power");
        }

        var console = File.ReadAllText(Path.Combine(root, "ConsoleMenuWindow.cs"));
        Assert.DoesNotContain("\"Close\", () =>", console);
        Assert.Contains("_headerButtons = new List<Button> { manage, settings };", console);
    }
}

public class HeaderCategoryTests
{
    [Fact]
    public void TaskManagerAndPowerOpenInPlaceAsNormalFoldersAndBackReturns()
    {
        var config = new MenuConfig();
        config.Settings.ShowResourceMonitor = config.Settings.ShowPowerMenu = true;
        config.Root.Children.Add(new MenuNode { Name = "Apps", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } });
        var childId = Guid.NewGuid();            // the real folders keep fixed ids, so a refresh finds them again
        MenuNode Task() => new() { Name = "Task manager", Type = MenuNodeType.Category, IsEnabled = true, Children = { new MenuNode { Id = childId, Name = "Consumption", Type = MenuNodeType.Category, IsEnabled = true, Children = { new MenuNode { Name = "CPU", Type = MenuNodeType.App, IsEnabled = true } } } } };
        var vm = new RadialMenuViewModel { TaskManagerProvider = Task };
        vm.LoadConfig(config);
        Assert.Single(vm.OpenRingCategories);

        vm.OpenHeaderCategory("monitor");
        Assert.Equal(2, vm.OpenRingCategories.Count);
        Assert.Equal("Task manager", vm.CurrentCategory.Name);
        Assert.Equal(SystemCategoryCatalog.All.First(e => e.Key == "monitor").Id, vm.CurrentCategory.Id);

        vm.OpenCategory(vm.CurrentCategory.Children[0]);                         // a folder inside it, like before
        Assert.Equal(3, vm.OpenRingCategories.Count);

        vm.RefreshTaskManager();                                                  // the live refresh keeps you where you are
        Assert.Equal(3, vm.OpenRingCategories.Count);
        Assert.Equal("Consumption", vm.CurrentCategory.Name);

        vm.GoBack();
        vm.GoBack();
        Assert.Single(vm.OpenRingCategories);                                     // Back returns to the Home screen
    }

    [Fact]
    public void MyControllersLivesInsideTheControllerSection()
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RadialLauncher.App"));
        var xaml = File.ReadAllText(Path.Combine(root, "Views", "Manage", "ManageWindow.axaml"));
        Assert.DoesNotContain("Header=\"My controllers\"", xaml);                  // no tab of its own any more
        Assert.Contains("Header = \"My controllers\"", File.ReadAllText(Path.Combine(root, "Controls", "ControllerRemapPanel.cs")));
    }
}
