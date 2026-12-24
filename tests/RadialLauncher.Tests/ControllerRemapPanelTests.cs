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

public class KeyNamesTests
{
    [Theory]
    [InlineData(Avalonia.Input.Key.A, Avalonia.Input.KeyModifiers.None, "A")]
    [InlineData(Avalonia.Input.Key.T, Avalonia.Input.KeyModifiers.Control | Avalonia.Input.KeyModifiers.Shift, "Ctrl+Shift+T")]
    [InlineData(Avalonia.Input.Key.D5, Avalonia.Input.KeyModifiers.None, "5")]
    [InlineData(Avalonia.Input.Key.F5, Avalonia.Input.KeyModifiers.None, "F5")]
    [InlineData(Avalonia.Input.Key.Space, Avalonia.Input.KeyModifiers.None, "Space")]
    [InlineData(Avalonia.Input.Key.LeftShift, Avalonia.Input.KeyModifiers.Shift, "Shift")]
    public void NamesKeysTheWayTheInputServiceExpects(Avalonia.Input.Key key, Avalonia.Input.KeyModifiers mods, string expected) =>
        Assert.Equal(expected, KeyNames.FromAvalonia(key, mods));
}
