using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace RadialLauncher.App.Views.XboxOne;

/// <summary>
/// Everything that moves in the Xbox One pages, in one place: the focus glide, a page sliding in, a panel or toast coming and going, the
/// shake of a wrong PIN, the spinning refresh icon and the shimmering placeholder of a card that is still loading. The pages and their helpers
/// (XboxOneUi, XboxOneShimmer, the toasts, the panels) call these, so a duration or an easing is changed here once. Nothing moves when the user asked for
/// reduced motion (<c>motion</c> is false): the control then jumps straight to its final state.
/// </summary>
internal static class XboxOneAnimation
{
    // ── timings of this theme ────────────────────────────────────────────────
    public static readonly TimeSpan Focus = XboxOneTokens.Move;                                   // the focus glide
    public static readonly TimeSpan Appear = XboxOneTokens.Page;                                    // a page or toast coming in
    public static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(200);                // a toast going out
    public static readonly TimeSpan ShakeTime = TimeSpan.FromMilliseconds(300);           // wrong PIN
    public static readonly TimeSpan ShimmerPeriod = TimeSpan.FromMilliseconds(1200);      // one sweep of the loading band
    public static readonly TimeSpan SpinStep = TimeSpan.FromMilliseconds(40);             // the refresh icon turns 24 degrees per step

