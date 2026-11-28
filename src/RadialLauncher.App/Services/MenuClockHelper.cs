using System.Globalization;
using Avalonia.Controls;
using Avalonia.Threading;

namespace RadialLauncher.App.Services;

public static class MenuClockHelper
{
    public static string FormatNow(bool compact = false) => compact
        ? DateTime.Now.ToString("ddd d MMM  HH:mm", CultureInfo.CurrentCulture)
        : DateTime.Now.ToString("dddd, d MMMM 'of' yyyy  •  HH:mm:ss", CultureInfo.CurrentCulture);

    public static DispatcherTimer? AttachClock(
        TextBlock target,
        Control? container,
        bool enabled,
        int clockScalePercent = 100,
        double baseFontSize = 16.0,
        bool compact = false)
    {
        if (container is not null)
            container.IsVisible = enabled;
        else
            target.IsVisible = enabled;

        if (!enabled)
            return null;

        var scale = Math.Clamp(clockScalePercent, 50, 250) / 100.0;
        target.FontSize = Math.Round(baseFontSize * scale, 1);
        target.Text = FormatNow(compact);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => target.Text = FormatNow(compact);
        timer.Start();
        return timer;
    }
}
