using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>Full-screen, borderless screen saver: a built-in animation or a slideshow of pictures. Any key, click, mouse move or controller input ends it.</summary>
public sealed class ScreenSaverWindow : Window
{
    private readonly ScreenSaverSettings _s;
    private readonly AppSettings _app;
    private readonly List<string> _pictures = new();
    private readonly Image _a = new() { Stretch = Stretch.UniformToFill, Opacity = 0 };
    private readonly Image _b = new() { Stretch = Stretch.UniformToFill, Opacity = 0 };
    private readonly TextBlock _clock = new() { Foreground = Brushes.White, FontSize = 34, FontWeight = FontWeight.Light, Opacity = 0.85, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private DispatcherTimer? _slideTimer, _tick;
    private int _next;
    private bool _flip;
    private DateTime _shownAt;
    private Point? _lastPointer;
    private IDisposable? _skipReg;
    private bool _ending;

    public static ScreenSaverWindow Start(AppSettings app, IEnumerable<string>? extraPictureFolders = null)
    {
        var w = new ScreenSaverWindow(app, extraPictureFolders);
        w.Show();
        return w;
    }

    public ScreenSaverWindow(AppSettings app, IEnumerable<string>? extraPictureFolders)
    {
        _app = app;
        _s = app.ScreenSaver;
        Title = "RadialLauncher screen saver";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = Brushes.Black;
        Cursor = new Cursor(StandardCursorType.None);
        WindowFocusHelper.PositionFullScreen(this, app);
        WindowFocusHelper.ApplyHideShell(this, app);

        var root = new Grid();
        if (_s.Mode == ScreenSaverMode.Slideshow && LoadPictures(extraPictureFolders))
        {
            foreach (var img in new[] { _a, _b })
            {
                img.RenderTransformOrigin = RelativePoint.Center;
                img.Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(1400), Easing = new CubicEaseInOut() } };
                root.Children.Add(img);
            }
        }
        else
        {
            var id = ScreenSaverAnimations.Find(_s.AnimationId).Id;
            Control art = id is "starfield" or "bubbles" or "clock"
                ? new ScreenSaverArtControl(id)
                : new SplashAnimationControl(id, app) { Loop = true };
            root.Children.Add(art);
        }

        if (_s.DimPercent > 0)
            root.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb((byte)(_s.DimPercent * 2.55), 0, 0, 0)), IsHitTestVisible = false });
        if (_s.ShowClock && !(_s.Mode == ScreenSaverMode.Animation && _s.AnimationId == "clock"))
            root.Children.Add(_clock);
        Content = root;

        KeyDown += (_, _) => End();
        PointerPressed += (_, _) => End();
        PointerWheelChanged += (_, _) => End();
        PointerMoved += (_, e) =>
        {
            var p = e.GetPosition(this);
            if (_lastPointer is { } prev && (Math.Abs(p.X - prev.X) + Math.Abs(p.Y - prev.Y)) > 8 && (DateTime.UtcNow - _shownAt).TotalMilliseconds > 700)
                End();
            _lastPointer = p;
        };
        Opened += (_, _) =>
        {
            _shownAt = DateTime.UtcNow;
            _skipReg = SplashSkipHub.Register(() => Dispatcher.UIThread.Post(End));
            Activate();
            if (_pictures.Count > 0)
            {
                ShowNextPicture();
                _slideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(_s.SlideSeconds) };
                _slideTimer.Tick += (_, _) => ShowNextPicture();
                _slideTimer.Start();
            }

            _tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _tick.Tick += (_, _) => UpdateClock();
            _tick.Start();
            UpdateClock();
        };
        Closed += (_, _) => { _slideTimer?.Stop(); _tick?.Stop(); _skipReg?.Dispose(); };
    }

    private bool LoadPictures(IEnumerable<string>? extraFolders)
    {
        var folders = new List<string>();
        if (!string.IsNullOrWhiteSpace(_s.SlideshowFolder))
            folders.Add(_s.SlideshowFolder);
        else if (extraFolders is not null)
            folders.AddRange(extraFolders);
        foreach (var f in folders.Where(Directory.Exists))
        {
            try
            {
                _pictures.AddRange(Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories)
                    .Where(p => SplashAssetsService.ImageExtensions.Contains(Path.GetExtension(p)) && !p.Contains($"{Path.DirectorySeparatorChar}Controllers{Path.DirectorySeparatorChar}")));
            }
            catch { }
        }

        if (_s.Shuffle)
        {
            var rnd = new Random();
            for (var i = _pictures.Count - 1; i > 0; i--)
            {
                var j = rnd.Next(i + 1);
                (_pictures[i], _pictures[j]) = (_pictures[j], _pictures[i]);
            }
        }

        return _pictures.Count > 0;      // no pictures: falls back to the animation
    }

    private void ShowNextPicture()
    {
        if (_pictures.Count == 0)
            return;
        var path = _pictures[_next++ % _pictures.Count];
        Bitmap? bmp = null;
        try
        {
            using var fs = File.OpenRead(path);
            bmp = Bitmap.DecodeToWidth(fs, 2560);
        }
        catch { }
        if (bmp is null)
            return;

        var incoming = _flip ? _a : _b;
        var outgoing = _flip ? _b : _a;
        _flip = !_flip;
        incoming.Source = bmp;
        incoming.RenderTransform = null;
        incoming.Opacity = 1;
        outgoing.Opacity = 0;
        if (_s.KenBurns)
            AnimateZoom(incoming, _s.SlideSeconds + 2);
    }

    private static void AnimateZoom(Image img, double seconds)
    {
        var start = DateTime.UtcNow;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        timer.Tick += (_, _) =>
        {
            var k = Math.Clamp((DateTime.UtcNow - start).TotalSeconds / seconds, 0, 1);
            var scale = 1.0 + (0.10 * k);
            img.RenderTransform = new ScaleTransform(scale, scale);
            if (k >= 1 || !img.IsVisible)
                timer.Stop();
        };
        timer.Start();
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToString("t");
        // moves a little every minute so a static clock never burns into an OLED screen
        var w = Math.Max(300, Bounds.Width - 220);
        var h = Math.Max(300, Bounds.Height - 120);
        _clock.Margin = new Thickness(40 + ((now.Minute * 37) % (int)w), 30 + ((now.Minute * 53) % (int)h), 0, 0);
    }

    public void End()
    {
        if (_ending)
            return;
        _ending = true;
        Close();
    }
}
