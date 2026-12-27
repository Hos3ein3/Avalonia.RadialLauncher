using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// Switch 2 notifications: a flat dark panel at the bottom-centre with a green bar on its left, the title in bold and a line of text.
/// It slides down (200 ms), stays for the toast time (5 s by default) and fades out (250 ms). At most three show at once, stacked; more wait in a
/// queue. They never take the focus. The same card (<see cref="BuildCard"/>) is used by the Guide's notification list.
/// </summary>
public static class Switch2Toasts
{
    public const int MaxVisible = 3;
    public const double CardWidth = 560;
    public const double CardHeight = 88;
    public const double Gap = 8;
    private static readonly TimeSpan FadeOut = TimeSpan.FromMilliseconds(250);

    private sealed record Pending(string Title, string Message, NotificationKind Kind);

    private static readonly Queue<Pending> Queue = new();
    private static readonly List<Border> Cards = new();
    private static StackPanel? _stack;
    private static Window? _window;
    private static AppSettings _settings = new();

    public static int VisibleCount => Cards.Count;
    public static int QueuedCount => Queue.Count;

    public static void Show(string title, string message, NotificationKind kind, AppSettings settings)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => Show(title, message, kind, settings));
            return;
        }

        Switch2Tokens.Apply(settings);
        _settings = settings;
        Queue.Enqueue(new Pending(title, message, kind));
        Pump();
    }

    public static void Reset()
    {
        Queue.Clear();
        Cards.Clear();
        _stack = null;
        _window?.Close();
        _window = null;
    }

    private static void Pump()
    {
        while (Cards.Count < MaxVisible && Queue.Count > 0)
            Present(Queue.Dequeue());
    }

    private static void EnsureWindow()
    {
        if (_window is not null)
            return;

        _stack = new StackPanel { Spacing = Gap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(16) };
        _window = new Window
        {
            Title = "Notification",
            Width = CardWidth + 32,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            SystemDecorations = SystemDecorations.None,
            ExtendClientAreaToDecorationsHint = true,
            ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome,
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
            Background = Brushes.Transparent,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            Focusable = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            FontFamily = new FontFamily(Switch2Tokens.FontFamilyName),
            Content = _stack
        };
        _window.SizeChanged += (_, _) => Position();
        _window.Closed += (_, _) =>
        {
            _window = null;
            _stack = null;
            Cards.Clear();
        };
        UiScale.Apply(_window, _settings, baseWidth: CardWidth + 32);
        _window.Show();
        WindowFocusHelper.KeepOnTop(_window);                 // above every window, the menus too
        Position();
    }

    /// <summary>Top-centre of the screen, a little below its edge.</summary>
    private static void Position()
    {
        if (_window is null)
            return;
        var screen = _window.Screens.Primary ?? _window.Screens.All.FirstOrDefault();
        if (screen is null)
            return;
        var area = screen.Bounds;
        var width = (int)Math.Round(_window.Bounds.Width * screen.Scaling);
        var height = (int)Math.Round(_window.Bounds.Height * screen.Scaling);
        _window.Position = new PixelPoint(area.X + Math.Max(0, (area.Width - width) / 2), area.Y + (int)Math.Round(area.Height * 0.04));
    }

    internal static (string Glyph, Color Block) Look(NotificationKind kind) => kind switch
    {
        NotificationKind.ControllerConnected => ("builtin:games", Color.Parse("#00A9C7")),
        NotificationKind.ControllerDisconnected => ("builtin:games", Color.Parse("#7A7A85")),
        NotificationKind.LowBattery => ("builtin:battery", Color.Parse("#F08A1C")),
        NotificationKind.Store => ("builtin:store", Color.Parse("#F08A1C")),
        NotificationKind.Warning => ("ui:warning", Color.Parse("#E60012")),
        _ => ("ui:info", Color.Parse("#00A9C7"))
    };

    /// <summary>The card: a rounded surface (white on the light theme, dark grey on the dark one) with a round coloured icon on its left and two lines of text.</summary>
    public static Border BuildCard(string title, string message, NotificationKind kind, double width = CardWidth)
    {
        var (glyph, block) = Look(kind);
        var ball = new Border
        {
            Width = CardHeight - 24,
            Height = CardHeight - 24,
            CornerRadius = new CornerRadius(CardHeight),
            Margin = new Thickness(16, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(block),
            BoxShadow = new BoxShadows(new BoxShadow { Blur = 16, OffsetY = 4, Color = Color.FromArgb(46, 0, 0, 0) }),
            Child = new PathIcon { Data = BuiltInIcons.GetGeometry(glyph), Width = 30, Height = 30, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        var texts = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(18, 0, 28, 0),
            Children =
            {
                Switch2Ui.Text(title, 25, FontWeight.SemiBold),
                Switch2Ui.Text(message, 22, color: Switch2Tokens.TextSecondary)
            }
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(texts, 1);
        row.Children.Add(ball);
        row.Children.Add(texts);
        return new Border
        {
            Width = width,
            Height = CardHeight,
            ClipToBounds = true,
            CornerRadius = new CornerRadius(CardHeight / 2),
            Background = new SolidColorBrush(Switch2Tokens.Light ? Colors.White : Color.Parse("#2E2E38")),
            BorderBrush = new SolidColorBrush(Switch2Tokens.Ink(Switch2Tokens.Light ? (byte)30 : (byte)50)),
            BorderThickness = new Thickness(1),
            BoxShadow = new BoxShadows(new BoxShadow { Blur = 24, OffsetY = 6, Color = Color.FromArgb(Switch2Tokens.Light ? (byte)60 : (byte)130, 0, 0, 0) }),
            Child = row
        };
    }

    private static void Present(Pending toast)
    {
        EnsureWindow();
        if (_stack is null)
            return;

        var card = BuildCard(toast.Title, toast.Message, toast.Kind);
        var motion = !_settings.ReduceAnimation;
        Cards.Add(card);
        _stack.Children.Add(card);
        Switch2Animation.SlideIn(card, 0, -30, motion, TimeSpan.FromMilliseconds(250));        // slides down from the top 30 px with a fade (250 ms)

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Clamp(_settings.ToastDurationSeconds, 1, 30)) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Dismiss(card, motion);
        };
        timer.Start();
    }

    private static void Dismiss(Border card, bool motion)
    {
        if (!Cards.Contains(card))
            return;
        if (!motion)
        {
            Remove(card);
            return;
        }

        Switch2Animation.FadeOut(card, motion, () => Remove(card));
    }

    private static void Remove(Border card)
    {
        Cards.Remove(card);
        _stack?.Children.Remove(card);
        Pump();
        if (Cards.Count == 0 && Queue.Count == 0)
        {
            _window?.Close();
            _window = null;
            _stack = null;
        }
    }
}
