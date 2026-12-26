using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public class NavigationSoundTests
{
    private sealed class FakeSound : ISoundFeedbackService
    {
        public List<string> Previewed { get; } = new();
        public string Profile { get; set; } = "soft";
        public void PlayHover() { }
        public void PlayClick() { }
        public void PlayAlarm() { }
        public void Preview(string profileId) => Previewed.Add(profileId);
    }

    [Fact]
    public void EveryProfileMakesAValidShortWavExceptSilent()
    {
        foreach (var p in NavigationSounds.All)
        {
            foreach (var click in new[] { false, true })
            {
                var wav = NavigationSoundSynth.Wav(p.Id, click);
                if (p.Id == NavigationSounds.Off) { Assert.Null(wav); continue; }
                Assert.NotNull(wav);
                Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav!, 0, 4));
                Assert.InRange(wav!.Length, 100, 60000);                       // short: well under a second
                Assert.Contains(wav, b => b != 0);                              // not silence
            }
        }
    }

    [Fact]
    public void ThemesGetAMatchingDefaultSound()
    {
        Assert.Equal("ps", NavigationSounds.DefaultFor(MenuStyleMode.PlayStation5));
        Assert.Equal("xbox", NavigationSounds.DefaultFor(MenuStyleMode.Xbox360));
        Assert.Equal("tick", NavigationSounds.DefaultFor(MenuStyleMode.SteamBigPicture));
        Assert.Equal("soft", NavigationSounds.DefaultFor(MenuStyleMode.Radial));
        var s = new AppSettings();
        Assert.Equal("ps", ThemeMediaResolver.Resolve(s, MenuStyleMode.PlayStation4, _ => true).NavigationSoundId);

        s.ThemeMedia["PlayStation4"] = new ThemeMediaSettings { NavigationSound = "bell" };
        Assert.Equal("bell", ThemeMediaResolver.Resolve(s, MenuStyleMode.PlayStation4, _ => true).NavigationSoundId);
        Assert.Equal("ps", ThemeMediaResolver.Resolve(s, MenuStyleMode.PlayStation5, _ => true).NavigationSoundId);   // other themes untouched

        s.ThemeMedia["PlayStation4"] = new ThemeMediaSettings { NavigationSound = "no-such-sound" };
        s.Normalize();
        Assert.Equal(string.Empty, s.ThemeMedia["PlayStation4"].NavigationSound);
    }

    [AvaloniaFact]
    public void TheThemeSectionPicksASoundAndPreviewsIt()
    {
        var fake = new FakeSound();
        SoundPreviewHost.Current = fake;
        var store = new Dictionary<string, ThemeMediaSettings>();
        var panel = new ThemeMediaPanel { StyleKeys = "PlayStation5" };
        panel.Load(store, null, () => new AppSettings { EnableSoundFeedback = true }, MenuStyleMode.PlayStation5);
        var win = new Window { Width = 900, Height = 1100, Content = panel };
        DialogOverlay.Register(win, always: true);
        win.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }

        Assert.Equal(0, panel.NavSoundBox.SelectedIndex);                       // default
        panel.NavPreviewButton.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");
        Assert.Equal(new[] { "ps" }, fake.Previewed);                           // the default of a PlayStation theme

        panel.NavSoundBox.SelectedIndex = 1 + NavigationSounds.All.ToList().FindIndex(p => p.Id == "pop");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("pop", store["PlayStation5"].NavigationSound);
        DialogOverlay.HandleButton("FaceBottom");
        Assert.Equal("pop", fake.Previewed.Last());
        SoundPreviewHost.Current = null;
        win.Close();
    }
}
