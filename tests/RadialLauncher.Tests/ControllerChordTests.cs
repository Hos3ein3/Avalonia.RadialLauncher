using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class ControllerChordTests
{
    [Fact]
    public void AControllerUsesItsOwnChordsAndOthersFallBackToTheGeneralOnes()
    {
        var s = new AppSettings { ControllerMenuChord = "Back+Start", OskToggleChord = "Back+FaceTop" };
        s.ControllerChords["PS5"] = new ControllerChordSettings { MenuChord = "Guide", OskChord = "Back+FaceLeft" };
        Assert.Equal("Guide", s.MenuChordFor("PS5"));
        Assert.Equal("Back+FaceLeft", s.OskChordFor("PS5"));
        Assert.Equal("Back+Start", s.MenuChordFor("Xbox"));
        Assert.Equal("Back+FaceTop", s.OskChordFor("SwitchPro"));

        s.ControllerChords["PS5"] = new ControllerChordSettings { MenuChord = "", OskChord = null };   // "" = turned off, null = general
        Assert.Equal(string.Empty, s.MenuChordFor("PS5"));
        Assert.Equal("Back+FaceTop", s.OskChordFor("PS5"));
        Assert.NotSame(s.ControllerChords["PS5"], s.Clone().ControllerChords["PS5"]);
        Assert.True(new AppSettings().EnableOnScreenKeyboard);                                         // the keyboard is on by default
    }

    [AvaloniaFact]
    public void EachControllerHasPickersWithItsOwnButtonNames()
    {
        var store = new Dictionary<string, ControllerChordSettings>();
        var panel = new ControllerChordsPanel();
        panel.Load(store, new AppSettings { ControllerMenuChord = "Back+Start" }, "PS5");
        var win = new Window { Width = 900, Height = 1200, Content = new ScrollViewer { Content = panel } };
        DialogOverlay.Register(win, always: true);
        win.Show();
        for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }

        Assert.Equal(ControllerChordsPanel.Controllers.Count, Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<Expander>().Count());
        var ps = ControllerChordsPanel.OptionsFor("PS5");
        Assert.Contains(ps, o => o.Label == "Cross" && o.Key == "FaceBottom");
        Assert.Contains(ps, o => o.Label == "Share / Create");
        Assert.Contains(ControllerChordsPanel.OptionsFor("SwitchPro"), o => o.Label == "Plus");
        Assert.Contains(ControllerChordsPanel.OptionsFor("Xbox"), o => o.Label == "View (Back)");

        // the active controller (PS5) is expanded and shows the general chord to start with: Share + Options
        var expander = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<Expander>().First(e => e.IsExpanded);
        var boxes = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(expander).OfType<ComboBox>().ToList();
        Assert.Equal(6, boxes.Count);                                              // menu, keyboard and window-switch chords: two pickers each
        Assert.Equal("Share / Create", ((ControllerChordsPanel.ChordOption)boxes[0].SelectedItem!).Label);
        boxes[1].SelectedItem = ps.First(o => o.Key == "FaceTop");                 // Triangle instead of Options
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Back+FaceTop", store["PS5"].MenuChord);
        Assert.Null(store["PS5"].OskChord);                                         // the other chord is untouched (still general)

        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
        {
            boxes[0].IsDropDownOpen = true;
            for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }
            win.CaptureRenderedFrame()?.Save(Path.Combine(dir, "chords.png"));
        }
        win.Close();
    }

    [Fact]
    public void TheDateAndTimeCanBeWrittenInSeveralWays()
    {
        var t = new DateTime(2026, 12, 26, 14, 5, 9);
        var en = CultureInfo.GetCultureInfo("en-US");
        Assert.Equal("14:05", ClockFormats.Format(t, ClockFormat.Time24, culture: en));
        Assert.Equal("14:05:09", ClockFormats.Format(t, ClockFormat.Time24Seconds, culture: en));
        Assert.Equal("2:05 PM", ClockFormats.Format(t, ClockFormat.Time12, culture: en));
        Assert.Equal("Sat 26 Dec  14:05", ClockFormats.Format(t, ClockFormat.DateAndTimeShort, culture: en));
        Assert.Equal("Saturday, 26 December 2026", ClockFormats.Format(t, ClockFormat.DateOnly, culture: en));
        Assert.Equal("2026-12-26  14:05", ClockFormats.Format(t, ClockFormat.Iso, culture: en));
        Assert.Equal("Saturday, 26 December of 2026  •  14:05:09", ClockFormats.Format(t, ClockFormat.Full, culture: en));
        Assert.Equal("Sat 26 Dec  14:05", ClockFormats.Format(t, ClockFormat.Full, compact: true, culture: en));      // the small badge keeps the short original
        Assert.Equal(Enum.GetValues<ClockFormat>().Length, ClockFormats.All.Count);
    }

    [Fact]
    public void TheDateAndTimeCanBeSwitchedOffForOneTheme()
    {
        var config = new MenuConfig();
        config.Settings.ShowDateAndTime = true;
        config.Settings.MenuStyle = MenuStyleMode.PlayStation5;
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        Assert.True(vm.Settings.ShowDateAndTime);
        config.Settings.HiddenSystemCategoriesByStyle["PlayStation5"] = new List<string> { "clock" };
        vm.LoadConfig(config);
        Assert.False(vm.Settings.ShowDateAndTime);
        config.Settings.MenuStyle = MenuStyleMode.Radial;                          // other themes still show it
        vm.LoadConfig(config);
        Assert.True(vm.Settings.ShowDateAndTime);
    }

    [Fact]
    public void SettingsLayoutMatchesTheNewPlaces()
    {
        var xaml = File.ReadAllText(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RadialLauncher.App", "Views", "Manage", "ManageWindow.axaml")));
        Assert.DoesNotContain("Show live system date and time in all menu styles", xaml);       // moved to the Menu editor
        Assert.Contains("Date &amp; time look", xaml);
        Assert.DoesNotContain("OnChooseThemeVideoClicked", xaml);                              // per-theme media now lives in each theme's own section
        Assert.DoesNotContain("OnChooseThemeSoundClicked", xaml);
        Assert.DoesNotContain("LoadingScreenChoices", xaml);                                   // the loading animation is chosen per theme
        Assert.Contains("Enable the built-in keyboard", xaml);
        var input = xaml.IndexOf("Header=\"Input &amp; Controls\"", StringComparison.Ordinal);
        Assert.True(xaml.IndexOf("ControllerChordsPanelView", input, StringComparison.Ordinal) > xaml.IndexOf("Controller support (SDL2)", input, StringComparison.Ordinal),
            "the per-controller chords are at the bottom of the page");
        Assert.DoesNotContain("Text=\"Controller menu chord\"", xaml);
    }
}

