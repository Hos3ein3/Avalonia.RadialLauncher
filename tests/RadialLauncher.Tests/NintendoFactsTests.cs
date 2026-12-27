using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.GameArt;
using Avalonia.Input;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

/// <summary>The Nintendo homes: the facts of the focused game are readable ink (never white on white) and stay between the tiles and the round icons.</summary>
public class NintendoFactsTests
{
    [AvaloniaTheory]
    [InlineData(MenuStyleMode.NintendoSwitch, ThemePreference.Light)]
    [InlineData(MenuStyleMode.NintendoSwitch, ThemePreference.Dark)]
    [InlineData(MenuStyleMode.NintendoSwitch2, ThemePreference.Light)]
    [InlineData(MenuStyleMode.NintendoSwitch2, ThemePreference.Dark)]
    public void TheFactsOfTheFocusedGameSitBetweenTheTilesAndTheIcons(MenuStyleMode style, ThemePreference pref)
    {
        GameInfoCache.Clear();
        GameInfoCache.Set(new GameInfo { Key = "steam:367520", RawgId = 9767, Released = "2018-10-26", Rating = 4.6, Metacritic = 96, Genres = "Action", Developers = "Rockstar Games", Summary = "America, 1899. The end of the wild west era has begun as lawmen hunt down the last remaining outlaw gangs. Those who will not surrender or succumb are killed." });
        try
        {
            var s = new AppSettings { MenuStyle = style, Theme = pref, ReduceAnimation = true };
            var config = new MenuConfig { Settings = s };
            foreach (var (n, id) in new[] { ("Red Dead Redemption 2", "367520"), ("Elden Ring", "1245620"), ("Hades", "1145360") })
                config.Root.Children.Add(new MenuNode { Name = n, Type = MenuNodeType.App, AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "steam://rungameid/" + id } });
            var vm = new RadialMenuViewModel();
            vm.LoadConfig(config);
            var w = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
            w.PrepareAndShow();
            for (var i = 0; i < 14; i++) { Thread.Sleep(50); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            Assert.True(w.InfoPanelVisible);
            var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
            if (!string.IsNullOrEmpty(dir))
                w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"nintendo-facts-{style}-{pref}.png"));
            var panel = w.InfoPanelBoundsForTests;
            var icons = w.TopIconsBoundsForTests;
            Assert.True(panel.Height > 0 && icons.Height > 0);
            Assert.True(panel.Bottom <= icons.Top + 2, $"the facts ({panel}) run into the round icons ({icons})");
            Assert.True(w.InfoPanelInkIsReadableForTests, "the facts are drawn in the ink of the theme");

            // the round icons: clear of the hint bar, and the name of the focused one is under it - not in the top row
            w.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            for (var i = 0; i < 4; i++) { Thread.Sleep(40); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            var iconsNow = w.TopIconsBoundsForTests;
            var hint = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.TextBlock>().First(t => t.Text == "Select");
            var hintTop = Avalonia.VisualExtensions.TranslatePoint(hint, new Avalonia.Point(0, 0), w)!.Value.Y;
            Assert.True(iconsNow.Bottom + 30 <= hintTop, $"the icons ({iconsNow}) are too near the hint bar (y {hintTop})");
            var label = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.TextBlock>().First(t => t.Text == "Manage");
            var labelY = Avalonia.VisualExtensions.TranslatePoint(label, new Avalonia.Point(0, 0), w)!.Value.Y;
            Assert.True(labelY > iconsNow.Top, $"the name of the icon is at y {labelY}, above the icons ({iconsNow})");
            if (!string.IsNullOrEmpty(dir))
                w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"nintendo-icons-{style}-{pref}.png"));
            w.Close();
        }
        finally { GameInfoCache.Clear(); }
    }
}
