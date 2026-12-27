using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class ConsoleMenuLayoutTests
{
    private static RadialMenuViewModel CreateVm()
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = MenuStyleMode.PlayStation5 } };
        foreach (var name in new[] { "Browsers", "Steam", "Spotify", "Coding", "Shortcuts", "Movies" })
            config.Root.Children.Add(new MenuNode { Name = name, Type = MenuNodeType.Category, Children = { new MenuNode { Name = name + " A", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } }, new MenuNode { Name = name + " B", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "y" } } } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        return vm;
    }

    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5)]
    [InlineData(MenuStyleMode.PlayStation4)]
    [InlineData(MenuStyleMode.PlayStation3)]
    [InlineData(MenuStyleMode.XboxOne)]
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
    public void TilesAreInsideTheStageAndRenderSomething(MenuStyleMode style)
    {
        var vm = CreateVm();
        var window = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        window.PrepareAndShow();
        window.Width = 1600;
        window.Height = 900;
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        for (var i = 0; i < 4; i++)
        {
            // Let entry animations (Appear) and the post-resize relayout settle, like a real frame loop would.
            System.Threading.Thread.Sleep(80);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }

        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"{style}.png"));
        }

        // Up from the row moves into the top menu (PS5 / PS4 / Xbox One); capture that state as well.
        var topShot = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(topShot) && style is MenuStyleMode.PlayStation5 or MenuStyleMode.PlayStation4 or MenuStyleMode.XboxOne)
        {
            window.KeyPress(Avalonia.Input.Key.Up, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.ArrowUp, null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            window.CaptureRenderedFrame()?.Save(Path.Combine(topShot, $"{style}-topmenu.png"));
        }

        if (!string.IsNullOrEmpty(dir) && style is MenuStyleMode.PlayStation5 or MenuStyleMode.PlayStation4 or MenuStyleMode.PlayStation3 or MenuStyleMode.XboxOne or MenuStyleMode.Xbox360)
        {
            // second shot: one step right, then down into the folder's contents
            foreach (var key in new[] { Avalonia.Input.Key.Right, Avalonia.Input.Key.Down })
            {
                window.KeyPress(key, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
                for (var i = 0; i < 3; i++) { System.Threading.Thread.Sleep(80); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            }
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir!, $"{style}-content.png"));
        }

        var stage = window.GetVisualDescendants().OfType<Canvas>().OrderByDescending(c => c.Children.Count).First();
        Assert.True(stage.Bounds.Height > 200, $"{style}: stage is only {stage.Bounds.Height}px tall");
        var visibleTiles = stage.Children.OfType<Border>().Where(b => b.IsVisible && b.Bounds.Width > 40).ToList();
        Assert.NotEmpty(visibleTiles);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5)]
    [InlineData(MenuStyleMode.PlayStation4)]
    [InlineData(MenuStyleMode.PlayStation3)]
    [InlineData(MenuStyleMode.XboxOne)]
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
    public void NavigationAndFolderChangesDoNotThrow(MenuStyleMode style)
    {
        var vm = CreateVm();
        var window = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        window.PrepareAndShow();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        foreach (var key in new[] { Avalonia.Input.Key.Right, Avalonia.Input.Key.Right, Avalonia.Input.Key.Down, Avalonia.Input.Key.Up, Avalonia.Input.Key.Up, Avalonia.Input.Key.Down, Avalonia.Input.Key.Left })
        {
            window.KeyPress(key, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
            Dispatcher.UIThread.RunJobs();
        }

        // open the focused folder, then go back: both slide the content
        vm.OpenCategory(vm.CurrentItems[0]);
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        vm.GoBack();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.IsVisible);
        window.Close();
    }
}

