using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class TaskManagerRefreshTests
{
    private static readonly Guid ConsumptionId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0101");
    private static readonly Guid ApplicationsId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0102");
    private static int _tick;

    private static MenuNode Row(string name, bool kill) => new() { Id = Guid.NewGuid(), Name = name, Type = MenuNodeType.App, IsEnabled = true, AppDetails = new AppItemDetails { LaunchType = LaunchType.EndTask, Command = kill ? "pid:" + name : "" } };

    // like the real provider: the two folders keep their ids, the numbers and the rows change every time
    private static MenuNode Provider()
    {
        _tick++;
        return new MenuNode
        {
            Name = "Task manager", Type = MenuNodeType.Category, IsEnabled = true,
            Children =
            {
                new MenuNode { Id = ConsumptionId, Name = "Consumption", Type = MenuNodeType.Category, IsEnabled = true, Children = { Row($"CPU — {10 + _tick}%", false), Row($"RAM — {3 + _tick} GB", false) } },
                new MenuNode { Id = ApplicationsId, Name = "Applications", Type = MenuNodeType.Category, IsEnabled = true, Children = { Row("Browser " + _tick, true), Row("Game " + _tick, true), Row("Editor", true) } }
            }
        };
    }

    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5)]
    [InlineData(MenuStyleMode.XboxOne)]
    [InlineData(MenuStyleMode.Xbox360)]
    [InlineData(MenuStyleMode.NintendoSwitch2)]
    [InlineData(MenuStyleMode.NintendoSwitch)]
    [InlineData(MenuStyleMode.SteamBigPicture)]
    [InlineData(MenuStyleMode.XboxApp)]
    public void ChangingNumbersNeverClosesTheTaskManagerOrMovesTheSelection(MenuStyleMode style)
    {
        var config = new MenuConfig();
        config.Settings.MenuStyle = style;
        config.Settings.ShowResourceMonitor = true;
        config.Root.Children.Add(new MenuNode { Name = "Apps", Type = MenuNodeType.App, IsEnabled = true, AppDetails = new AppItemDetails { Command = "x" } });
        var vm = new RadialMenuViewModel { TaskManagerProvider = Provider };
        vm.LoadConfig(config);
        var window = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        window.PrepareAndShow();
        for (var i = 0; i < 3; i++) { System.Threading.Thread.Sleep(50); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

        vm.OpenHeaderCategory("monitor");
        vm.OpenCategory(vm.CurrentCategory.Children[1]);                         // Applications
        for (var i = 0; i < 3; i++) { System.Threading.Thread.Sleep(50); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
        Assert.Equal(3, vm.OpenRingCategories.Count);

        for (var round = 0; round < 4; round++)
        {
            vm.RefreshTaskManager();                                              // what the 3-second timer does
            for (var i = 0; i < 2; i++) { System.Threading.Thread.Sleep(30); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            Assert.Equal(3, vm.OpenRingCategories.Count);
            Assert.Equal("Applications", vm.CurrentCategory.Name);
            Assert.Equal(3, vm.CurrentCategory.Children.Count);
        }

        window.Close();
    }
}
