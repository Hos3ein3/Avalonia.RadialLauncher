using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

/// <summary>The PS5 Login (user pick + PIN) and Add account pages: every step must be reachable with the controller alone.</summary>
public class Ps5ProfilePagesTests
{
    private static List<ProfilePickerEntry> Entries() => new()
    {
        new(ProfileEntryKind.User, Guid.NewGuid().ToString(), "Kako", null, true, "User"),
        new(ProfileEntryKind.User, Guid.NewGuid().ToString(), "Lop Konjedi", null, false, "User"),
        new(ProfileEntryKind.AddNew, "", "Add profile", null, false, "Create a new profile"),
    };

    private static void Settle(Avalonia.Controls.Window w)
    {
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    private static void Shot(Avalonia.Controls.Window w, string name)
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Settle(w);
        if (!string.IsNullOrEmpty(dir))
            w.CaptureRenderedFrame()?.Save(Path.Combine(dir, name + ".png"));
    }

    private static void Press(params string[] buttons)
    {
        foreach (var b in buttons)
            Assert.True(DialogOverlay.HandleButton(b), b);
        InputDeviceTracker.NotifyKeyboardOrMouse();            // the pad presses are pretend: later tests start on the keyboard again
    }

    [AvaloniaFact]
    public void LoginMovesWithTheControllerChoosesWithAAndClosesWithB()
    {
        var chosen = new List<ProfilePickerEntry>();
        var w = new Ps5LoginWindow(new AppSettings { ReduceAnimation = true }, Entries(), chosen.Add) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Shot(w, "ps5-login");
        Assert.Equal(0, w.SelectedIndex);
        Press("DpadRight", "DpadRight");
        Assert.Equal(2, w.SelectedIndex);
        Press("DpadLeft");
        Assert.Equal(1, w.SelectedIndex);
        Press("FaceBottom");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Lop Konjedi", Assert.Single(chosen).Name);
        Assert.False(w.IsVisible);

        var b = new Ps5LoginWindow(new AppSettings(), Entries(), _ => throw new InvalidOperationException("B must not choose")) { Width = 1600, Height = 900 };
        b.Show();
        Settle(b);
        Press("FaceRight");
        Dispatcher.UIThread.RunJobs();
        Assert.False(b.IsVisible);
    }

    [AvaloniaFact]
    public void AUserWithAPinGetsTheNumberPadAndAWrongPinShakesAndClears()
    {
        var chosen = new List<ProfilePickerEntry>();
        var w = new Ps5LoginWindow(new AppSettings { ReduceAnimation = true }, Entries(), chosen.Add, _ => 4, (_, pin) => pin == "1234") { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Press("FaceBottom");                                  // the user in use has a PIN: the pad opens
        Settle(w);
        Shot(w, "ps5-login-pin");
        Assert.True(w.IsPinStage);
        Assert.Empty(chosen);

        foreach (var d in "9999") w.PressDigit(d.ToString());
        Assert.Equal(1, w.WrongPinCount);
        Assert.Equal(string.Empty, w.EnteredPin);             // cleared for another try (no motion: at once)
        Assert.True(w.IsVisible);

        // the pad is driven with the D-pad: 1 is top-left, move right to 2, right to 3, down to 6 ...
        Press("FaceBottom");                                  // 1
        Press("DpadRight", "FaceBottom");                     // 2
        Press("DpadRight", "FaceBottom");                     // 3
        Assert.Equal("123", w.EnteredPin);
        Press("FaceLeft");                                    // X deletes
        Assert.Equal("12", w.EnteredPin);
        Press("DpadDown", "DpadDown", "DpadDown", "DpadLeft"); // bottom row, middle = 0 ... move to the "4" instead
        Press("DpadUp", "DpadUp", "DpadLeft");                // 4 is row 2, column 1
        Press("FaceBottom");
        Assert.Equal("124", w.EnteredPin);
        Press("FaceLeft", "FaceLeft", "FaceLeft");
        foreach (var d in "1234") w.PressDigit(d.ToString());
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Kako", Assert.Single(chosen).Name);
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void BGoesBackFromThePinToTheUsers()
    {
        var w = new Ps5LoginWindow(new AppSettings { ReduceAnimation = true }, Entries(), _ => { }, _ => 4, (_, _) => false) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Press("FaceBottom");
        Assert.True(w.IsPinStage);
        Press("FaceRight");
        Assert.False(w.IsPinStage);
        Assert.True(w.IsVisible);
        w.Close();                                            // a page left open would take the buttons of later tests
    }

    [AvaloniaFact]
    public void AddAccountIsFilledAndCreatedWithTheControllerOnly()
    {
        AddProfileResult? result = null;
        var cancelled = 0;
        var w = new Ps5AddAccountWindow(new AppSettings { ReduceAnimation = true }, null, r => result = r, () => cancelled++) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Shot(w, "ps5-add-name");
        Assert.Equal(0, w.Step);
        Assert.True(w.KeyboardShown);

        Press("FaceBottom");                                   // A on the name box does nothing harmful
        Press("DpadDown");                                     // into the on-screen keyboard: row "1234567890"
        Press("DpadDown");                                     // "qwertyuiop": q
        Press("FaceTop");                                      // Y: shift on
        Press("FaceBottom");                                   // Q
        Assert.Equal("Q", w.AccountName);
        Press("DpadRight", "FaceBottom");                      // w (shift is one letter)
        Assert.Equal("Qw", w.AccountName);
        Press("FaceLeft");                                     // X deletes
        Assert.Equal("Q", w.AccountName);
        w.SetName("Lop Konjedi");

        Press("Start");                                        // next: setup
        Settle(w);
        Shot(w, "ps5-add-setup");
        Assert.Equal(1, w.Step);
        Press("DpadRight", "FaceBottom");                      // "same menu, its own look"
        Assert.False(w.OwnSetup);
        Press("Start");                                        // next: picture
        Settle(w);
        Shot(w, "ps5-add-picture");
        Assert.Equal(2, w.Step);
        Assert.True(w.PictureCount >= 25);
        Press("DpadDown", "DpadRight", "DpadRight", "FaceBottom");   // a built-in picture
        Assert.NotNull(w.ChosenDefaultPicture);
        Press("Start");                                        // create
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Lop Konjedi", result!.Name);
        Assert.True(result.OnlyLook);
        Assert.NotNull(result.DefaultPicture);
        Assert.Equal(0, cancelled);
        Assert.False(w.IsVisible);
    }

    [AvaloniaFact]
    public void AddAccountNeedsANameAndBGoesBackThenCancels()
    {
        AddProfileResult? result = null;
        var cancelled = 0;
        var w = new Ps5AddAccountWindow(new AppSettings { ReduceAnimation = true }, null, r => result = r, () => cancelled++) { Width = 1600, Height = 900 };
        w.Show();
        Settle(w);
        Press("Start");                                        // no name: stays on step 1
        Assert.Equal(0, w.Step);
        Assert.Null(result);

        w.SetName("Kako");
        Press("Start");
        Assert.Equal(1, w.Step);
        Press("FaceRight");                                    // B: back to the name
        Assert.Equal(0, w.Step);
        Press("FaceRight");                                    // B on the first step cancels
        Dispatcher.UIThread.RunJobs();
        Assert.False(w.IsVisible);
        Assert.Equal(1, cancelled);
        Assert.Null(result);
    }
}
