using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>The built-in picture viewer: full screen, next / previous, slideshow, fit / fill. Keyboard, mouse and controller.</summary>
public sealed class ImageViewerWindow : Window
{
    private readonly IReadOnlyList<string> _files;
    private int _index;
    private readonly Image _front = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _caption = new() { Foreground = Brushes.White, FontSize = 18, FontWeight = FontWeight.SemiBold };
    private readonly Button _slideBtn = new() { Content = "Slideshow", MinHeight = 44, MinWidth = 120 };
    private DispatcherTimer? _slide;
    private bool _fill;

    public ImageViewerWindow(IReadOnlyList<string> files, int index, AppSettings? settings)
    {
        _files = files;
        _index = Math.Clamp(index, 0, Math.Max(0, files.Count - 1));
        Title = "Gallery";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = Brushes.Black;
        WindowFocusHelper.PositionFullScreen(this, settings ?? new AppSettings());
        WindowFocusHelper.ApplyHideShell(this, settings ?? new AppSettings());
        DialogOverlay.Register(this, always: true, Controller);

        _front.Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(350), Easing = new CubicEaseOut() } };
        Button B(string text, Action act)
        {
            var b = new Button { Content = text, MinHeight = 44, MinWidth = 100 };
            b.Click += (_, _) => act();
            return b;
        }

        _slideBtn.Click += (_, _) => ToggleSlideshow();
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 26),
            Children = { B("◀  Previous", () => Step(-1)), _slideBtn, B("Fit / Fill", ToggleFill), B("Next  ▶", () => Step(1)), B("Close", Close) }
        };
        var top = new Border
        {
            VerticalAlignment = VerticalAlignment.Top,
            Padding = new Thickness(28, 18),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(170, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) }
            },
            Child = _caption
        };
        Content = new Grid { Children = { _front, top, bar } };

        KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Left: Step(-1); break;
                case Key.Right: Step(1); break;
                case Key.Space: ToggleSlideshow(); break;
                case Key.F: ToggleFill(); break;
                case Key.Escape: case Key.Back: Close(); break;
            }
        };
        Closed += (_, _) => _slide?.Stop();
        Opened += (_, _) => { Show(_index); Activate(); };
    }

    private void Show(int index)
    {
        _index = (index + _files.Count) % _files.Count;
        var path = _files[_index];
        try
        {
            using var fs = File.OpenRead(path);
            var bmp = Bitmap.DecodeToWidth(fs, 3000);
            _front.Opacity = 0;
            _front.Source = bmp;
            _front.Opacity = 1;
        }
        catch
        {
            _front.Source = null;
        }

        _caption.Text = $"{Path.GetFileNameWithoutExtension(path)}   ({_index + 1} / {_files.Count})";
    }

    private void Step(int d) => Show(_index + d);

    private void ToggleFill()
    {
        _fill = !_fill;
        _front.Stretch = _fill ? Stretch.UniformToFill : Stretch.Uniform;
    }

    private void ToggleSlideshow()
    {
        if (_slide is { IsEnabled: true })
        {
            _slide.Stop();
            _slideBtn.Content = "Slideshow";
            return;
        }

        _slide ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _slide.Tick -= SlideTick;
        _slide.Tick += SlideTick;
        _slide.Start();
        _slideBtn.Content = "Stop slideshow";
    }

    private void SlideTick(object? s, EventArgs e) => Step(1);

    /// <summary>Controller: D-pad / bumpers browse, A slideshow, X fit / fill, B closes.</summary>
    private bool Controller(string button)
    {
        switch (button)
        {
            case "DpadLeft" or "LB": Step(-1); return true;
            case "DpadRight" or "RB": Step(1); return true;
            case "FaceBottom": ToggleSlideshow(); return true;
            case "FaceLeft": ToggleFill(); return true;
            case "FaceRight" or "Back" or "Start": Close(); return true;
        }

        return true;
    }
}
