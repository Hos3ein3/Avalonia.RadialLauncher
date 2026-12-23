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
