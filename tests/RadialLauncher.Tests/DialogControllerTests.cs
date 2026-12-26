using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class DialogControllerTests
{
    private static (Window Dialog, Button No, Button Yes, List<string> Clicks) Open()
    {
        var clicks = new List<string>();
        var no = new Button { Content = "Cancel", MinWidth = 100, MinHeight = 44 };
        var yes = new Button { Content = "End task", MinWidth = 100, MinHeight = 44 };
        no.Click += (_, _) => clicks.Add("no");
        yes.Click += (_, _) => clicks.Add("yes");
        var card = new Border
        {
            Width = 380,
            Child = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = "End Chrome?" },
                    new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { no, yes } }
                }
            }
        };
        var dialog = DialogOverlay.Create("End task", card, new AppSettings(), null);
        dialog.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); dialog.UpdateLayout(); }
        return (dialog, no, yes, clicks);
    }

    [AvaloniaFact]
    public void ControllerMovesBetweenButtonsPressesAndCancels()
    {
        var (dialog, no, yes, clicks) = Open();
        Assert.NotNull(DialogOverlay.Top);

        Assert.True(no.IsFocused, "starts on the safe button (Cancel)");
        Assert.True(DialogOverlay.HandleButton("DpadRight"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(yes.IsFocused);
        DialogOverlay.HandleButton("FaceBottom");
        Assert.Equal(new[] { "yes" }, clicks);

        DialogOverlay.HandleButton("DpadLeft");
        Assert.True(no.IsFocused);
        DialogOverlay.HandleButton("FaceBottom");
        Assert.Equal(new[] { "yes", "no" }, clicks);

        DialogOverlay.HandleButton("FaceRight");          // B cancels: the prompt closes
        Dispatcher.UIThread.RunJobs();
        Assert.False(dialog.IsVisible);
        Assert.Null(DialogOverlay.Top);
        Assert.False(DialogOverlay.HandleButton("FaceBottom"));     // no prompt: not consumed
    }

    [AvaloniaFact]
    public void SettingsStyleWindowTabsListsSlidersAndTextBoxesWorkWithTheController()
    {
        var list = new ListBox { ItemsSource = new[] { "one", "two", "three" }, SelectedIndex = 0, Height = 120 };
        var slider = new Slider { Minimum = 0, Maximum = 100, Value = 50, Width = 200 };
        var spin = new NumericUpDown { Value = 5, Increment = 1, Minimum = 0, Maximum = 20 };
        var text = new TextBox { Width = 200 };
        var check = new CheckBox { Content = "Option" };
        var tabA = new TabItem { Header = "A", Content = new StackPanel { Children = { list, slider, spin, text, check } } };
        var tabB = new TabItem { Header = "B", Content = new TextBlock { Text = "second page" } };
        var tabs = new TabControl { ItemsSource = new[] { tabA, tabB } };
        var window = new Window { Width = 700, Height = 600, Content = tabs };
        DialogOverlay.Register(window, always: true);
        window.Show();
        for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }

        // lists: D-pad walks the items
        DialogOverlay.FocusFirst(window);
        // focus the list through the same path the controller uses
        DialogOverlay.HandleButton("DpadDown");      // tab header -> the first control under it
        Dispatcher.UIThread.RunJobs();
        for (var i = 0; i < 8 && !(window.FocusManager?.GetFocusedElement() is Avalonia.Controls.ListBoxItem); i++)
        {
            DialogOverlay.HandleButton("DpadUp");
            Dispatcher.UIThread.RunJobs();
        }
        Assert.IsType<Avalonia.Controls.ListBoxItem>(window.FocusManager!.GetFocusedElement());
        list.SelectedIndex = 0;
        DialogOverlay.HandleButton("DpadDown");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, list.SelectedIndex);

        // sliders and number boxes change with the D-pad
        slider.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("DpadRight");
        Assert.True(slider.Value > 50);
        spin.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("DpadRight");           // left / right change a number; up / down move on
        Assert.Equal(6, spin.Value);

        // check box: A toggles
        check.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");
        Assert.True(check.IsChecked);

        // text box: A asks for the virtual keyboard
        var asked = 0;
        void Handler() => asked++;
        DialogOverlay.TextInputRequested += Handler;
        text.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");
        DialogOverlay.TextInputRequested -= Handler;
        Assert.Equal(1, asked);

        // bumpers switch tabs
        DialogOverlay.HandleButton("RB");
        Assert.Equal(1, tabs.SelectedIndex);
        DialogOverlay.HandleButton("LB");
        Assert.Equal(0, tabs.SelectedIndex);

        window.Close();
    }

    [AvaloniaFact]
    public void ARestyledPromptStartsOnItsPrimaryButton()
    {
        var later = new Button { Content = "Not now" };
        var update = new Button { Content = "Update now", Tag = "default-focus" };
        var card = new Border { Width = 300, Child = new StackPanel { Children = { later, update } } };
        var dialog = DialogOverlay.Create("Update available", card, new AppSettings(), null);
        dialog.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); dialog.UpdateLayout(); }
        Assert.True(update.IsFocused);
        DialogOverlay.HandleButton("FaceBottom");           // A on the focused primary button
        dialog.Close();
    }
}