public class RemapPreviewTests
{
    [AvaloniaFact]
    public void ThePreviewShowsEveryButtonWithItsMapping()
    {
        var profile = new ControllerRemapProfile { Name = "Desktop" };
        profile.Buttons["FaceBottom"] = new RemapBinding { Output = RemapOutput.Key, Key = "Enter" };
        profile.Buttons["RT"] = new RemapBinding { Output = RemapOutput.MouseLeft, Turbo = true, TurboPerSecond = 8 };
        profile.Buttons["Back"] = new RemapBinding { Output = RemapOutput.Disabled };
        profile.LeftStick = new StickRemap { Mode = StickMode.Mouse, SensitivityPercent = 150 };
        profile.ShiftButton = "LB";
        profile.ShiftButtons["FaceBottom"] = new RemapBinding { Output = RemapOutput.Key, Key = "Ctrl+C" };

        Assert.Equal("Enter", RadialLauncher.App.Controls.RemapPreviewControl.BindingText(profile, "FaceBottom", false));
        Assert.Equal("Ctrl+C", RadialLauncher.App.Controls.RemapPreviewControl.BindingText(profile, "FaceBottom", true));
        Assert.Equal("Default", RadialLauncher.App.Controls.RemapPreviewControl.BindingText(profile, "LB", false));
        Assert.Equal("Left click (turbo 8/s)", RadialLauncher.App.Controls.RemapPreviewControl.BindingText(profile, "RT", false));
        Assert.StartsWith("Left stick: moves the mouse", RadialLauncher.App.Controls.RemapPreviewControl.StickText("Left stick", profile.LeftStick));

        var preview = new RadialLauncher.App.Controls.RemapPreviewControl();
        preview.Show(profile, ControllerButtonLabels.Family.PlayStation);
        var win = new Window { Width = 1100, Height = 720, Content = preview };
        win.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }
        var texts = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(preview).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
        Assert.Contains("Cross", texts);                           // the controller's own names
        Assert.Contains("Enter", texts);
        Assert.Contains("Disabled", texts);
        Assert.True(preview.ShiftLayer.IsVisible);
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir)) win.CaptureRenderedFrame()?.Save(Path.Combine(dir, "remap-preview.png"));
        preview.ShiftLayer.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(preview).OfType<TextBlock>(), t => t.Text == "Ctrl+C");
        win.Close();
    }
}
