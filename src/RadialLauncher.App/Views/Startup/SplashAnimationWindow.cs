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
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        // Sized from the screen's real pixels / scaling like the menus (WindowState.FullScreen left half of the screen black on scaled displays).
        WindowFocusHelper.PositionFullScreen(this, settings ?? new AppSettings());
        WindowFocusHelper.ApplyHideShell(this, settings ?? new AppSettings());
        Background = Brushes.Black;

        if (settings is not null)
            Opacity = settings.HighContrastTheme ? 1.0 : Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);

        _card = new Border { Child = new SplashAnimationControl(animationId, settings) };
        Content = _card;

        // Any key or click skips the animation.
        KeyDown += (_, _) => Close();
        PointerPressed += (_, _) => Close();
        IDisposable? reg = null;
        Opened += (_, _) => reg = SplashSkipHub.Register(() => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (IsVisible) Close(); }));
        Closed += (_, _) => reg?.Dispose();
    }

    public async Task PlayAndCloseAsync()
    {
        var closed = new TaskCompletionSource();
        Closed += (_, _) => closed.TrySetResult();
        Show();
        await Task.WhenAny(Task.Delay(TimeSpan.FromSeconds(SplashAnimationControl.DurationSeconds + 0.3)), closed.Task);
        await Dispatcher.UIThread.InvokeAsync(() => { if (IsVisible) Close(); });
    }

    public static Task Play(AppSettings? settings, string? animationId = null) =>
        new SplashAnimationWindow(animationId ?? settings?.SplashAnimationId ?? SplashAnimations.AppId, settings).PlayAndCloseAsync();
}
