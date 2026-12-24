using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class ControllerRemapPanelTests
{
    [AvaloniaFact]
    public void PanelLoadsDefaultProfilesAndRenders()
    {
        var settings = new ControllerRemapSettings { Enabled = true };
        settings.EnsureDefaults();
        var panel = new ControllerRemapPanel();
        var changed = 0;
        panel.Changed += () => changed++;
        panel.Load(settings, null, null);

        var window = new Window { Width = 1100, Height = 1500, Content = panel };
        window.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
            window.CaptureRenderedFrame()?.Save(Path.Combine(dir, "controller-panel.png"));

        Assert.Equal(0, changed);            // loading is not an edit
        window.Close();
    }
}
