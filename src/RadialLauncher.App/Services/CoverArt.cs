using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>Cover art of menu items (uploaded in the Menu editor), shared by every menu style so each one shows it the same smooth way.</summary>
public static class CoverArt
{
    private static readonly ConcurrentDictionary<string, Bitmap?> Cache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<Guid, long> FirstSeen = new();

    public static bool Has(MenuNode node) => !string.IsNullOrWhiteSpace(node.CoverArtPath) && File.Exists(node.CoverArtPath);

    /// <summary>Styles that show cover art. PlayStation 4 and 3 have no place for it and keep their icons.</summary>
    public static bool Supports(MenuStyleMode style) => style is not (MenuStyleMode.PlayStation4 or MenuStyleMode.PlayStation3);

    /// <summary>Decoded at a generous size (sharp even on 4K) but not full resolution, so a 8000 px poster cannot eat memory; cached by file and size.</summary>
    public static Bitmap? Load(string? path, int width = 1280)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        return Cache.GetOrAdd($"{path}|{width}", _ =>
        {
            try
            {
                using var fs = File.OpenRead(path);
                return Bitmap.DecodeToWidth(fs, width);
            }
            catch { return null; }
        });
    }

    /// <summary>High-quality scaling, so a large cover stays sharp when it is shown smaller.</summary>
    public static Image Sharp(Image image)
    {
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        return image;
    }

    public static void FadeIn(Control c, int ms = 360)
    {
        c.Transitions = null;
        c.Opacity = 0;
        c.RenderTransformOrigin = RelativePoint.Center;
        c.RenderTransform = TransformOperations.Parse("scale(1.08)");
        Dispatcher.UIThread.Post(() =>
        {
            var d = TimeSpan.FromMilliseconds(ms);
            c.Transitions = new Transitions
            {
                new DoubleTransition { Property = Visual.OpacityProperty, Duration = d, Easing = new CubicEaseOut() },
                new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = d, Easing = new CubicEaseOut() }
            };
            c.Opacity = 1;
            c.RenderTransform = TransformOperations.Parse("scale(1)");
        }, DispatcherPriority.Render);
    }

    /// <summary>A rounded cover picture of the given size that fades and settles in; null when the item has no (readable) cover art.</summary>
    public static Control? TryCreate(MenuNode node, double size, double radius = 8, bool animate = true)
    {
        if (!Has(node))
            return null;
        var bmp = Load(node.CoverArtPath, (int)Math.Clamp(size * 3, 256, 1280));
        if (bmp is null)
            return null;

        var image = Sharp(new Image { Source = bmp, Stretch = Stretch.UniformToFill, IsHitTestVisible = false });
        var frame = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            ClipToBounds = true,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = image
        };
        if (animate)
            FadeIn(image);
        return frame;
    }

    /// <summary>The cover as a full-size picture for a tile or card: fills the whole surface, fades in, and darkens towards the bottom so the label stays readable.</summary>
    public static Control? CreateFill(MenuNode node, double approxWidth)
    {
        if (!Has(node))
            return null;
        var bmp = Load(node.CoverArtPath, (int)Math.Clamp(approxWidth * 3, 640, 1600));
        if (bmp is null)
            return null;
        var image = Sharp(new Image { Source = bmp, Stretch = Stretch.UniformToFill, IsHitTestVisible = false });
        var shade = new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.55), new GradientStop(Color.FromArgb(190, 0, 0, 0), 1) }
            }
        };
        var grid = new Grid { IsHitTestVisible = false, Children = { image, shade } };
        FadeIn(grid, 420);
        return grid;
    }

    /// <summary>0..1 fade-in progress for code-drawn menus (the radial ring): starts the first time the item is drawn.</summary>
    public static double FadeProgress(Guid id, double seconds = 0.35)
    {
        var start = FirstSeen.GetOrAdd(id, _ => Environment.TickCount64);
        var t = (Environment.TickCount64 - start) / 1000.0 / seconds;
        t = Math.Clamp(t, 0, 1);
        return 1 - Math.Pow(1 - t, 3);
    }
}