    // ── transforms ───────────────────────────────────────────────────────────
    public static TransformOperations Scale(double s) =>
        TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"scale({s:0.####})"));

    public static TransformOperations Translate(double x, double y) =>
        TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"translate({x:0.##}px,{y:0.##}px)"));

    // ── focus glide ──────────────────────────────────────────────────────────
    /// <summary>Opacity and transform glide (the focus spring); nothing moves when reduced motion is on.</summary>
    public static T Smooth<T>(T c, bool motion, TimeSpan? duration = null) where T : Control
    {
        c.RenderTransformOrigin = RelativePoint.Center;
        c.RenderTransform = Scale(1);
        if (!motion)
            return c;
        var d = duration ?? Focus;
        c.Transitions = new Transitions
        {
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = d, Easing = new CubicEaseOut() },
            new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = d, Easing = new CubicEaseOut() }
        };
        return c;
    }

    // ── coming and going ─────────────────────────────────────────────────────
    /// <summary>The control starts (<paramref name="fromX"/>, <paramref name="fromY"/>) away and transparent, then glides to its place while fading in.</summary>
    public static void SlideIn(Control c, double fromX, double fromY, bool motion, TimeSpan? duration = null)
    {
        c.RenderTransformOrigin = RelativePoint.Center;
        if (!motion)
        {
            c.Opacity = 1;
            c.RenderTransform = Translate(0, 0);
            return;
        }

        var d = duration ?? Appear;
        c.Transitions = null;
        c.Opacity = 0;
        c.RenderTransform = Translate(fromX, fromY);
        Dispatcher.UIThread.Post(() =>
        {
            c.Transitions = new Transitions
            {
                new DoubleTransition { Property = Visual.OpacityProperty, Duration = d, Easing = new CubicEaseOut() },
                new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = d, Easing = new CubicEaseOut() }
            };
            c.Opacity = 1;
            c.RenderTransform = Translate(0, 0);
        }, DispatcherPriority.Render);
    }

    /// <summary>The control glides away by (<paramref name="toX"/>, <paramref name="toY"/>); returns when it has gone.</summary>
    public static async Task SlideOutAsync(Control c, double toX, double toY, bool motion, TimeSpan? duration = null)
    {
        if (!motion)
            return;
        var d = duration ?? Appear;
        c.Transitions = new Transitions { new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = d, Easing = new CubicEaseOut() } };
        c.RenderTransform = Translate(toX, toY);
        await Task.Delay(d);
    }

    /// <summary>Fades the control out (a toast leaving) and calls <paramref name="done"/> when it is invisible.</summary>
    public static void FadeOut(Control c, bool motion, Action done)
    {
        if (!motion)
        {
            done();
            return;
        }

        c.Transitions = new Transitions { new DoubleTransition { Property = Visual.OpacityProperty, Duration = Fade, Easing = new CubicEaseOut() } };
        c.Opacity = 0;
        var wait = new DispatcherTimer { Interval = Fade };
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            done();
        };
        wait.Start();
    }

    // ── wrong PIN ────────────────────────────────────────────────────────────
    /// <summary>The control shakes side to side (12 px, 4 cycles, 300 ms) and settles.</summary>
    public static void Shake(Control c, bool motion, Action? done = null)
    {
        if (!motion)
        {
            done?.Invoke();
            return;
        }

        var transitions = c.Transitions;
        c.Transitions = null;
        var start = Environment.TickCount64;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            var t = (Environment.TickCount64 - start) / ShakeTime.TotalMilliseconds;
            if (t >= 1)
            {
                timer.Stop();
                c.RenderTransform = Translate(0, 0);
                c.Transitions = transitions;
                done?.Invoke();
                return;
            }

            c.RenderTransform = Translate(12 * Math.Sin(2 * Math.PI * 4 * t), 0);
        };
        timer.Start();
    }


    // ── the refresh icon turning while the Store loads ───────────────────────
    /// <summary>Turns <paramref name="icon"/> while <paramref name="running"/> says so; it rests when it does not (or when motion is off). Returns the timer, or null.</summary>
    public static DispatcherTimer? Spin(Control icon, bool motion, Func<bool> running)
    {
        if (!motion || !running())
        {
            icon.RenderTransform = null;
            return null;
        }

        var angle = 0.0;
        var timer = new DispatcherTimer { Interval = SpinStep };
        timer.Tick += (_, _) =>
        {
            angle = (angle + 24) % 360;
            icon.RenderTransformOrigin = RelativePoint.Center;
            icon.RenderTransform = new RotateTransform(angle);
            if (!running())
            {
                timer.Stop();
                icon.RenderTransform = null;
            }
        };
        timer.Start();
        return timer;
    }

    // ── the loading shimmer ──────────────────────────────────────────────────
    private sealed class ShimmerEntry(Border box, LinearGradientBrush brush)
    {
        public Border Box { get; } = box;
        public LinearGradientBrush Brush { get; } = brush;
    }

    private static readonly List<ShimmerEntry> ShimmerBoxes = new();
    private static DispatcherTimer? _shimmerTimer;
    private static long _shimmerStart;

    /// <summary>How many shimmering boxes are on screen.</summary>
    public static int ShimmerCount => ShimmerBoxes.Count;

    /// <summary>A see-through box with a light band sweeping over it every 1.2 s. One timer drives every box and stops when none is on screen.</summary>
    public static Border Shimmer(double radius, bool motion)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(-0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 0.3, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(14, 255, 255, 255), 0),
                new GradientStop(Color.FromArgb(58, 255, 255, 255), 0.5),
                new GradientStop(Color.FromArgb(14, 255, 255, 255), 1)
            }
        };
        var box = new Border { CornerRadius = new CornerRadius(radius), Background = motion ? brush : new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), IsHitTestVisible = false };
        if (!motion)
            return box;

        var entry = new ShimmerEntry(box, brush);
        box.AttachedToVisualTree += (_, _) =>
        {
            if (!ShimmerBoxes.Contains(entry))
                ShimmerBoxes.Add(entry);
            EnsureShimmerTimer();
        };
        box.DetachedFromVisualTree += (_, _) =>
        {
            ShimmerBoxes.Remove(entry);
            if (ShimmerBoxes.Count == 0)
            {
                _shimmerTimer?.Stop();
                _shimmerTimer = null;
            }
        };
        return box;
    }

    private static void EnsureShimmerTimer()
    {
        if (_shimmerTimer is not null)
            return;
        _shimmerStart = Environment.TickCount64;
        _shimmerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _shimmerTimer.Tick += (_, _) =>
        {
            var phase = (Environment.TickCount64 - _shimmerStart) % (long)ShimmerPeriod.TotalMilliseconds / ShimmerPeriod.TotalMilliseconds;     // 0 → 1 every 1.2 s
            var x = -0.5 + 2 * phase;
            foreach (var e in ShimmerBoxes)
            {
                e.Brush.StartPoint = new RelativePoint(x - 0.5, 0, RelativeUnit.Relative);
                e.Brush.EndPoint = new RelativePoint(x + 0.5, 0.3, RelativeUnit.Relative);
            }
        };
        _shimmerTimer.Start();
    }
}
