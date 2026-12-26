using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using Xunit;

namespace RadialLauncher.Tests;

public class ScanComputerTests
{
    [Theory]
    [InlineData("Steam", null, "Launchers & stores")]
    [InlineData("Google Chrome", null, "Browsers")]
    [InlineData("Discord", null, "Chat & social")]
    [InlineData("VLC media player", null, "Media & streaming")]
    [InlineData("Visual Studio Code", null, "Development")]
    [InlineData("Microsoft Word", null, "Office & productivity")]
    [InlineData("Task Manager", null, "System & utilities")]
    [InlineData("Decoder Ring", null, "Other")]
    [InlineData("SuperTuxKart", "Game;ArcadeGame;", "Games")]
    [InlineData("Weird Tool", "Network;WebBrowser;", "Browsers")]
    public void ProgramsAreSortedIntoTheRightCategory(string name, string? hint, string expected) =>
        Assert.Equal(expected, AppCategorizer.Classify(name, null, hint));

    [Fact]
    public void SystemToolsAndUnknownProgramsAreNotTickedByDefault()
    {
        Assert.True(AppCategorizer.SelectedByDefault(AppCategorizer.Games));
        Assert.False(AppCategorizer.SelectedByDefault(AppCategorizer.System));
        Assert.False(AppCategorizer.SelectedByDefault(AppCategorizer.Other));
        Assert.All(AppCategorizer.All, c => Assert.StartsWith("builtin:", c.Icon));
    }

    private static List<ScanSuggestion> Sample() =>
    [
        new() { Category = "Games", Name = "Portal", Command = "steam://rungameid/400", Source = "Steam", Selected = true },
        new() { Category = "Games", Name = "Hades", Command = "steam://rungameid/1145360", Source = "Steam", Selected = true },
        new() { Category = "Browsers", Name = "Firefox", Command = "firefox", Source = "Start Menu", Selected = true },
        new() { Category = "System & utilities", Name = "Calculator", Command = "calc", Selected = false }
    ];

    [AvaloniaFact]
    public async Task TheListIsUsableWithTheControllerAndReturnsOnlyWhatIsTicked()
    {
        var found = Sample();
        var task = ScanSuggestionsWindow.ShowAsync(null, new AppSettings(), found, 3);
        for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); }
        Assert.NotNull(DialogOverlay.Top);

        // the controller toggles a row: A on the Calculator box ticks it, and D-pad moves between rows without leaving the page
        var calc = DialogOverlay.Top!.GetVisualDescendantsOfType<CheckBox>().First(c => c.IsChecked == false);
        calc.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("DpadUp");
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(DialogOverlay.Top);
        calc.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");
        Dispatcher.UIThread.RunJobs();
        Assert.True(found[3].Selected);

        // Add selected is the default focus of a fresh page; find it by its label and press it
        var add = DialogOverlay.Top!.GetVisualDescendantsOfType<Button>().First(b => b.Content is string s && s.StartsWith("Add selected"));
        add.Focus();
        DialogOverlay.HandleButton("FaceBottom");
        Dispatcher.UIThread.RunJobs();
        var chosen = await task;
        Assert.NotNull(chosen);
        Assert.Contains(chosen!, c => c.Name == "Portal");
        Assert.Contains(chosen!, c => c.Name == "Firefox");
        Assert.Contains(chosen!, c => c.Name == "Calculator");
    }

    [AvaloniaFact]
    public async Task CancelReturnsNothingAndAnEmptyScanSaysSo()
    {
        var task = ScanSuggestionsWindow.ShowAsync(null, new AppSettings(), Sample(), 0);
        Dispatcher.UIThread.RunJobs();
        DialogOverlay.Top!.Close();
        Assert.Null(await task);

        var empty = ScanSuggestionsWindow.ShowAsync(null, new AppSettings(), [], 7);
        Dispatcher.UIThread.RunJobs();
        var text = string.Join(" ", DialogOverlay.Top!.GetVisualDescendantsOfType<TextBlock>().Select(t => t.Text));
        Assert.Contains("Nothing new was found", text);
        DialogOverlay.Top!.Close();
        Assert.Null(await empty);
    }
}

internal static class VisualExt
{
    public static IEnumerable<T> GetVisualDescendantsOfType<T>(this Avalonia.Visual v) where T : class =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(v).OfType<T>();
}
