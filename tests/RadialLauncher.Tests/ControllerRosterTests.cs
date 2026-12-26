using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class ControllerRosterTests
{
    private static ControllerBatteryInfo Pad(string id, int? pct = 80, bool charging = false) =>
        new("DualSense Wireless Controller", pct, charging) { Id = id };

    [Fact]
    public void TwoPadsOfTheSameModelGetTheirOwnNameAndColour()
    {
        var known = ControllerRoster.Merge(null, new[] { Pad("sn:AA"), Pad("sn:BB") });
        Assert.Equal(2, known.Count);
        Assert.NotEqual(known[0].ColorHex, known[1].ColorHex);
        Assert.Equal("DualSense", ControllerRoster.DisplayName(known[0]));
        Assert.Equal("DualSense 2", ControllerRoster.DisplayName(known[1]));          // numbered until you name them

        known[0].Name = "PS5 white";
        known[1].Name = "PS5 black";
        // the same two pads connect again, in the other order: names stay with the right pad
        var status = ControllerRoster.Status(known, new[] { Pad("sn:BB", 40, true), Pad("sn:AA", 90) });
        var white = status.First(s => s.Name == "PS5 white");
        var black = status.First(s => s.Name == "PS5 black");
        Assert.Equal(90, white.BatteryPercent);
        Assert.Equal(40, black.BatteryPercent);
        Assert.True(black.IsCharging);
        Assert.Contains("PS5 black 40%", black.Text);

        // a pad that is not plugged in stays in the list, after the connected ones
        var later = ControllerRoster.Status(known, new[] { Pad("sn:AA") });
        Assert.Equal(new[] { true, false }, later.Select(s => s.Connected).ToArray());
        Assert.EndsWith("(not connected)", later[1].Text);
    }

    [Fact]
    public void PadsWithoutASerialAreToldApartByTheirOrderAndNamesAreShortened()
    {
        Assert.Equal("DualSense", ControllerRoster.ShortName("DualSense Wireless Controller"));
        Assert.Equal("Xbox 360", ControllerRoster.ShortName("Xbox 360 Controller"));
        Assert.Equal("Controller", ControllerRoster.ShortName(""));
        var known = ControllerRoster.Merge(null, new[] { Pad("slot:DualSense Wireless Controller:1"), Pad("slot:DualSense Wireless Controller:2") });
        Assert.Equal(2, known.Count);
        Assert.Equal(2, known.Select(k => k.Id).Distinct().Count());
        Assert.Equal(known.Select(k => k.Id), ControllerRoster.Merge(known, new[] { Pad("slot:DualSense Wireless Controller:1") }).Select(k => k.Id));   // nothing is lost
        Assert.NotSame(known[0], ControllerRoster.Merge(known, new List<ControllerBatteryInfo>())[0]);                                                    // merging works on copies
    }

    private sealed class FakePads(params ControllerBatteryInfo[] pads) : IGamepadInputService
    {
        public List<string> Identified { get; } = new();
        public bool IsEnabled => true;
        public string ActiveBackendName => "fake";
        public event Action<double, double>? StickMoved { add { } remove { } }
        public event Action<double, double>? RightStickMoved { add { } remove { } }
        public event Action? ConfirmPressed { add { } remove { } }
        public event Action? BackPressed { add { } remove { } }
        public event Action<string>? ButtonPressed { add { } remove { } }
        public event Action<string>? ButtonReleased { add { } remove { } }
        public event Action<GamepadSnapshot>? SnapshotUpdated { add { } remove { } }
        public int PollIntervalMs { get; set; }
        public bool HasConnectedController => pads.Length > 0;
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync() => Task.CompletedTask;
        public void Rumble(float strength = 0.4f, int durationMs = 45) { }
        public void SetLightbarColor(byte r, byte g, byte b) { }
        public bool IdentifyController(string controllerId, byte r, byte g, byte b) { Identified.Add($"{controllerId}:{r:X2}{g:X2}{b:X2}"); return true; }
        public IReadOnlyList<ControllerBatteryInfo> GetConnectedControllers() => pads;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [AvaloniaFact]
    public void TheSettingsPageListsEachPadAndRenamesRecolorsAndIdentifiesIt()
    {
        var pads = new FakePads(Pad("sn:AA"), Pad("sn:BB", 20, true));
        var store = new List<ControllerIdentity>();
        var panel = new ControllersPanel();
        var changed = 0;
        panel.Changed += () => changed++;
        panel.Load(store, true, pads);
        var win = new Window { Width = 900, Height = 900, Content = panel };
        DialogOverlay.Register(win, always: true);
        win.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }
        Assert.Equal(2, store.Count);

        var boxes = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<TextBox>().Where(t => t.MinWidth == 220).ToList();
        boxes[0].Text = "PS5 white";
        boxes[1].Text = "PS5 black";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(new[] { "PS5 white", "PS5 black" }, store.Select(s => s.Name).ToArray());
        Assert.True(changed >= 2);

        var swatch = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<Button>().First(b => b.Width == 30 && ToolTip.GetTip(b) as string == "#EF4444");
        swatch.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");                                    // A picks the colour
        Assert.Contains(store, s => s.ColorHex == "#EF4444");

        var identify = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<Button>().First(b => (b.Content as string) == "Identify");
        identify.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");
        Assert.Single(pads.Identified);
        win.Close();
    }
}
