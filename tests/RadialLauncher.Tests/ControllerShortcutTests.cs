using Avalonia.Headless.XUnit;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class ControllerShortcutTests
{
    private sealed class Recorder : ISyntheticInputService
    {
        public List<string> Log { get; } = new();
        public void MoveMouseRelative(int dx, int dy) { }
        public void MouseButton(bool isRightButton, bool isDown) { }
        public void MouseWheel(int delta) { }
        public void SendKeyTap(string keyName) => Log.Add("tap " + keyName);
        public void SendText(string text) { }
        public void KeyEvent(string keyName, bool isDown) => Log.Add((isDown ? "down " : "up ") + keyName);
        public void MouseButtonEx(int button, bool isDown) { }
    }

    private static (ControllerShortcutEngine Engine, Func<DateTime> Now, Action<double> Advance) Make(params ControllerShortcut[] shortcuts)
    {
        var t = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var engine = new ControllerShortcutEngine(() => t);
        engine.Configure(shortcuts);
        return (engine, () => t, ms => t += TimeSpan.FromMilliseconds(ms));
    }

    private static readonly ControllerShortcut StartDouble = new() { Button = "Start", Gesture = ShortcutGesture.DoublePress, Action = ShortcutAction.ShowDesktop };
    private static readonly ControllerShortcut BackLong = new() { Button = "Back", Gesture = ShortcutGesture.LongPress, Action = ShortcutAction.Screenshot };

    [Fact]
    public void ADoublePressRunsTheShortcutAndASinglePressStillDoesItsNormalJobAfterTheWait()
    {
        var (e, _, advance) = Make(StartDouble);
        Assert.Equal(ShortcutEventKind.Pass, e.Press("FaceBottom").Single().Kind);             // other buttons are not touched
        Assert.Equal(ShortcutEventKind.Defer, e.Press("Start").Single().Kind);                  // the first press waits
        advance(80); Assert.Empty(e.Release("Start"));
        advance(120);
        var second = e.Press("Start");                                                           // pressed again within 300 ms
        Assert.Contains(second, x => x.Kind == ShortcutEventKind.Fire && x.Action == ShortcutAction.ShowDesktop);
        Assert.Empty(e.Release("Start"));
        Assert.False(e.HasPending);

        // a single press: after the double-press time it acts as the normal press
        e.Press("Start"); advance(60); e.Release("Start");
        advance(100); Assert.Empty(e.Tick());
        advance(250);
        Assert.Equal(new[] { new ShortcutEvent(ShortcutEventKind.Flush, "Start") }, e.Tick());
        Assert.False(e.HasPending);
    }

    [Fact]
    public void AHoldRunsItsShortcutAndAQuickTapIsTheNormalPress()
    {
        var (e, _, advance) = Make(BackLong);
        e.Press("Back");
        advance(300);
        Assert.Equal(new[] { new ShortcutEvent(ShortcutEventKind.Flush, "Back") }, e.Release("Back"));        // let go early: the normal press, at once
        e.Press("Back");
        advance(500); Assert.Empty(e.Tick());
        advance(300);
        Assert.Equal(new[] { new ShortcutEvent(ShortcutEventKind.Fire, "Back", ShortcutAction.Screenshot) }, e.Tick());
        Assert.Empty(e.Release("Back"));                                                                       // letting go after the shortcut does nothing more
    }

    [Fact]
    public void AButtonOfAChordCancelsTheWait()
    {
        var (e, _, _) = Make(StartDouble);
        e.Press("Start");
        Assert.True(e.HasPending);
        e.Cancel();
        Assert.False(e.HasPending);
    }

    [Fact]
    public void TheActionsPressTheKeysOfTheSystem()
    {
        var r = new Recorder();
        ControllerShortcutActions.Run(ShortcutAction.ShowDesktop, r, isMac: false);
        ControllerShortcutActions.Run(ShortcutAction.CloseWindow, r, isMac: false);
        ControllerShortcutActions.Run(ShortcutAction.ShowDesktop, r, isMac: true);
        Assert.Equal(new[] { "down Win", "tap D", "up Win", "down Alt", "tap F4", "up Alt", "tap F11" }, r.Log);
        Assert.False(ControllerShortcutActions.Run(ShortcutAction.OpenMenu, r, false));            // the actions of RadialLauncher itself are run by the app
    }

    [Fact]
    public void TheSettingsHaveShortcutsAndAFreshOneHidesAllWindowsWithADoubleOptions()
    {
        var s = new AppSettings();
        Assert.True(s.EnableControllerShortcuts);
        var d = Assert.Single(s.ControllerShortcuts);
        Assert.Equal(("Start", ShortcutGesture.DoublePress, ShortcutAction.ShowDesktop), (d.Button, d.Gesture, d.Action));
        s.ControllerShortcuts.Add(new ControllerShortcut { Button = "Back", Gesture = ShortcutGesture.LongPress, Action = ShortcutAction.Screenshot });
        var c = s.Clone();
        Assert.Equal(2, c.ControllerShortcuts.Count);
        c.ControllerShortcuts[1].Action = ShortcutAction.Mute;
        Assert.Equal(ShortcutAction.Screenshot, s.ControllerShortcuts[1].Action);                    // a copy, not the same list
    }

    [AvaloniaFact]
    public void TheQuickSettingsPageListsAddsAndRemovesShortcuts()
    {
        var s = new AppSettings();
        var model = new QuickSettingsModel(s, new RadialLauncher.App.Views.PS5.Ps5SettingsHost());
        model.Categories = model.BuildCategories();
        var open = model.Categories.First(c => c.Name == "Controllers").Rows.OfType<QuickSettingsModel.ActionRow>().First(r => r.Label.StartsWith("Controller shortcuts"));
        string? title = null;
        Func<QuickSettingsModel, List<QuickSettingsModel.Category>>? build = null;
        model.PageRequested = (t, b, _) => { title = t; build = b; };
        open.Run!();
        Assert.Equal("Controller shortcuts", title);
        var page = new QuickSettingsModel(s, new RadialLauncher.App.Views.PS5.Ps5SettingsHost());
        page.Categories = build!(page);
        var rows = page.Categories.Single().Rows;
        Assert.Contains(rows, r => r.Label == "Shortcut 1 · does");
        var does = rows.OfType<QuickSettingsModel.Choice>().First(r => r.Label == "Shortcut 1 · does");
        does.Set(does.Options.ToList().IndexOf("Screenshot"));
        Assert.Equal(ShortcutAction.Screenshot, s.ControllerShortcuts[0].Action);
        rows.OfType<QuickSettingsModel.ActionRow>().First(r => r.Label == "Add a shortcut").Run!();
        Assert.Equal(2, s.ControllerShortcuts.Count);
        page.Categories.Single().Rows.OfType<QuickSettingsModel.ActionRow>().First(r => r.Label == "Remove shortcut 1").Run!();
        Assert.Single(s.ControllerShortcuts);
    }
}
