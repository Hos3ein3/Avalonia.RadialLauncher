using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class BuiltInOrderTests
{
    private static MenuNode Sample(string name) => new() { Id = Guid.NewGuid(), Name = name, IconPath = "builtin:star", Type = MenuNodeType.App, IsEnabled = true, AppDetails = new AppItemDetails { LaunchType = LaunchType.Executable, Command = "x" } };

    private static MenuNode Cat(string key, string name) =>
        new() { Id = SystemCategoryCatalog.All.First(e => e.Key == key).Id, Name = name, IconPath = "builtin:star", Type = MenuNodeType.Category, IsEnabled = true, Children = { Sample("a"), Sample("b") } };

    private static (RadialMenuViewModel Vm, MenuConfig Config) Setup(string[] order, bool perTheme = false)
    {
        var config = new MenuConfig();
        config.Settings.ShowRecentMenu = config.Settings.ShowRunningApps = config.Settings.ShowDeviceSwitcherMenu = true;
        config.Settings.ShowResourceMonitor = config.Settings.ShowGalleryMenu = config.Settings.ShowGameLibrary = true;
        config.Settings.MenuStyle = MenuStyleMode.Radial;
        config.Root.Children.Add(Sample("My app"));
        config.GameLibrary.Add(new GameLibraryEntry { Id = "g1", Name = "Game", Command = "g", LaunchType = LaunchType.Executable });
        foreach (var key in order)
            config.Root.Children.Add(SystemCategoryCatalog.CreatePlaceholder(SystemCategoryCatalog.All.First(e => e.Key == key)));
        var vm = new RadialMenuViewModel
        {
            RecentItems = new List<MenuNode> { Sample("r1") },
            RunningAppsCategory = Cat("running", "Running"),
            DevicesCategory = Cat("devices", "Devices"),
            TaskManagerProvider = () => Cat("monitor", "Task manager"),
            GalleryProvider = () => Cat("gallery", "Gallery")
        };
        return (vm, config);
    }

    private static List<Guid> LiveIds(RadialMenuViewModel vm) =>
        vm.OpenRingCategories[0].Children.Where(c => SystemCategoryCatalog.Find(c.Id) is not null).Select(c => c.Id).ToList();

    [Theory]
    [InlineData("recent,running,devices,monitor,gallery,games")]
    [InlineData("games,gallery,monitor,devices,running,recent")]
    [InlineData("monitor,recent,games,running,gallery,devices")]
    public void EveryBuiltInCategoryAppearsWhereTheUserPlacedIt(string order)
    {
        var keys = order.Split(',');
        var (vm, config) = Setup(keys);
        vm.LoadConfig(config);
        var expected = keys.Where(k => !SystemCategoryCatalog.IsHeaderOnly(k)).Select(k => SystemCategoryCatalog.All.First(e => e.Key == k).Id).ToList();     // the Task manager is a header button, not a card
        Assert.Equal(expected, LiveIds(vm));
    }

    [Fact]
    public void ThePerThemeOrderMovesBuiltInCategoriesToo()
    {
        var keys = new[] { "recent", "running", "devices", "monitor", "gallery", "games" };
        var (vm, config) = Setup(keys);
        config.Settings.MenuOrderPerTheme = true;
        var reversed = config.Root.Children.Select(c => c.Id.ToString("N")).Reverse().ToList();
        config.StyleMenuOrders["Radial"] = new Dictionary<string, List<string>> { [config.Root.Id.ToString("N")] = reversed };
        vm.LoadConfig(config);
        var expected = keys.Reverse().Where(k => !SystemCategoryCatalog.IsHeaderOnly(k)).Select(k => SystemCategoryCatalog.All.First(e => e.Key == k).Id).ToList();
        Assert.Equal(expected, LiveIds(vm));
    }

    [Fact]
    public void TheItemsInsideABuiltInCategoryFollowTheOrderChosenInTheEditor()
    {
        var (vm, config) = Setup(new[] { "gallery" });
        vm.GalleryProvider = () =>
        {
            var n = Cat("gallery", "Gallery");
            n.Children = new List<MenuNode> { Sample("Consumption"), Sample("Applications") };
            return n;
        };
        vm.LoadConfig(config);
        var monitor = SystemCategoryCatalog.All.First(e => e.Key == "gallery").Id;
        Assert.Equal(new[] { "Consumption", "Applications" }, vm.OpenRingCategories[0].Children.First(c => c.Id == monitor).Children.Select(c => c.Name));

        config.Settings.BuiltInItemOrder["gallery"] = new List<string> { "Applications", "Consumption" };
        vm.LoadConfig(config);
        Assert.Equal(new[] { "Applications", "Consumption" }, vm.OpenRingCategories[0].Children.First(c => c.Id == monitor).Children.Select(c => c.Name));
    }

    [Fact]
    public void ThePreviewShowsAnExampleGamesCategoryWhenTheLibraryIsEmpty()
    {
        var (vm, config) = Setup(new[] { "games" });
        config.GameLibrary.Clear();
        vm.GamesSampleProvider = () => Cat("games", "Games");
        vm.LoadConfig(config);
        Assert.Contains(vm.OpenRingCategories[0].Children, c => c.Id == SystemCategoryCatalog.All.First(e => e.Key == "games").Id);
    }
}
