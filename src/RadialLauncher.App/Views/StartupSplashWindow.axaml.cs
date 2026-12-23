using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

public partial class StartupSplashWindow : Window
{
    public StartupSplashWindow()
    {
        InitializeComponent();
    }

    public static void ShowIfAvailable(AppSettings settings, IPlatformService? platform = null)
    {
        if (!settings.EnableSplashImage && !settings.EnableSplashSound && !settings.EnableSplashAnimation && !settings.EnableSplashVideo)
            return;

        if (settings.EnableSplashSound)
        {
            var sounds = SplashAssetsService.GetAssets(isImage: false, settings.RemovedSplashAssets, platform);
            if (sounds.Count > 0)
            {
                var pickedSound = sounds[Random.Shared.Next(sounds.Count)];
                SplashAssetsService.PlayAssetSoundAsync(pickedSound);
            }
        }

        if (settings.EnableSplashVideo)
        {
            // A video chosen in the theme's own settings wins over the general one.
            var themeVideo = ConsoleStyles.IsConsole(settings.MenuStyle) ? settings.ConsoleStyleFor(settings.MenuStyle).StartupVideoPath : null;
            var video = !string.IsNullOrWhiteSpace(themeVideo) && File.Exists(themeVideo) ? themeVideo : settings.SplashVideoPath;
            if (SplashVideoWindow.TryPlay(video))
                return;
        }

        if (settings.EnableSplashAnimation)
        {
            SplashAnimationWindow.Play(settings);
            return;
        }

        if (!settings.EnableSplashImage)
            return;

        var images = SplashAssetsService.GetAssets(isImage: true, settings.RemovedSplashAssets, platform);
        if (images.Count == 0)
            return;

        var pickedImage = images[Random.Shared.Next(images.Count)];
        ShowBitmapSplash(pickedImage, settings);
    }

    public static void ShowSpecificAsset(
        string? imageName,
        string? soundName,
        IReadOnlyCollection<string>? removedBuiltInNames = null,
        IPlatformService? platform = null,
        AppSettings? settings = null)
    {
        if (!string.IsNullOrWhiteSpace(soundName))
        {
            var sounds = SplashAssetsService.GetAssets(isImage: false, removedBuiltInNames, platform);
            var matchedSound = sounds.FirstOrDefault(s =>
                string.Equals(s.Name, soundName, StringComparison.OrdinalIgnoreCase));
            if (matchedSound is not null)
                SplashAssetsService.PlayAssetSoundAsync(matchedSound);
        }

        if (!string.IsNullOrWhiteSpace(imageName))
        {
            var images = SplashAssetsService.GetAssets(isImage: true, removedBuiltInNames, platform);
            var matchedImage = images.FirstOrDefault(i =>
                string.Equals(i.Name, imageName, StringComparison.OrdinalIgnoreCase));
            if (matchedImage is not null)
                ShowBitmapSplash(matchedImage, settings);
        }
    }

    private static void ShowBitmapSplash(SplashAssetItem imageItem, AppSettings? settings)
    {
        var bitmap = SplashAssetsService.TryLoadBitmap(imageItem);
        if (bitmap is null)
            return;

        var window = new StartupSplashWindow();
        var pxW = Math.Max(1, bitmap.PixelSize.Width);
        var pxH = Math.Max(1, bitmap.PixelSize.Height);
        var scale = Math.Min(1.0, Math.Min(560.0 / pxW, 560.0 / pxH));
        window.Width = Math.Round(pxW * scale);
        window.Height = Math.Round(pxH * scale);
        if (settings is not null)
        {
            RadialLauncher.App.Services.ScreenScale.ResolveInto(window, settings);
            var factor = Math.Clamp(settings.EffectiveUiScalePercent / 100.0, 0.5, 5.5);
            window.Width *= factor;
            window.Height *= factor;
            window.Opacity = settings.HighContrastTheme ? 1.0 : Math.Clamp(settings.OpacityPercent / 100.0, 0.30, 1.0);
        }
        window.SplashImage.Source = bitmap;
        window.Closed += (_, _) => bitmap.Dispose();
        window.Show();
        _ = window.RunFadeSequenceAsync();
    }

    private async Task RunFadeSequenceAsync()
    {
        const int steps = 22;
        const int stepMs = 20; // ~440ms fade in/out

        for (var i = 1; i <= steps; i++)
        {
            CardBorder.Opacity = i / (double)steps;
            await Task.Delay(stepMs);
        }

        await Task.Delay(2400);

        for (var i = steps - 1; i >= 0; i--)
        {
            CardBorder.Opacity = i / (double)steps;
            await Task.Delay(stepMs);
        }

        await Dispatcher.UIThread.InvokeAsync(Close);
    }
}
