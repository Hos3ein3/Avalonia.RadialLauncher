using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class HtpcGuideTests
{
    [Fact]
    public void EveryOsHasStepsAppsToolsAndTips()
    {
        Assert.Equal(3, HtpcGuide.All.Count);
        foreach (var g in HtpcGuide.All)
        {
            Assert.NotEmpty(g.Steps);
            Assert.NotEmpty(g.Apps);
            Assert.NotEmpty(g.Tools);
            Assert.NotEmpty(g.LauncherTips);
            Assert.Equal(g.Steps.Count, g.Steps.Select(s => s.Id).Distinct().Count());
            foreach (var url in g.Apps.Select(a => a.Url).Concat(g.Steps.Select(s => s.Url)).Concat(g.Tools.Select(t => t.Url)).Where(u => u is not null))
                Assert.StartsWith("https://", url);
        }

        Assert.Equal(HtpcGuide.All.SelectMany(g => g.Steps).Count(), HtpcGuide.All.SelectMany(g => g.Steps).Select(s => s.Id).Distinct().Count());
        Assert.Contains(HtpcGuide.For(HtpcGuide.Windows).Tools, t => t.Action == "install-sdl2");
        Assert.Contains(HtpcGuide.For(HtpcGuide.Mac).Steps, s => s.Command == "brew install sdl2");
        Assert.Equal(HtpcGuide.Linux, HtpcGuide.For("nonsense").Key);
    }

    [AvaloniaFact]
    public void PanelRendersAndRemembersTickedSteps()
    {
        var dir = Path.Combine(Path.GetTempPath(), "htpc-" + Guid.NewGuid().ToString("N"));
        var panel = new HtpcGuidePanel();
        panel.Load(dir, null);
        var window = new Window { Width = 1000, Height = 1500, Content = panel };
        window.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

        var shots = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(shots))
            window.CaptureRenderedFrame()?.Save(Path.Combine(shots, "htpc-guide.png"));

        var firstBox = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window).OfType<CheckBox>().First();
        firstBox.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(File.Exists(Path.Combine(dir, "htpc-checklist.txt")));

        var again = new HtpcGuidePanel();
        again.Load(dir, null);
        var w2 = new Window { Width = 1000, Height = 1500, Content = again };
        w2.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w2).OfType<CheckBox>().First().IsChecked);
        window.Close(); w2.Close();
        Directory.Delete(dir, true);
    }
}
