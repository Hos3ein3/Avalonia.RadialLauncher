using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using Xunit;

namespace RadialLauncher.Tests;

public class MediaFoldersTests
{
    private static (string Dir, MediaFolderInfo Folder) Temp(bool recursive, bool subfolders)
    {
        var dir = Path.Combine(Path.GetTempPath(), "rl-media-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return (dir, new MediaFolderInfo("t", "T", "d", dir, recursive, subfolders, new[] { "*.png" }));
    }

    [Fact]
    public void CatalogHasOneSeparateFolderPerFeature()
    {
        var all = MediaFolderCatalog.All(null);
        Assert.Equal(new[] { "startup", "gallery", "screensaver", "themes", "menu-sound" }, all.Select(f => f.Id).ToArray());
        Assert.Equal(5, all.Select(f => f.Path).Distinct().Count());
    }

    [Fact]
    public void ScanListsMediaAndFoldersAndCreateAndDeleteStayInsideTheFolder()
    {
        var (dir, f) = Temp(recursive: true, subfolders: true);
        try
        {
            File.WriteAllText(Path.Combine(dir, "a.png"), "x");
            File.WriteAllText(Path.Combine(dir, "notes.txt"), "x");
            Assert.NotNull(MediaFolderCatalog.CreateSubfolder(f, "Holidays"));
            Assert.Null(MediaFolderCatalog.CreateSubfolder(f, "../evil"));
            File.WriteAllText(Path.Combine(dir, "Holidays", "b.jpg"), "x");

            var entries = MediaFolderCatalog.Scan(f);
            Assert.Contains(entries, e => e.IsFolder && e.Relative == "Holidays");
            Assert.Contains(entries, e => !e.IsFolder && e.Relative == "a.png");
            Assert.DoesNotContain(entries, e => e.Relative == "notes.txt");

            var outside = Path.Combine(Path.GetTempPath(), "rl-outside-" + Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllText(outside, "x");
            Assert.False(MediaFolderCatalog.Delete(f, new MediaEntry(outside, "x", false, 1)));     // never outside the media folder
            File.Delete(outside);

            Assert.True(MediaFolderCatalog.Delete(f, entries.First(e => e.IsFolder)));
            Assert.False(Directory.Exists(Path.Combine(dir, "Holidays")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ImportNeverOverwrites()
    {
        var (dir, _) = Temp(false, false);
        try
        {
            var src = Path.Combine(dir, "s.png");
            File.WriteAllText(src, "1");
            var dest = Path.Combine(dir, "dest");
            Directory.CreateDirectory(dest);
            var a = MediaFoldersPanel.Import(src, dest);
            var b = MediaFoldersPanel.Import(src, dest);
            Assert.NotEqual(a, b);
            Assert.Equal(2, Directory.GetFiles(dest).Length);
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public void PanelShowsEveryFolderAndItsButtonsWorkWithTheController()
    {
        var panel = new MediaFoldersPanel();
        panel.Load(null);
        var win = new Window { Width = 800, Height = 900, Content = new ScrollViewer { Content = panel } };
        DialogOverlay.Register(win, always: true);
        win.Show();
        for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }

        var toggles = FindButtons(panel).Where(b => (b.Content as string)?.StartsWith("Show files") == true).ToList();
        Assert.Equal(4, toggles.Count);                      // startup starts expanded; the other four are collapsed
        toggles[0].Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");           // A expands the gallery section
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, FindButtons(panel).Count(b => (b.Content as string)?.StartsWith("Show files") == true));
        win.Close();
    }

    private static IEnumerable<Button> FindButtons(Control root) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<Button>();
}
