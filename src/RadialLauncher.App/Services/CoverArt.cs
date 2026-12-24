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

    /// <summary>Decoded at a modest size (keeps big posters from using lots of memory); cached by file and size.</summary>
    public static Bitmap? Load(string? path, int width = 480)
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
        var bmp = Load(node.CoverArtPath, (int)Math.Clamp(size * 2, 96, 720));
        if (bmp is null)
            return null;

        var image = new Image { Source = bmp, Stretch = Stretch.UniformToFill, IsHitTestVisible = false };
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

    /// <summary>0..1 fade-in progress for code-drawn menus (the radial ring): starts the first time the item is drawn.</summary>
    public static double FadeProgress(Guid id, double seconds = 0.35)
    {
        var start = FirstSeen.GetOrAdd(id, _ => Environment.TickCount64);
        var t = (Environment.TickCount64 - start) / 1000.0 / seconds;
        t = Math.Clamp(t, 0, 1);
        return 1 - Math.Pow(1 - t, 3);
    }
}
