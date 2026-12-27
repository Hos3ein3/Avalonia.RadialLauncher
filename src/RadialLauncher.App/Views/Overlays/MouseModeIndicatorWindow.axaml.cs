using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace RadialLauncher.App.Views;

public partial class MouseModeIndicatorWindow : Window
{
    public event Action? OpenOskRequested;
    public event Action? ExitMouseModeRequested;

    public MouseModeIndicatorWindow()
    {
        InitializeComponent();
        Opened += (_, _) => PositionTopCenter();
    }

    public void ApplyAppearance(RadialLauncher.Core.Models.AppSettings settings)
    {
        RadialLauncher.App.Services.UiScale.Apply(this, settings);
        Opacity = settings.HighContrastTheme ? 1.0 : Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);
    }

    public void SetChordHint(string chord)
    {
        StatusText.Text = $"Gamepad Mouse Active ({chord} to exit)";
    }

    private void PositionTopCenter()
    {
        var screen = Screens.Primary;
        if (screen is null) return;
        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        var w = Bounds.Width > 0 ? Bounds.Width : 340;
        Position = new PixelPoint(
            area.X + (int)((area.Width - w * scale) / 2),
            area.Y + (int)(16 * scale));
    }

    private void OnOpenOskClicked(object? sender, RoutedEventArgs e) => OpenOskRequested?.Invoke();
    private void OnExitMouseModeClicked(object? sender, RoutedEventArgs e) => ExitMouseModeRequested?.Invoke();
}
