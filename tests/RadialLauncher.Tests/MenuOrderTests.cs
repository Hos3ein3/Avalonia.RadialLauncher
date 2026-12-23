using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class MenuOrderTests
{
    private static MenuConfig Config(MenuStyleMode style, bool perTheme)
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style, MenuOrderPerTheme = perTheme } };
        foreach (var n in new[] { "A", "B", "C" })
            config.Root.Children.Add(new MenuNode { Name = n, Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } });
        return config;
    }

    private static string Names(MenuNode root) => string.Join(",", root.Children.Select(c => c.Name));

    [Fact]
    public void ExtractThenApplyRestoresOrderAndKeepsUnknownItemsLast()
    {
        var config = Config(MenuStyleMode.Radial, false);
        var orders = MenuOrderService.Extract(config.Root);

        var shuffled = config.Root.Clone();
        shuffled.Children.Reverse();
        shuffled.Children.Add(new MenuNode { Name = "New", Type = MenuNodeType.App });
        MenuOrderService.Apply(shuffled, orders);

        Assert.Equal("A,B,C,New", Names(shuffled));
    }

    [Fact]
    public void RuntimeUsesThemeOrderOnlyWhenPerThemeIsOn()
    {
        var config = Config(MenuStyleMode.PlayStation5, true);
        var ids = config.Root.Children.Select(c => c.Id.ToString("N")).ToList();
        ids.Reverse();
        config.StyleMenuOrders["PlayStation5"] = new() { [config.Root.Id.ToString("N")] = ids };

        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        Assert.Equal("C,B,A", string.Join(",", vm.CurrentItems.Select(i => i.Name)));

        // another theme has no order of its own: the global one is used
        config.Settings.MenuStyle = MenuStyleMode.SteamBigPicture;
        vm.LoadConfig(config);
        Assert.Equal("A,B,C", string.Join(",", vm.CurrentItems.Select(i => i.Name)));

        // switch off: global order everywhere
        config.Settings.MenuStyle = MenuStyleMode.PlayStation5;
        config.Settings.MenuOrderPerTheme = false;
        vm.LoadConfig(config);
        Assert.Equal("A,B,C", string.Join(",", vm.CurrentItems.Select(i => i.Name)));
    }

    [Fact]
    public void ConfigCloneKeepsStyleOrders()
    {
        var config = Config(MenuStyleMode.Radial, true);
        config.StyleMenuOrders["Radial"] = new() { ["x"] = new() { "1", "2" } };
        var clone = config.Clone();
        clone.StyleMenuOrders["Radial"]["x"].Add("3");
        Assert.Equal(2, config.StyleMenuOrders["Radial"]["x"].Count);
        Assert.True(clone.Settings.MenuOrderPerTheme);
    }
}
