using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public class GalleryTests
{
    private static string MakeImage(string path)
    {
        var rtb = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(120, 80));
        var b = new Border { Width = 120, Height = 80, Background = Avalonia.Media.Brushes.Orange };
        b.Measure(new Avalonia.Size(120, 80));
        b.Arrange(new Avalonia.Rect(0, 0, 120, 80));
        rtb.Render(b);
        rtb.Save(path);
        return path;
    }

    [Fact]
    public void KindsAreDetectedFromTheExtension()
    {
        Assert.Equal(GalleryKind.Image, GalleryService.KindOf("a.PNG"));
        Assert.Equal(GalleryKind.Sound, GalleryService.KindOf("a.mp3"));
        Assert.Equal(GalleryKind.Video, GalleryService.KindOf("a.mkv"));
        Assert.Null(GalleryService.KindOf("a.txt"));
    }

    [AvaloniaFact]
    public void MenuCategoryHasFoldersAndFilesWithGalleryLaunchAndPictureCovers()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Trips"));
        var pic = MakeImage(Path.Combine(dir, "Trips", "beach.png"));
        File.WriteAllBytes(Path.Combine(dir, "song.mp3"), new byte[] { 1, 2, 3 });
        File.WriteAllText(Path.Combine(dir, "notes.txt"), "ignored");

        var root = GalleryService.BuildCategory(dir);
        Assert.Equal("Gallery", root.Name);
        var trips = Assert.Single(root.Children, c => c.Type == MenuNodeType.Category);
        Assert.Equal("Trips", trips.Name);
        var beach = Assert.Single(trips.Children);
        Assert.Equal(LaunchType.OpenGallery, beach.AppDetails!.LaunchType);
        Assert.Equal(pic, beach.CoverArtPath);                    // a picture is its own cover
        var song = Assert.Single(root.Children, c => c.Name == "song");
        Assert.Null(song.CoverArtPath);
        Assert.DoesNotContain(root.Children, c => c.Name == "notes");

        // stable ids keep the menu position while it refreshes
        Assert.Equal(beach.Id, GalleryService.BuildCategory(dir).Children.First(c => c.Name == "Trips").Children[0].Id);
        Directory.Delete(dir, true);
    }

    [AvaloniaFact]
    public void ImageViewerBrowsesAndClosesWithTheController()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gal2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var a = MakeImage(Path.Combine(dir, "a.png"));
        var b = MakeImage(Path.Combine(dir, "b.png"));
        var viewer = new ImageViewerWindow(new[] { a, b }, 0, new AppSettings());
        viewer.Show();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); viewer.UpdateLayout(); }

        string Caption() => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(viewer).OfType<TextBlock>().First(t => t.Text?.Contains('/') == true).Text!;
        Assert.Contains("(1 / 2)", Caption());
        DialogOverlay.HandleButton("DpadRight");
        Assert.Contains("(2 / 2)", Caption());
        DialogOverlay.HandleButton("DpadLeft");
        Assert.Contains("(1 / 2)", Caption());
        DialogOverlay.HandleButton("FaceRight");                  // B closes
        Dispatcher.UIThread.RunJobs();
        Assert.False(viewer.IsVisible);
        Directory.Delete(dir, true);
    }
}
