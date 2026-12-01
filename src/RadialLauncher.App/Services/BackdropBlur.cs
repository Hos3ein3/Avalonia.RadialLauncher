using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// Draws a blurred snapshot of the screen underneath a menu window. The blur radius follows
/// <see cref="AppSettings.BlurStrengthPercent"/> continuously (0% = nothing, fully transparent menu).
/// The layer sits *below* the menu content, so the menu opacity setting only affects the menu itself.
/// </summary>
internal static class BackdropBlur
{
    private const double MaxRadius = 30.0;

    private sealed class State
    {
        public required Canvas Canvas { get; init; }
        public required Image Image { get; init; }
        public required Border Fill { get; init; }
        public required Grid Root { get; init; }
        public Screen? Screen { get; set; }
        public double Extend { get; set; }
        public double Radius { get; set; }
        public bool Hooked { get; set; }
        public bool Revealed { get; set; }
        public Avalonia.Threading.DispatcherTimer? RevealTimer { get; set; }
    }

    private static readonly ConditionalWeakTable<Control, State> States = new();

    public static bool Apply(Window window, Control target, AppSettings settings, double? fillOpacity)
    {
        if (settings.BlurStrengthPercent <= 0 || !(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
        {
            Remove(target);
            return false;
        }

        var screen = ResolveScreen(window);
        if (screen is null)
        {
            Remove(target);
            return false;
        }

        var bitmap = ScreenCapture.TryCapture(screen);
        if (bitmap is null)
        {
            DebugLog($"capture failed: {ScreenCapture.LastError ?? "unknown"}");
            Remove(target);
            return false;
        }

        var state = GetOrCreate(window, target);
        if (state is null)
        {
            bitmap.Dispose();
            return false;
        }

        var radius = settings.BlurStrengthPercent / 100.0 * MaxRadius;
        var old = state.Image.Source as IDisposable;
        state.Image.Source = bitmap;
        old?.Dispose();

        state.Screen = screen;
        state.Extend = 0; // Keep a 1:1 mapping with the screen; oversizing shows up as a visible zoom.
        state.Radius = radius;
        state.Image.Effect = new BlurEffect { Radius = radius };

        var surface = WindowFocusHelper.ResolveThemeSurfaceColor();
        if (fillOpacity is { } fo)
        {
            state.Fill.Background = new SolidColorBrush(surface);
            state.Fill.Opacity = Math.Clamp(fo, 0.0, 1.0);
        }
        else
        {
            var dim = (byte)Math.Clamp(Math.Round(6 + (settings.BlurStrengthPercent / 100.0) * 60), 6, 70);
            state.Fill.Background = new SolidColorBrush(Color.FromArgb(dim, surface.R, surface.G, surface.B));
            state.Fill.Opacity = 1.0;
        }

        // Until the window has its final position/size the snapshot would be drawn at its raw bitmap size
        // and offset, which looks like a zoomed-in part of the background. Keep it invisible, give it the
        // right size straight away, and fade it in once the window has settled.
        var unit = WindowFocusHelper.UnitsPerDip(window.RenderScaling);
        state.Image.Width = screen.Bounds.Width / unit;
        state.Image.Height = screen.Bounds.Height / unit;
        state.Revealed = false;
        state.Image.Opacity = 0;
        state.Canvas.IsVisible = true;
        state.Fill.IsVisible = true;
        HookWindow(window, target, state);

        state.RevealTimer?.Stop();
        var reveal = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        reveal.Tick += (_, _) =>
        {
            reveal.Stop();
            state.Revealed = true;
            UpdateLayout(window, state);
            state.Image.Opacity = 1;
        };
        state.RevealTimer = reveal;
        reveal.Start();
        return true;
    }

    public static void Remove(Control target)
    {
        if (!States.TryGetValue(target, out var state))
            return;

        state.RevealTimer?.Stop();
        state.Revealed = false;
        state.Canvas.IsVisible = false;
        state.Fill.IsVisible = false;
        var old = state.Image.Source as IDisposable;
        state.Image.Source = null;
        old?.Dispose();
    }

    private static State? GetOrCreate(Window window, Control target)
    {
        if (States.TryGetValue(target, out var existing))
            return existing;

        var image = new Image
        {
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        image.Transitions = new Avalonia.Animation.Transitions
        {
            new Avalonia.Animation.DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) }
        };
        var canvas = new Canvas { ClipToBounds = true, IsHitTestVisible = false };
        canvas.Children.Add(image);
        var fill = new Border { IsHitTestVisible = false };
        var root = new Grid();

        Control? original;
        if (ReferenceEquals(target, window))
        {
            original = window.Content as Control;
            window.Content = null;
        }
        else if (target is Border border)
        {
            original = border.Child;
            border.Child = null;
            border.ClipToBounds = true;

            var p = border.Padding;
            var bleed = new Thickness(-p.Left, -p.Top, -p.Right, -p.Bottom);
            canvas.Margin = bleed;
            fill.Margin = bleed;
        }
        else
        {
            return null;
        }

        root.Children.Add(canvas);
        root.Children.Add(fill);
        if (original is not null)
            root.Children.Add(original);

        if (ReferenceEquals(target, window))
            window.Content = root;
        else
            ((Border)target).Child = root;

        var state = new State { Canvas = canvas, Image = image, Fill = fill, Root = root };
        States.Add(target, state);
        return state;
    }

    private static void HookWindow(Window window, Control target, State state)
    {
        if (state.Hooked)
            return;
        state.Hooked = true;

        void Refresh(object? s, EventArgs e) => UpdateLayout(window, state);
        window.PositionChanged += (_, _) => UpdateLayout(window, state);
        window.Opened += Refresh;
        // The screenshot is ~20 MB for a 4K screen: free it as soon as the window is gone instead of waiting for the GC.
        window.Closed += (_, _) =>
        {
            var old = state.Image.Source as IDisposable;
            state.Image.Source = null;
            old?.Dispose();
        };
        state.Canvas.LayoutUpdated += Refresh;
    }

    private static void UpdateLayout(Window window, State state)
    {
        if (state.Screen is null || state.Image.Source is null || !state.Revealed)
            return;

        var canvas = state.Canvas;
        if (canvas.Bounds.Width <= 0 || canvas.Bounds.Height <= 0 || !window.IsVisible)
            return;

        var scale = WindowFocusHelper.UnitsPerDip(window.RenderScaling);
        var b = state.Screen.Bounds;
        var origin = canvas.PointToScreen(new Point(0, 0));

        var cx = origin.X + (int)(canvas.Bounds.Width * scale / 2);
        var cy = origin.Y + (int)(canvas.Bounds.Height * scale / 2);
        var onScreen = b.Contains(new PixelPoint(cx, cy));
        state.Image.IsVisible = onScreen;
        if (!onScreen)
            return;

        // A UI-scale transform above the canvas would magnify the snapshot; work in the canvas' local units.
        var k = 1.0;
        if (canvas.TransformToVisual(window) is { } m && m.M11 > 0.01)
            k = m.M11;

        var e = state.Extend;
        var width = (b.Width / scale / k) + (2 * e);
        var height = (b.Height / scale / k) + (2 * e);
        var left = -((origin.X - b.X) / scale / k) - e;
        var top = -((origin.Y - b.Y) / scale / k) - e;
        if (state.Image.Effect is BlurEffect be && Math.Abs(be.Radius - (state.Radius / k)) > 0.01)
            state.Image.Effect = new BlurEffect { Radius = state.Radius / k };

        if (Math.Abs(state.Image.Width - width) > 0.01 || Math.Abs(state.Image.Height - height) > 0.01)
        {
            state.Image.Width = width;
            state.Image.Height = height;
        }

        if (Math.Abs(Canvas.GetLeft(state.Image) - left) > 0.01 || Math.Abs(Canvas.GetTop(state.Image) - top) > 0.01 ||
            double.IsNaN(Canvas.GetLeft(state.Image)))
        {
            Canvas.SetLeft(state.Image, left);
            Canvas.SetTop(state.Image, top);
        }
    }

    internal static void DebugLog(string line)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadialLauncher", "logs");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "backdrop-debug.log"), $"{DateTime.Now:HH:mm:ss.fff} {line}{Environment.NewLine}");
        }
        catch { }
    }

    private static Screen? ResolveScreen(Window window)
    {
        var screens = window.Screens;
        Screen? screen = null;
        try
        {
            screen = screens.ScreenFromWindow(window);
            if (screen is null && window.IsVisible == false)
                screen = screens.ScreenFromPoint(window.Position);
        }
        catch
        {
            // fall through to primary
        }

        return screen ?? screens.Primary ?? screens.All.FirstOrDefault();
    }
}
