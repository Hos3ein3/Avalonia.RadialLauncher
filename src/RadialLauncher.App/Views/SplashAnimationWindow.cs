using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>Borderless, centred window that plays one of the generated startup animations and closes itself.</summary>
public sealed class SplashAnimationWindow : Window
{
    private readonly Border _card;

    public SplashAnimationWindow(string animationId, AppSettings? settings)
    {
        Title = "RadialLauncher";
        CanResize = false;
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = 640;
        Height = 360;

        if (settings is not null)
        {
            ScreenScale.ResolveInto(this, settings);
            var factor = Math.Clamp(settings.EffectiveUiScalePercent / 100.0, 0.5, 5.5);
            Width *= factor;
            Height *= factor;
            Opacity = settings.HighContrastTheme ? 1.0 : Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);
        }

        _card = new Border
        {
            CornerRadius = new CornerRadius(24),
            ClipToBounds = true,
            Child = new SplashAnimationControl(animationId, settings)
        };
        Content = _card;
    }

    public async void PlayAndClose()
    {
        Show();
        await Task.Delay(TimeSpan.FromSeconds(SplashAnimationControl.DurationSeconds + 0.3));
        await Dispatcher.UIThread.InvokeAsync(Close);
    }

    public static void Play(AppSettings? settings, string? animationId = null) =>
        new SplashAnimationWindow(animationId ?? settings?.SplashAnimationId ?? SplashAnimations.AppId, settings).PlayAndClose();
}
