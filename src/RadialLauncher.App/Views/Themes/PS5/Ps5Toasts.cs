using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.PS5;

/// <summary>
/// PlayStation 5 notifications: rounded glass cards (about 420x96) with an icon, a title and a line of text, at the top-left of the screen.
/// A card slides in from the left (40 px, fade, 250 ms), stays for the toast time (5 s by default) and fades out (300 ms).
/// At most three are on screen, 12 px apart; more wait in a queue. They never take the focus.
/// </summary>
public static class Ps5Toasts
{
    public const int MaxVisible = 3;
    public const double CardWidth = 420;
    public const double CardHeight = 96;
    public const double Gap = 12;
    private static readonly TimeSpan FadeOut = TimeSpan.FromMilliseconds(300);

    private sealed record Pending(string Title, string Message, NotificationKind Kind);

    private static readonly Queue<Pending> Queue = new();
    private static readonly List<Border> Cards = new();
    private static StackPanel? _stack;
    private static Window? _window;
    private static AppSettings _settings = new();

    public static int VisibleCount => Cards.Count;
    public static int QueuedCount => Queue.Count;

    /// <summary>Shows a toast now, or queues it when three are already showing. Safe to call from any thread.</summary>
    public static void Show(string title, string message, NotificationKind kind, AppSettings settings)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => Show(title, message, kind, settings));
            return;
        }

        Ps5Tokens.Use(ThemeTokens.PlayStation5);
        _settings = settings;
        Queue.Enqueue(new Pending(title, message, kind));
        Pump();
    }

    /// <summary>Closes everything at once (used by tests and when the app quits).</summary>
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

        _stack = new StackPanel { Spacing = Gap, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(16) };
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
            FontFamily = new FontFamily(Ps5Tokens.FontFamilyName),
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

    /// <summary>Top-left of the screen, inside the title-safe margin.</summary>
    private static void Position()
    {
        if (_window is null)
            return;
        var screen = _window.Screens.Primary ?? _window.Screens.All.FirstOrDefault();
        if (screen is null)
            return;
        var area = screen.Bounds;
        var margin = (int)Math.Round(area.Width * Ps5Tokens.SafeMarginRatio * 0.6);
        _window.Position = new PixelPoint(area.X + margin, area.Y + (int)Math.Round(area.Height * 0.04));
    }

    internal static (string Glyph, Color Tint) Look(NotificationKind kind) => kind switch
    {
        NotificationKind.ControllerConnected => ("builtin:games", Color.Parse("#2E9E5B")),
        NotificationKind.ControllerDisconnected => ("builtin:games", Color.Parse("#8A8F9C")),
        NotificationKind.LowBattery => ("builtin:battery", Color.Parse("#E5A23A")),
        NotificationKind.Store => ("builtin:store", Ps5Tokens.Accent),
        NotificationKind.Warning => ("ui:warning", Ps5Tokens.DangerAccent),
        _ => ("ui:info", Ps5Tokens.Accent)
    };

    /// <summary>The card itself; also used by the Notification Center so a notification looks the same everywhere.</summary>
    internal static Border BuildCard(string title, string message, NotificationKind kind)
    {
        var (glyph, tint) = Look(kind);
        var icon = new Border
        {
            Width = 56,
            Height = 56,
            CornerRadius = new CornerRadius(28),
            Background = new SolidColorBrush(Color.FromArgb(70, tint.R, tint.G, tint.B)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new PathIcon { Data = RadialLauncher.App.Controls.BuiltInIcons.GetGeometry(glyph), Width = 28, Height = 28, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        var texts = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 0,
            Children =
            {
                Ps5Ui.Text(title, Ps5Tokens.CaptionSize, FontWeight.SemiBold),
                Ps5Ui.Text(message, Ps5Tokens.CaptionSize - 2, color: Ps5Tokens.TextSecondary)
            }
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 16 };
        Grid.SetColumn(texts, 1);
        row.Children.Add(icon);
        row.Children.Add(texts);
        return new Border
        {
            Width = CardWidth,
            Height = CardHeight,
            Padding = new Thickness(20, 0),
            CornerRadius = new CornerRadius(Ps5Tokens.CardRadius + 4),
            Background = new SolidColorBrush(Color.FromArgb(225, 22, 27, 44)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            BoxShadow = new BoxShadows(new BoxShadow { Blur = 28, OffsetY = 8, Color = Color.FromArgb(110, 0, 0, 0) }),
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
        card.RenderTransformOrigin = RelativePoint.Center;
        Cards.Add(card);
        _stack.Children.Add(card);
        Ps5Animation.SlideIn(card, -40, 0, motion);

        var stay = TimeSpan.FromSeconds(Math.Clamp(_settings.ToastDurationSeconds, 1, 30));
        var timer = new DispatcherTimer { Interval = stay };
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

        Ps5Animation.FadeOut(card, motion, () => Remove(card));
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