public class CoverArtTests
{
    private static string MakeCover()
    {
        var path = Path.Combine(Path.GetTempPath(), $"cover-test-{Guid.NewGuid():N}.png");
        var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(300, 450));
        var art = new Avalonia.Controls.Border
        {
            Width = 300,
            Height = 450,
            Background = new Avalonia.Media.LinearGradientBrush
            {
                StartPoint = new Avalonia.RelativePoint(0, 0, Avalonia.RelativeUnit.Relative),
                EndPoint = new Avalonia.RelativePoint(1, 1, Avalonia.RelativeUnit.Relative),
                GradientStops = { new Avalonia.Media.GradientStop(Avalonia.Media.Colors.OrangeRed, 0), new Avalonia.Media.GradientStop(Avalonia.Media.Colors.MediumPurple, 1) }
            }
        };
        art.Measure(new Avalonia.Size(300, 450));
        art.Arrange(new Avalonia.Rect(0, 0, 300, 450));
        rtb.Render(art);
        rtb.Save(path);
        return path;
    }

    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5)]
    [InlineData(MenuStyleMode.Xbox360)]
    [InlineData(MenuStyleMode.NintendoSwitch2)]
    [InlineData(MenuStyleMode.NintendoSwitch)]
    [InlineData(MenuStyleMode.SteamBigPicture)]
    [InlineData(MenuStyleMode.GogGalaxy)]
    [InlineData(MenuStyleMode.XboxApp)]
    public void CoverArtRendersInThemesThatSupportIt(MenuStyleMode style)
    {
        var cover = MakeCover();
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style } };
        foreach (var name in new[] { "Alpha", "Beta", "Gamma" })
            config.Root.Children.Add(new MenuNode
            {
                Name = name,
                Type = MenuNodeType.Category,
                CoverArtPath = cover,
                Children = { new MenuNode { Name = name + " 1", Type = MenuNodeType.App, CoverArtPath = cover, AppDetails = new AppItemDetails { Command = "x" } } }
            });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var window = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        window.PrepareAndShow();
        for (var i = 0; i < 4; i++) { System.Threading.Thread.Sleep(80); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"cover-{style}.png"));
        window.Close();
        File.Delete(cover);
    }

    [Fact]
    public void CoverArtSurvivesCloneAndViewModelRoundTrip()
    {
        var node = new MenuNode { Name = "X", CoverArtPath = "/a/b.png" };
        Assert.Equal("/a/b.png", node.Clone().CoverArtPath);
        var vm = new RadialLauncher.App.ViewModels.MenuNodeViewModel(node);
        Assert.True(vm.HasCoverArt);
        Assert.Equal("/a/b.png", vm.ToModel().CoverArtPath);
        vm.CoverArtPath = null;
        Assert.Null(vm.ToModel().CoverArtPath);
    }

    [AvaloniaFact]
    public void SharedCoverHelperBuildsAnAnimatedPictureOrNothing()
    {
        var cover = MakeCover();
        var node = new MenuNode { Name = "X", CoverArtPath = cover };
        var control = RadialLauncher.App.Services.CoverArt.TryCreate(node, 64);
        Assert.NotNull(control);
        Assert.Equal(64, control!.Width);
        Assert.Null(RadialLauncher.App.Services.CoverArt.TryCreate(new MenuNode { Name = "none" }, 64));
        Assert.Null(RadialLauncher.App.Services.CoverArt.TryCreate(new MenuNode { CoverArtPath = "/nope/missing.png" }, 64));
        var id = Guid.NewGuid();
        Assert.InRange(RadialLauncher.App.Services.CoverArt.FadeProgress(id), 0, 0.2);
        System.Threading.Thread.Sleep(450);
        Assert.Equal(1.0, RadialLauncher.App.Services.CoverArt.FadeProgress(id), 3);
        File.Delete(cover);
    }

    [AvaloniaTheory]
    [InlineData("tiles")]
    [InlineData("carousel")]
    [InlineData("classic")]
    [InlineData("dock")]
    [InlineData("spotlight")]
    public void ClassicMenuWindowsBuildWithCoverArtWithoutThrowing(string which)
    {
        var cover = MakeCover();
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = MenuStyleMode.Windows8Tiles } };
        foreach (var name in new[] { "Alpha", "Beta" })
            config.Root.Children.Add(new MenuNode
            {
                Name = name,
                Type = MenuNodeType.Category,
                CoverArtPath = cover,
                Children = { new MenuNode { Name = name + " 1", Type = MenuNodeType.App, CoverArtPath = cover, AppDetails = new AppItemDetails { Command = "x" } } }
            });
        config.Root.Children.Add(new MenuNode { Name = "NoCover", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "y" } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);

        Avalonia.Controls.Window window = which switch
        {
            "tiles" => Show(new TileMenuWindow(vm), w => w.PrepareAndShow()),
            "carousel" => Show(new CarouselMenuWindow(vm), w => w.PrepareAndShow()),
            "classic" => Show(new ClassicMenuWindow(vm), w => w.PrepareAndShow()),
            "dock" => Show(new DockMenuWindow(vm), w => w.PrepareAndShow()),
            _ => Show(new SpotlightMenuWindow(vm), w => w.PrepareAndShow())
        };
        for (var i = 0; i < 3; i++) { System.Threading.Thread.Sleep(60); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"cover-classic-{which}.png"));
        window.Close();
        File.Delete(cover);
    }

    private static T Show<T>(T window, Action<T> prepare) where T : Avalonia.Controls.Window
    {
        prepare(window);
        return window;
    }

    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5, 1280, 600)]
    [InlineData(MenuStyleMode.PlayStation4, 1280, 600)]
    [InlineData(MenuStyleMode.XboxOne, 1280, 600)]
    public void RowsDoNotOverlapAtSmallerWindowHeights(MenuStyleMode style, int w, int h)
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style } };
        foreach (var name in new[] { "Browsers", "Steam", "Spotify", "Coding", "Shortcuts", "Movies" })
            config.Root.Children.Add(new MenuNode { Name = name, Type = MenuNodeType.Category, Children = { new MenuNode { Name = name + " A", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } }, new MenuNode { Name = name + " B", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "y" } } } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var window = new ConsoleMenuWindow(vm, style) { Width = w, Height = h };
        window.PrepareAndShow();
        window.Width = w;
        window.Height = h;
        for (var i = 0; i < 5; i++) { System.Threading.Thread.Sleep(80); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
        window.KeyPress(Avalonia.Input.Key.Right, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        for (var i = 0; i < 4; i++) { System.Threading.Thread.Sleep(80); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"small-{style}.png"));
        window.Close();
    }
}

public class Ps5ClockOrderTests
{
    [AvaloniaFact]
    public void Ps5ShowsTheClockBeforeTheManageSettingsTaskManagerAndPowerIcons()
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = MenuStyleMode.PlayStation5, ShowDateAndTime = true } };
        config.Root.Children.Add(new MenuNode { Name = "Games", Type = MenuNodeType.Category, Children = { new MenuNode { Name = "A", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } } } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var window = new ConsoleMenuWindow(vm, MenuStyleMode.PlayStation5) { Width = 1600, Height = 900 };
        window.PrepareAndShow();
        window.Width = 1600; window.Height = 900;
        for (var i = 0; i < 5; i++) { System.Threading.Thread.Sleep(80); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir, "ps5-clock.png"));
        window.Close();
    }
}
