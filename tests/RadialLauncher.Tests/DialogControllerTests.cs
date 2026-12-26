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
