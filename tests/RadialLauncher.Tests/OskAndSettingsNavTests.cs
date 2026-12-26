using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using Xunit;

namespace RadialLauncher.Tests;

public class OskTypingTests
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

    [AvaloniaFact]
    public void KeysGoStraightIntoTheFocusedTextBoxOfOurOwnWindow()
    {
        var box = new TextBox { Width = 200 };
        var host = new Window { Width = 300, Height = 200, Content = box };
        host.Show();
        box.Focus();
        Dispatcher.UIThread.RunJobs();
        var rec = new Rec();
        var osk = new OnScreenKeyboardWindow(rec) { AppWindowsProvider = () => new[] { host } };
        osk.Show();
        Dispatcher.UIThread.RunJobs();
        if (!host.IsActive) { osk.Close(); host.Close(); return; }   // platform without window activation: nothing to assert

        osk.PressSelected();         // q
        osk.MoveSelection(1, 0);
        osk.PressSelected();         // w
        osk.Space();
        Assert.Equal("qw ", box.Text);
        osk.Backspace();
        Assert.Equal("qw", box.Text);
        Assert.Empty(rec.Log);       // nothing was sent to the OS
        osk.Close(); host.Close();
    }

    [AvaloniaFact]
    public void WithoutATextBoxOfOursTheKeysGoToTheOs()
    {
        var rec = new Rec();
        var osk = new OnScreenKeyboardWindow(rec) { AppWindowsProvider = () => Array.Empty<Window>() };
        osk.Show();
        osk.PressSelected();
        Assert.Equal(new[] { "text:q" }, rec.Log);
        osk.Close();
    }

    [AvaloniaFact]
    public void MenusCanTellWhenTheKeyboardIsUpSoTheyDoNotCloseWhenItTakesTheFocus()
    {
        var osk = new OnScreenKeyboardWindow(new Rec());
        osk.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True(OnScreenKeyboardWindow.IsShown);
        osk.Close();
        Assert.False(OnScreenKeyboardWindow.IsShown);
        Assert.True(OnScreenKeyboardWindow.IsShownOrJustClosed);
    }

    [AvaloniaFact]
    public void TheKeyboardHasACloseKeyAndEscapeClosesIt()
    {
        var osk = new OnScreenKeyboardWindow(new Rec());
        var closed = false;
        osk.Closed += (_, _) => closed = true;
        osk.Show();
        Dispatcher.UIThread.RunJobs();
        osk.MoveSelection(0, -1);                     // wraps to the utility row
        Assert.False(closed);
        osk.MoveSelection(-1, 0);                     // from first key wraps to the last key = Close
        osk.PressSelected();
        Assert.True(closed);
    }
}

public class SettingsPagedNavigationTests
{
    [AvaloniaFact]
    public void TheDpadStaysOnThePageReachesTheHeaderAndSkipsThePreview()
    {
        var save = new Button { Content = "Save" };
        var cancel = new Button { Content = "Cancel" };
        var a1 = new Button { Content = "a1" };
        var a2 = new Button { Content = "a2" };
        var b1 = new Button { Content = "b1" };
        var preview = new Button { Content = "preview" };
        DialogOverlay.SetSkipNavigation(preview, true);
        var tabs = new TabControl
        {
            Name = "MainTabControl",
            ItemsSource = new[]
            {
                new TabItem { Header = "A", Content = new StackPanel { Children = { a1, a2, preview } } },
                new TabItem { Header = "B", Content = new StackPanel { Children = { b1 } } }
            }
        };
        var root = new DockPanel();
        var header = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { cancel, save } };
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        root.Children.Add(header);
        root.Children.Add(tabs);
        var window = new Window { Width = 600, Height = 500, Content = root };
        DialogOverlay.Register(window, always: true);
        window.Show();
        for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

        object? Focused() => window.FocusManager!.GetFocusedElement();
        a1.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("DpadDown"); Dispatcher.UIThread.RunJobs();
        Assert.Same(a2, Focused());
        DialogOverlay.HandleButton("DpadDown"); Dispatcher.UIThread.RunJobs();
        Assert.Same(a2, Focused());                    // end of the page: stays, never wraps, never the preview
        DialogOverlay.HandleButton("DpadUp");
        DialogOverlay.HandleButton("DpadUp"); Dispatcher.UIThread.RunJobs();
        Assert.True(ReferenceEquals(Focused(), save) || ReferenceEquals(Focused(), cancel), "Up from the top row reaches the header");
        DialogOverlay.HandleButton("DpadDown"); Dispatcher.UIThread.RunJobs();
        Assert.Same(a1, Focused());                    // and Down comes back to the page
        window.Close();
    }

    [AvaloniaFact]
    public void BumpersWalkTheInnerTabsThenCarryOnToTheNextPage()
    {
        var inner = new TabControl
        {
            ItemsSource = new[]
            {
                new TabItem { Header = "T1", Content = new Button { Content = "t1" } },
                new TabItem { Header = "T2", Content = new Button { Content = "t2" } }
            }
        };
        var tabs = new TabControl
        {
            Name = "MainTabControl",
            ItemsSource = new[]
            {
                new TabItem { Header = "A", Content = new Button { Content = "a" } },
                new TabItem { Header = "Themes", Content = inner },
                new TabItem { Header = "C", Content = new Button { Content = "c" } }
            }
        };
        var window = new Window { Width = 600, Height = 400, Content = tabs };
        DialogOverlay.Register(window, always: true);
        window.Show();
        tabs.SelectedIndex = 1;
        for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

        DialogOverlay.HandleButton("RB"); Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, inner.SelectedIndex);
        Assert.Equal(1, tabs.SelectedIndex);
        DialogOverlay.HandleButton("RB"); Dispatcher.UIThread.RunJobs();   // last theme: on to the next page
        Assert.Equal(2, tabs.SelectedIndex);
        window.Close();
    }
}