public class ConnectedControllerHintTests
{
    [Fact]
    public void AControllerPluggedInLaterSwitchesTheHintsToItsOwnButtons()
    {
        RadialLauncher.App.Services.InputDeviceTracker.NotifyKeyboardOrMouse();
        var pads = new List<RadialLauncher.Core.Interfaces.ControllerBatteryInfo> { new("PS5 Controller", 80, false) };
        RadialLauncher.App.Services.InputDeviceTracker.SyncConnected(true, "Xbox", pads);

        Assert.Equal(RadialLauncher.App.Services.InputDeviceKind.PlayStation, RadialLauncher.App.Services.InputDeviceTracker.CurrentDevice);
        Assert.Equal("PS5", RadialLauncher.App.Services.InputDeviceTracker.CurrentPsModel);
        Assert.Equal("PS5 Controller", RadialLauncher.App.Services.InputDeviceTracker.ConnectedControllerName);

        RadialLauncher.App.Services.InputDeviceTracker.SyncConnected(false, "Xbox", new List<RadialLauncher.Core.Interfaces.ControllerBatteryInfo>());
        Assert.Equal(string.Empty, RadialLauncher.App.Services.InputDeviceTracker.ConnectedControllerName);
    }
}

public class DialogKeyboardTests
{
    private static (Window Dialog, Button No, Button Yes, List<string> Clicks) Open(bool withText = false)
    {
        var clicks = new List<string>();
        var no = new Button { Content = "Cancel", MinWidth = 100, MinHeight = 44 };
        var yes = new Button { Content = "End task", MinWidth = 100, MinHeight = 44, Tag = "default-focus" };
        no.Click += (_, _) => clicks.Add("no");
        yes.Click += (_, _) => clicks.Add("yes");
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { no, yes } };
        var text = new TextBox { Width = 200 };
        var panel = new StackPanel { Spacing = 14, Children = { new TextBlock { Text = "End Chrome?" } } };
        if (withText) panel.Children.Add(text);
        panel.Children.Add(row);
        var dialog = DialogOverlay.Create("End task", new Border { Width = 380, Child = panel }, new AppSettings(), null);
        dialog.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); dialog.UpdateLayout(); }
        return (dialog, no, yes, clicks);
    }

    private static void Press(Window w, Avalonia.Input.Key key)
    {
        w.KeyPress(key, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void ArrowsEnterAndEscapeWorkOnEveryPrompt()
    {
        var (dialog, no, yes, clicks) = Open();
        Assert.True(yes.IsFocused);                                    // starts on the primary button, with the keyboard focus
        Press(dialog, Avalonia.Input.Key.Left);
        Assert.True(no.IsFocused);
        Press(dialog, Avalonia.Input.Key.Enter);                       // Enter presses the focused button
        Assert.Equal(new[] { "no" }, clicks);
        Press(dialog, Avalonia.Input.Key.Right);
        Assert.True(yes.IsFocused);
        Press(dialog, Avalonia.Input.Key.Space);                       // so does Space
        Assert.Equal(new[] { "no", "yes" }, clicks);
        Press(dialog, Avalonia.Input.Key.Escape);                      // Esc cancels: the prompt closes
        Assert.False(dialog.IsVisible);
    }

    [AvaloniaFact]
    public void TypingInATextBoxKeepsTheKeysButEscapeStillCancels()
    {
        var (dialog, _, _, clicks) = Open(withText: true);
        var box = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<TextBox>().First();
        box.Focus(Avalonia.Input.NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        Press(dialog, Avalonia.Input.Key.Left);                        // arrows belong to the text while typing
        Assert.Empty(clicks);
        Assert.True(box.IsFocused);
        Press(dialog, Avalonia.Input.Key.Enter);                       // Enter confirms with the primary button
        Assert.Equal(new[] { "yes" }, clicks);
        Press(dialog, Avalonia.Input.Key.Escape);
        Assert.False(dialog.IsVisible);
    }
}

public class DialogEnterInTextBoxTests
{
    [AvaloniaFact]
    public void EnterInAOneLineBoxPressesThePrimaryButton()
    {
        var done = 0;
        var ok = new Button { Content = "Set", Tag = "default-focus", MinHeight = 44 };
        ok.Click += (_, _) => done++;
        var box = new TextBox { Width = 200 };
        var dialog = DialogOverlay.Create("Custom timer", new Border { Width = 360, Child = new StackPanel { Children = { box, ok } } }, new AppSettings(), null);
        dialog.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); dialog.UpdateLayout(); }
        box.Focus(Avalonia.Input.NavigationMethod.Tab);
        box.Text = "25";
        dialog.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, done);
        dialog.Close();
    }
}

