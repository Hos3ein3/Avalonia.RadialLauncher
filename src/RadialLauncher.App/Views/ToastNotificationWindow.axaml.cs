using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using RadialLauncher.App.ViewModels;

namespace RadialLauncher.App.Views;

public partial class ToastNotificationWindow : Window
{
    private readonly DispatcherTimer _dismissTimer;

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

    public void ShowToast(string title, string message)
    {
        DataContext = new ToastNotificationViewModel
        {
            Title = title,
            Message = message
        };

        Topmost = true;
        ShowInTaskbar = false;
        PositionBottomRight();
        Show();
        PositionBottomRight();
        Dispatcher.UIThread.Post(PositionBottomRight, DispatcherPriority.Loaded);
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
        Position = new PixelPoint(
            Math.Max(area.X, area.Right - winW - margin),
            Math.Max(area.Y, area.Bottom - winH - margin));
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
        _dismissTimer.Stop();
        Close();
    }
}
