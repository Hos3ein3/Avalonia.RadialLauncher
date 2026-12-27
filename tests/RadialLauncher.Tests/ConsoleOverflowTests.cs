using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class ConsoleOverflowTests
{
    private static RadialMenuViewModel Big(MenuStyleMode style, int categories, int appsEach)
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style } };
        for (var c = 0; c < categories; c++)
        {
            var cat = new MenuNode { Name = $"Category {c + 1}", Type = MenuNodeType.Category };
            for (var a = 0; a < appsEach; a++)
                cat.Children.Add(new MenuNode { Name = $"App {c + 1}-{a + 1}", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } });
            config.Root.Children.Add(cat);
        }
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        return vm;
    }

    private static void Pump(ConsoleMenuWindow w, int n = 4)
    {
        for (var i = 0; i < n; i++) { System.Threading.Thread.Sleep(50); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    private static void Press(ConsoleMenuWindow w, Key k, PhysicalKey p, int times = 1)
    {
        for (var i = 0; i < times; i++) { w.KeyPress(k, RawInputModifiers.None, p, null); Dispatcher.UIThread.RunJobs(); }
    }

    public static IEnumerable<object[]> Styles() => ConsoleStyles.All.Where(s => s is not (MenuStyleMode.NintendoSwitch or MenuStyleMode.NintendoSwitch2)).Select(s => new object[] { s });

    private static bool VerticalNav(MenuStyleMode style) =>
        style is MenuStyleMode.XboxApp or MenuStyleMode.EpicGames or MenuStyleMode.GogGalaxy or MenuStyleMode.EaApp or MenuStyleMode.BattleNet;

    [AvaloniaTheory]
    [MemberData(nameof(Styles))]
    public void ManyCategoriesAndAppsStayOnScreen(MenuStyleMode style)
    {
        var vm = Big(style, 30, 45);
        var window = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        window.PrepareAndShow();
        window.Width = 1600; window.Height = 900;
        Pump(window, 5);
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        void Shot(string name) { if (!string.IsNullOrEmpty(dir)) window.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"over-{style}-{name}.png")); }

        var vertical = VerticalNav(style);
        for (var i = 0; i < 20; i++)
            Press(window, vertical ? Key.Down : Key.Right, vertical ? PhysicalKey.ArrowDown : PhysicalKey.ArrowRight);
        Pump(window);
        Shot("nav20");

        Press(window, vertical ? Key.Right : Key.Down, vertical ? PhysicalKey.ArrowRight : PhysicalKey.ArrowDown);
        if (vertical)
            Press(window, Key.Down, PhysicalKey.ArrowDown);             // hero launchers: from the big card down into the row of apps
        for (var i = 0; i < 30; i++)
            Press(window, Key.Right, PhysicalKey.ArrowRight);
        for (var i = 0; i < 12; i++)
            Press(window, Key.Down, PhysicalKey.ArrowDown);
        Pump(window);
        Shot("content");
        window.Close();
    }
}
