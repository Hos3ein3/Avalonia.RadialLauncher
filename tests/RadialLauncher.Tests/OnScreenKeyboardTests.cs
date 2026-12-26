using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using Xunit;

namespace RadialLauncher.Tests;

public class OnScreenKeyboardTests
{
    private sealed class Rec : ISyntheticInputService
    {
        public List<string> Log = new();
        public void MoveMouseRelative(int dx, int dy) { }
        public void MouseButton(bool isRightButton, bool isDown) { }
        public void MouseWheel(int delta) { }
        public void SendKeyTap(string keyName) => Log.Add("tap:" + keyName);
        public void SendText(string text) => Log.Add("text:" + text);
        public void KeyEvent(string keyName, bool isDown) { }
        public void MouseButtonEx(int button, bool isDown) { }
    }

    private static (OnScreenKeyboardWindow W, Rec R) Make(string layout = "EN")
    {
        var r = new Rec();
        var w = new OnScreenKeyboardWindow(r, layout);
        w.Show();
        Dispatcher.UIThread.RunJobs();
        return (w, r);
    }

    [AvaloniaFact]
    public void ControllerTypesSelectedKeyAndMovesAcrossRows()
    {
        var (w, r) = Make();
        w.PressSelected();                        // first key: q
        w.MoveSelection(1, 0);
        w.PressSelected();                        // w
        w.MoveSelection(0, 1);                    // row 2, same column
        w.PressSelected();                        // s
        Assert.Equal(new[] { "text:q", "text:w", "text:s" }, r.Log);
        w.Close();
    }

    [AvaloniaFact]
    public void ShiftIsOneShotAndCapsLockStays()
    {
        var (w, r) = Make();
        w.ToggleShift();
        w.PressSelected();                        // Q
        w.PressSelected();                        // q again: shift used up
        w.ToggleCaps();
        w.PressSelected();                        // Q
        w.PressSelected();                        // Q
        Assert.Equal(new[] { "text:Q", "text:q", "text:Q", "text:Q" }, r.Log);
        Assert.True(w.IsCaps);
        w.Close();
    }

    [AvaloniaFact]
    public void SpaceEnterBackspaceAndCursorKeysAreAvailableToTheController()
    {
        var (w, r) = Make();
        w.Space(); w.Enter(); w.Backspace(); w.Cursor("Left");
        Assert.Equal(new[] { "tap:Space", "tap:Enter", "tap:Backspace", "tap:Left" }, r.Log);
        w.Close();
    }

    [AvaloniaFact]
    public void LanguageCyclesBothWaysAndFarsiTypesFarsi()
    {
        var (w, r) = Make("EN");
        w.CycleLayout(1);
        Assert.Equal("NL", w.Layout);
        w.CycleLayout(-1);
        w.CycleLayout(-1);
        Assert.Equal("FA", w.Layout);
        w.PressSelected();
        Assert.Equal("text:ض", r.Log[^1]);
        w.Close();
    }

    [AvaloniaFact]
    public void SymbolsLayerSwitchesAndBack()
    {
        var (w, r) = Make();
        w.ToggleSymbols();
        w.PressSelected();                        // 1
        w.ToggleSymbols();
        w.PressSelected();                        // q
        Assert.Equal(new[] { "text:1", "text:q" }, r.Log);
        w.Close();
    }

    [AvaloniaFact]
    public void UtilityRowKeysSendArrowsTabAndEscape()
    {
        var (w, r) = Make();
        // last row: CAPS, ESC, TAB, LEFT, DOWN, UP, RIGHT, LANG
        w.MoveSelection(0, -1);                   // wraps to the last row
        w.MoveSelection(1, 0);                    // ESC
        w.PressSelected();
        w.MoveSelection(1, 0);                    // TAB
        w.PressSelected();
        w.MoveSelection(1, 0);                    // LEFT
        w.PressSelected();
        Assert.Equal(new[] { "tap:Escape", "tap:Tab", "tap:Left" }, r.Log);
        w.Close();
    }
}