public class ConfirmPromptTests
{
    private static (Window Dialog, TaskCompletionSource<bool> Result, Button Yes, Button No) Open(string yes = "End task")
    {
        var result = new TaskCompletionSource<bool>();
        var dialog = ConfirmPrompt.Build(new AppSettings(), null, "End Chrome?", "Unsaved work in this program will be lost.", yes, result);
        dialog.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); dialog.UpdateLayout(); }
        var buttons = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(dialog).OfType<Button>().ToList();
        return (dialog, result, buttons.First(b => b.Name == "ConfirmYes"), buttons.First(b => b.Name == "ConfirmNo"));
    }

    private static void Key(Window w, Avalonia.Input.Key key)
    {
        w.KeyPress(key, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void EndTaskAndPowerPromptsStartOnCancelAndAnswerToTheKeyboard()
    {
        var (d1, r1, yes1, no1) = Open("Shut down now");
        Assert.True(no1.IsFocused);                            // a stray Enter can never shut the computer down
        Key(d1, Avalonia.Input.Key.Enter);
        Assert.False(r1.Task.Result);                          // Enter on Cancel = no
        Assert.False(d1.IsVisible);

        var (d2, r2, yes2, _) = Open();
        Key(d2, Avalonia.Input.Key.Right);                     // arrows move to the other button
        Assert.True(yes2.IsFocused);
        Key(d2, Avalonia.Input.Key.Enter);
        Assert.True(r2.Task.Result);                           // Enter on the confirm button = yes
        Assert.False(d2.IsVisible);

        var (d3, r3, _, _) = Open();
        Key(d3, Avalonia.Input.Key.Escape);
        Assert.False(r3.Task.Result);                          // Esc = no
        Assert.False(d3.IsVisible);
    }

    [AvaloniaFact]
    public void EndTaskAndPowerPromptsAnswerToTheController()
    {
        var (d1, r1, yes1, no1) = Open("Restart now");
        Assert.True(no1.IsFocused);
        DialogOverlay.HandleButton("DpadRight");
        Assert.True(yes1.IsFocused);
        DialogOverlay.HandleButton("FaceBottom");              // A
        Assert.True(r1.Task.Result);

        var (d2, r2, _, _) = Open();
        DialogOverlay.HandleButton("FaceRight");               // B
        Assert.False(r2.Task.Result);
        Assert.False(d2.IsVisible);
    }

    [AvaloniaFact]
    public void ProfilePicturesNeverShowUpAsSplashMedia()
    {
        Assert.True(SplashAssetsService.IsAppAssetFolder("/Assets/Avatars/cat.png"));
        Assert.True(SplashAssetsService.IsAppAssetFolder("/Assets/Controllers/x/y.svg"));
        Assert.False(SplashAssetsService.IsAppAssetFolder("/Assets/myMedia/intro.png"));
        var images = SplashAssetsService.GetAssets(isImage: true, null, null);
        Assert.DoesNotContain(images, i => i.IsBuiltIn && i.ResourceUri is { } u && u.AbsolutePath.Contains("/Avatars/", StringComparison.OrdinalIgnoreCase));
    }
}

public class BackKeyTests
{
    [AvaloniaFact]
    public void BackspaceGoesBackOnEveryPromptButNotWhileTyping()
    {
        var no = new Button { Content = "Cancel" };
        var box = new TextBox();
        var dialog = DialogOverlay.Create("Prompt", new StackPanel { Children = { box, no } }, new AppSettings(), null);
        var closed = false;
        dialog.Closed += (_, _) => closed = true;
        dialog.Show();
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();

        box.Focus();
        Dispatcher.UIThread.RunJobs();
        dialog.KeyPress(Avalonia.Input.Key.Back, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Backspace, null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(closed);                       // in a text box Backspace deletes a letter

        no.Focus();
        Dispatcher.UIThread.RunJobs();
        dialog.KeyPress(Avalonia.Input.Key.Back, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Backspace, null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(closed);
    }
}
