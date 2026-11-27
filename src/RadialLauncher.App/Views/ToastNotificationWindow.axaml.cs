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
        _dismissTimer.Start();
    }

    private void PositionBottomRight()
    {
        var screen = Screens.Primary;
        if (screen is null)
            return;

        var area = screen.WorkingArea;
        var margin = (int)Math.Round(20 * screen.Scaling);
        var winW = (int)Math.Round(Width * screen.Scaling);
        var winH = (int)Math.Round(120 * screen.Scaling);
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
