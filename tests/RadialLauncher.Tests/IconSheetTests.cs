using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using Xunit;

namespace RadialLauncher.Tests;

public class IconTests
{
    [AvaloniaFact]
    public void EveryBuiltInIconHasUniqueKeyAndValidGeometry()
    {
        var keys = BuiltInIcons.Catalog.Select(c => c.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var (key, label, path) in BuiltInIcons.Catalog)
        {
            Assert.False(string.IsNullOrWhiteSpace(label));
            var g = Geometry.Parse(path);
            Assert.True(g.Bounds.Width > 3 && g.Bounds.Height > 3, key);
            Assert.True(g.Bounds.Left >= -0.5 && g.Bounds.Right <= 24.5 && g.Bounds.Top >= -0.5 && g.Bounds.Bottom <= 24.5, $"{key} stays inside the 24x24 grid ({g.Bounds})");
        }
    }

    [AvaloniaFact]
    public void RenderSheetWhenAsked()
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (string.IsNullOrEmpty(dir)) return;
        var keys = File.ReadAllLines("/tmp/new_icons.txt");
        var grid = new WrapPanel { Background = Brushes.Black };
        foreach (var k in keys)
            grid.Children.Add(new StackPanel { Margin = new Thickness(10), Width = 100, Children =
            {
                new PathIcon { Data = BuiltInIcons.GetGeometry("builtin:" + k), Width = 72, Height = 72, Foreground = Brushes.White },
                new TextBlock { Text = k, Foreground = Brushes.Gray, FontSize = 10, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center }
            } });
        var w = new Window { Width = 840, Height = 440, Content = grid };
        w.Show();
        Dispatcher.UIThread.RunJobs();
        w.UpdateLayout();
        var frame = w.CaptureRenderedFrame();
        frame?.Save(Path.Combine(dir, "icons.png"));
        w.Close();
    }
}

public class AppIconTests
{
    private static string Assets => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RadialLauncher.App", "Assets"));

    [Fact]
    public void TheApplicationIconIsAMultiSizeIcoAndIsDeclaredInTheProject()
    {
        var ico = File.ReadAllBytes(Path.Combine(Assets, "app-icon.ico"));
        Assert.Equal(0, ico[0]); Assert.Equal(1, ico[2]);                 // ICO header: reserved 0, type 1
        Assert.True(ico[4] >= 6, "several sizes (16 … 256) so the taskbar, title bar and Explorer all look sharp");
        var csproj = File.ReadAllText(Path.Combine(Assets, "..", "RadialLauncher.App.csproj"));
        Assert.Contains("<ApplicationIcon>Assets\\app-icon.ico</ApplicationIcon>", csproj);
    }

    [AvaloniaFact]
    public void EveryWindowGetsTheAppIcon()
    {
        RadialLauncher.App.Services.AppIcon.Install();
        Assert.True(RadialLauncher.App.Services.AppIcon.Icon is not null, RadialLauncher.App.Services.AppIcon.LastError);
        var w = new Avalonia.Controls.Window();
        w.Show();
        Assert.True(w.Icon is not null, "LastError=" + RadialLauncher.App.Services.AppIcon.LastError);
        w.Close();
    }
}

public class GuideScrollTests
{
    [AvaloniaFact]
    public void TheHtpcGuideScrollsToItsLastLine()
    {
        var panel = new HtpcGuidePanel();
        panel.Load(Path.GetTempPath(), null);
        var tabs = new TabControl { ItemsSource = new[] { new TabItem { Header = "HTPC Guide", Content = panel } } };
        var win = new Window { Width = 900, Height = 700, Content = tabs };
        win.Show();
        for (var i = 0; i < 4; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }
        var sv = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(panel).OfType<ScrollViewer>().First();
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir)) win.CaptureRenderedFrame()?.Save(Path.Combine(dir, "htpc-top.png"));
        sv.ScrollToEnd();
        for (var i = 0; i < 3; i++) { Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }
        if (!string.IsNullOrEmpty(dir)) win.CaptureRenderedFrame()?.Save(Path.Combine(dir, "htpc-end.png"));
        Assert.True(sv.Extent.Height > sv.Viewport.Height, $"extent {sv.Extent} viewport {sv.Viewport}");
        Assert.True(sv.Offset.Y + sv.Viewport.Height >= sv.Extent.Height - 1, $"offset {sv.Offset} extent {sv.Extent} viewport {sv.Viewport}");
        win.Close();
    }
}
