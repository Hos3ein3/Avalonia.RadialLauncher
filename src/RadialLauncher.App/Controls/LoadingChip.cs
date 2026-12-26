using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Services;

namespace RadialLauncher.App.Controls;

/// <summary>Five dots chasing each other round a circle, like the Windows 10/11 busy ring.</summary>
public sealed class DotsSpinner : Control
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    public static readonly StyledProperty<IBrush?> BrushProperty = AvaloniaProperty.Register<DotsSpinner, IBrush?>(nameof(Brush), Brushes.White);
    public IBrush? Brush { get => GetValue(BrushProperty); set => SetValue(BrushProperty, value); }

    public DotsSpinner()
    {
        Width = Height = 26;
        _timer.Tick += (_, _) => InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _timer.Start(); }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) { base.OnDetachedFromVisualTree(e); _timer.Stop(); }

    /// <summary>Angle (0..1 of a turn) of dot <paramref name="index"/> at <paramref name="t"/> seconds: they speed up and slow down, each a little later than the one before.</summary>
    public static double Phase(double t, int index)
    {
        var u = ((t - index * 0.09) % 2.0 + 2.0) % 2.0 / 2.0;       // one round takes two seconds
        return u < 0.5 ? 0.5 * Math.Pow(u * 2, 2) * 1.0 + 0.0 : 0.5 + 0.5 * (1 - Math.Pow(1 - (u - 0.5) * 2, 2));
    }

    public override void Render(DrawingContext context)
    {
        var t = _clock.Elapsed.TotalSeconds;
        var c = new Point(Bounds.Width / 2, Bounds.Height / 2);
        var r = Math.Min(Bounds.Width, Bounds.Height) / 2 - 3;
        for (var i = 0; i < 5; i++)
        {
            var a = Phase(t, i) * Math.PI * 2 - Math.PI / 2;
            context.DrawEllipse(Brush, null, new Point(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r), 2.6, 2.6);
        }
    }
}

/// <summary>A dimmed veil with the busy ring over one card, shown while that card's information is fetched (see <see cref="CardLoading"/>).</summary>
public sealed class CardLoadingOverlay : Border
{
    private readonly RadialLauncher.Core.Models.MenuNode _node;
    private readonly DotsSpinner _spinner = new() { Width = 30, Height = 30, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

    public CardLoadingOverlay(RadialLauncher.Core.Models.MenuNode node)
    {
        _node = node;
        Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0));
        IsHitTestVisible = false;
        Child = _spinner;
        Refresh();
    }

    public void Refresh() => IsVisible = CardLoading.IsLoading(_node);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        CardLoading.Changed += OnChanged;
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        CardLoading.Changed -= OnChanged;
    }

    private void OnChanged() => Dispatcher.UIThread.Post(Refresh);
}
