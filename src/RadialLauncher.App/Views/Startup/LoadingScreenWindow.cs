using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>Full-screen "loading &lt;app&gt;" page in the look of the current theme. Backspace / Escape (or the controller's back button) dismisses it.</summary>
public sealed class LoadingScreenWindow : Window
{
    public event Action? Dismissed;

    public LoadingScreenWindow(AppSettings settings, string appName, MenuStyleMode? styleOverride = null, string? animationId = null)
    {
        Title = "RadialLauncher — loading";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = Brushes.Black;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;

        // The theme decides the look: consoles and launchers use their own animation and palette, the other menus the app's own.
        var style = styleOverride ?? settings.MenuStyle;
        var chosen = SplashAnimations.FindLoading(animationId ?? settings.LoadingScreenAnimationId);
        var info = chosen.Id == SplashAnimations.ThemeId
            ? SplashAnimations.All.FirstOrDefault(a => a.Style == style) ?? SplashAnimations.All[0]
            : chosen.Id == SplashAnimations.RandomId
            ? SplashAnimations.Find(SplashAnimations.PickRandom())                // a different one every time an app is started
            : chosen;
        var anim = new SplashAnimationControl(info.Id, settings) { Loop = true };

        var text = new TextBlock
        {
            Text = $"Loading {appName}…",
            FontSize = 22,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var footer = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Padding = new Thickness(0, 24, 0, 36),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(170, 0, 0, 0), 1) }
            },
            Child = new StackPanel { Spacing = 6, Children = { text } }
        };
        Content = new Grid { Children = { anim, footer } };

        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Back or Key.Escape)
            {
                e.Handled = true;
                Dismiss();
            }
        };
        PointerPressed += (_, _) => { };
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyHideShell(this, settings);
    }

    public void Dismiss()
    {
        if (!IsVisible)
            return;
        Dismissed?.Invoke();
        Close();
    }
}
