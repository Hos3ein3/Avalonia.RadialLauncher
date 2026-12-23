using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Monitoring;
using Xunit;

namespace RadialLauncher.Tests;

public class ResourceMonitorWindowTests
{
    [AvaloniaFact]
    public void PanelIsNavigableAndEndTaskNeedsTwoPresses()
    {
        string? ended = null;
        var window = new ResourceMonitorWindow(p => { ended = p.Name; return "Ended " + p.Name; });
        window.ApplySettings(new AppSettings(), null);
        var game = new ProgramUsage("MyGame", [42], 12, 2L << 30, 80, 0);
        window.Update(new ResourceSnapshot([], [new ProgramUsage("Chrome", [1, 2], 0, 1L << 30, 0, 0)], [game], [], null, null));
        window.ShowMonitor();
        Dispatcher.UIThread.RunJobs();
        var shots = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(shots))
        {
            Directory.CreateDirectory(shots);
            window.CaptureRenderedFrame()?.Save(Path.Combine(shots, "TaskManager.png"));
        }

        string Dump() => string.Join(",", new[] { "_col", "_row", "_confirmName" }.Select(f => f + "=" + typeof(ResourceMonitorWindow).GetField(f, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window)));
        var before = Dump();
        window.Navigate(MenuNavAction.Right);   // moves between columns that have something
        window.ActivateSelected();              // first press only asks for confirmation
        var afterFirst = Dump();
        Assert.Null(ended);
        window.ActivateSelected();              // second press ends it
        Assert.True(ended is not null, $"second press did not end the task: before={before} afterFirst={afterFirst} now={Dump()}");
        window.Close();
    }
}
