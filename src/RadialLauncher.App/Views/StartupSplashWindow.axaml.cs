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

    /// <summary>
    /// Starts the splash for the given theme (default: the menu style in use); the task completes when the image / animation / video has
    /// finished (sound does not hold anything back). A theme's own choices (Settings → Themes) win, otherwise the general settings apply.
    /// </summary>
    public static Task ShowIfAvailable(AppSettings settings, IPlatformService? platform = null, MenuStyleMode? style = null)
    {
        var fx = ThemeMediaResolver.Resolve(settings, style ?? settings.MenuStyle);
        if (fx.Startup == EffectiveStartupKind.None && fx.StartupSound == EffectiveSoundKind.None)
            return Task.CompletedTask;

        switch (fx.StartupSound)
        {
            case EffectiveSoundKind.Random:
                var sounds = SplashAssetsService.GetAssets(isImage: false, settings.RemovedSplashAssets, platform);
                if (sounds.Count > 0)
                    SplashAssetsService.PlayAssetSoundAsync(sounds[Random.Shared.Next(sounds.Count)]);
                break;
            case EffectiveSoundKind.File:
                SplashAssetsService.PlayAssetSoundAsync(new SplashAssetItem(Path.GetFileName(fx.StartupSoundPath), false, false, null, fx.StartupSoundPath));
                break;
        }

        if (fx.Startup == EffectiveStartupKind.Video && SplashVideoWindow.TryPlay(fx.VideoPath))
            return SplashVideoWindow.LastPlayback;

        if (fx.Startup == EffectiveStartupKind.Animation)
            return SplashAnimationWindow.Play(settings, fx.AnimationId == SplashAnimations.ThemeId
                ? (SplashAnimations.All.FirstOrDefault(a => a.Style == (style ?? settings.MenuStyle)) ?? SplashAnimations.All[0]).Id
                : fx.AnimationId);

        if (fx.Startup is not (EffectiveStartupKind.Image or EffectiveStartupKind.Video))
            return Task.CompletedTask;

        if (!string.IsNullOrWhiteSpace(fx.ImagePath) && File.Exists(fx.ImagePath))
            return ShowBitmapSplash(new SplashAssetItem(Path.GetFileName(fx.ImagePath), false, true, null, fx.ImagePath), settings);

        var images = SplashAssetsService.GetAssets(isImage: true, settings.RemovedSplashAssets, platform);
        if (images.Count == 0)
            return Task.CompletedTask;

        return ShowBitmapSplash(images[Random.Shared.Next(images.Count)], settings);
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

    private static Task ShowBitmapSplash(SplashAssetItem imageItem, AppSettings? settings)
    {
        var bitmap = SplashAssetsService.TryLoadBitmap(imageItem);
        if (bitmap is null)
            return Task.CompletedTask;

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
        window.KeyDown += (_, _) => window.Close();
        window.PointerPressed += (_, _) => window.Close();
        IDisposable? reg = null;
        window.Opened += (_, _) => reg = SplashSkipHub.Register(() => Dispatcher.UIThread.Post(() => { if (window.IsVisible) window.Close(); }));
        window.Closed += (_, _) => reg?.Dispose();
        window.Show();
        return window.RunFadeSequenceAsync();
    }

    private async Task RunFadeSequenceAsync()
    {
        const int steps = 22;
        const int stepMs = 20; // ~440ms fade in/out

        for (var i = 1; i <= steps; i++)
        {
            if (!IsVisible) return;
            CardBorder.Opacity = i / (double)steps;
            await Task.Delay(stepMs);
        }

        for (var waited = 0; waited < 2400 && IsVisible; waited += 100)
            await Task.Delay(100);
        if (!IsVisible) return;

        for (var i = steps - 1; i >= 0; i--)
        {
            if (!IsVisible) return;
            CardBorder.Opacity = i / (double)steps;
            await Task.Delay(stepMs);
        }

        await Dispatcher.UIThread.InvokeAsync(Close);
    }
}
