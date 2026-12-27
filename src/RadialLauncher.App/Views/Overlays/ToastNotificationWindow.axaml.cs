using RadialLauncher.Core.Models;
using RadialLauncher.App.Services;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using RadialLauncher.App.ViewModels;

namespace RadialLauncher.App.Views;

public partial class ToastNotificationWindow : Window
{
    private readonly DispatcherTimer _dismissTimer;
    private ScreenCorner _corner = ScreenCorner.BottomRight;

    public ToastNotificationWindow()
    {
        InitializeComponent();
        Opened += (_, _) => PositionBottomRight();
        SizeChanged += (_, _) =>
        {
            if (IsVisible)
                PositionBottomRight();
        };
        _dismissTimer = new DispatcherTimer(TimeSpan.FromSeconds(5), DispatcherPriority.Background, (_, _) =>
        {
            _dismissTimer?.Stop();
            Close();
        });
    }

    public void ShowToast(string title, string message, AppSettings? settings = null)
    {
        if (settings is not null)
        {
            UiScale.Apply(this, settings, baseWidth: Math.Clamp(settings.ToastWidthPx, 260, 560));
            _corner = settings.ToastPosition;
            _dismissTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(settings.ToastDurationSeconds, 1, 30));
            Opacity = settings.HighContrastTheme ? 1.0 : Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);
        }

        DataContext = new ToastNotificationViewModel
        {
            Title = title,
            Message = message
        };

        Topmost = true;
        ShowInTaskbar = false;
        Show();
        WindowFocusHelper.KeepOnTop(this);                     // above every window, the menus too
        PositionBottomRight();
        Dispatcher.UIThread.Post(PositionBottomRight, DispatcherPriority.Loaded);
        Dispatcher.UIThread.Post(PositionBottomRight, DispatcherPriority.Render);
        _dismissTimer.Start();
    }

    private void PositionBottomRight()
    {
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen is null)
            return;

        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        var margin = (int)Math.Round(20 * scale);

        var logicalW = Bounds.Width > 1 ? Bounds.Width : Width;
        var logicalH = Bounds.Height > 1 ? Bounds.Height : DesiredSize.Height;
        if (logicalH <= 1)
        {
            Measure(new Size(logicalW, double.PositiveInfinity));
            logicalH = DesiredSize.Height;
        }
        if (logicalH <= 1)
            logicalH = 120;

        var winW = (int)Math.Round(logicalW * scale);
        var winH = (int)Math.Round(logicalH * scale);
        var right = _corner is ScreenCorner.TopRight or ScreenCorner.BottomRight;
        var bottom = _corner is ScreenCorner.BottomLeft or ScreenCorner.BottomRight;
        Position = new PixelPoint(
            right ? Math.Max(area.X, area.Right - winW - margin) : area.X + margin,
            bottom ? Math.Max(area.Y, area.Bottom - winH - margin) : area.Y + margin);
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
        _dismissTimer.Stop();
        Close();
    }
}
