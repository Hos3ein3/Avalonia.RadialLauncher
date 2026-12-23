using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public class UpdateAndSystemCategoryTests
{
    [Fact]
    public void PicksTheZipForThisOperatingSystem()
    {
        var zips = new List<(string Name, string? Url)>
        {
            ("RadialLauncher-win-x64.zip", "w"), ("RadialLauncher-linux-x64.zip", "l"), ("RadialLauncher-osx-arm64.zip", "o")
        };
        var picked = UpdateCheckService.PickAsset(zips)!.Value.Url;
        var expected = OperatingSystem.IsWindows() ? "w" : OperatingSystem.IsMacOS() ? "o" : "l";
        Assert.Equal(expected, picked);
        Assert.Null(UpdateCheckService.PickAsset(new List<(string, string?)>()));
    }

    [Theory]
    [InlineData("1.1.0", "1.0.0", 1)]
    [InlineData("1.0.0", "1.0.0", 0)]
    [InlineData("0.9.9", "1.0.0", -1)]
    public void ComparesVersions(string a, string b, int sign) =>
        Assert.Equal(sign, Math.Sign(UpdateCheckService.CompareVersions(a, b)));

    [Fact]
    public void ThemeCanHideABuiltInCategory()
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = MenuStyleMode.PlayStation5, ShowResourceMonitor = true } };
        config.Root.Children.Add(SystemCategoryCatalog.CreatePlaceholder(SystemCategoryCatalog.All.First(e => e.Key == "monitor")));

        var vm = new RadialMenuViewModel
        {
            TaskManagerProvider = () => new MenuNode { Name = "Task manager", Type = MenuNodeType.Category, Children = { new MenuNode { Name = "x", Type = MenuNodeType.App } } }
        };
        vm.LoadConfig(config);
        Assert.Contains(vm.CurrentItems, n => n.Name == "Task manager");

        config.Settings.HiddenSystemCategoriesByStyle["PlayStation5"] = new List<string> { "monitor" };
        vm.LoadConfig(config);
        Assert.DoesNotContain(vm.CurrentItems, n => n.Name == "Task manager");

        config.Settings.MenuStyle = MenuStyleMode.Radial; // another theme still shows it
        vm.LoadConfig(config);
        Assert.Contains(vm.CurrentItems, n => n.Name == "Task manager");
    }
}
