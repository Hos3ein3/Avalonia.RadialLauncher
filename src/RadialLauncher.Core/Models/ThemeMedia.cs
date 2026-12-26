namespace RadialLauncher.Core.Models;

public enum ThemeStartupKind { UseGeneral = 0, None = 1, Video = 2, Image = 3, Animation = 4 }
public enum ThemeSoundKind { UseGeneral = 0, None = 1, Random = 2, File = 3 }
public enum ThemeToggle { UseGeneral = 0, Off = 1, On = 2 }

/// <summary>
/// What one theme (menu style) shows and plays around the menu. Every choice can be "use general", which means the
/// settings under Features &amp; System apply, so a theme only needs the things that should differ.
/// </summary>
public sealed class ThemeMediaSettings
{
    // Startup splash
    public ThemeStartupKind Startup { get; set; }
    public string StartupVideoPath { get; set; } = string.Empty;
    /// <summary>Empty = a random splash picture.</summary>
    public string StartupImagePath { get; set; } = string.Empty;
    /// <summary>Empty = the animation of this theme.</summary>
    public string StartupAnimationId { get; set; } = string.Empty;

    /// <summary>Played together with the splash (also together with an animation or a picture).</summary>
    public ThemeSoundKind StartupSound { get; set; }
    public string StartupSoundPath { get; set; } = string.Empty;

    // Loading screen after launching an app
    public ThemeToggle Loading { get; set; }
    /// <summary>Empty = the general choice; "theme" or an animation id otherwise.</summary>
    public string LoadingAnimationId { get; set; } = string.Empty;
    /// <summary>0 = the general time.</summary>
    public int LoadingSeconds { get; set; }

    /// <summary>Sound for moving between icons and choosing one (a <see cref="NavigationSounds"/> id). Empty = the default for this theme.</summary>
    public string NavigationSound { get; set; } = string.Empty;

    // Sound looped while this theme's menu is open
    public ThemeSoundKind BackgroundSound { get; set; }
    public string BackgroundSoundPath { get; set; } = string.Empty;

    public ThemeMediaSettings Clone() => (ThemeMediaSettings)MemberwiseClone();

    /// <summary>True when everything is "use general" (nothing to store).</summary>
    public bool IsDefault =>
        Startup == ThemeStartupKind.UseGeneral && StartupSound == ThemeSoundKind.UseGeneral && Loading == ThemeToggle.UseGeneral &&
        BackgroundSound == ThemeSoundKind.UseGeneral && LoadingSeconds == 0 && string.IsNullOrEmpty(LoadingAnimationId) && string.IsNullOrEmpty(NavigationSound);

    public void Normalize()
    {
        StartupVideoPath ??= string.Empty;
        StartupImagePath ??= string.Empty;
        StartupAnimationId ??= string.Empty;
        StartupSoundPath ??= string.Empty;
        LoadingAnimationId ??= string.Empty;
        BackgroundSoundPath ??= string.Empty;
        NavigationSound = NavigationSounds.IsKnown(NavigationSound) ? NavigationSound : string.Empty;
        LoadingSeconds = LoadingSeconds <= 0 ? 0 : Math.Clamp(LoadingSeconds, 3, 120);
    }
}

public enum EffectiveStartupKind { None, Video, Image, Animation }
public enum EffectiveSoundKind { None, Random, File }

/// <summary>The result of mixing a theme's own choices with the general settings.</summary>
public sealed record EffectiveThemeMedia(
    EffectiveStartupKind Startup,
    string VideoPath,
    string ImagePath,
    string AnimationId,
    EffectiveSoundKind StartupSound,
    string StartupSoundPath,
    bool LoadingEnabled,
    string LoadingAnimationId,
    int LoadingSeconds,
    string BackgroundSoundPath,
    string NavigationSoundId);

public static class ThemeMediaResolver
{
    public static string Key(MenuStyleMode style) => style.ToString();

    /// <summary>"theme" or empty means the animation of this theme (a console's own, otherwise the RadialLauncher one).</summary>
    public static string ConcreteAnimation(string? id, MenuStyleMode style) =>
        string.IsNullOrWhiteSpace(id) || string.Equals(id, SplashAnimations.ThemeId, StringComparison.OrdinalIgnoreCase) ? SplashAnimations.ForStyle(style).Id : id;

    public static EffectiveThemeMedia Resolve(AppSettings s, MenuStyleMode style, Func<string, bool>? fileExists = null)
    {
        fileExists ??= File.Exists;
        var own = s.ThemeMedia is not null && s.ThemeMedia.TryGetValue(Key(style), out var t) && t is not null ? t : new ThemeMediaSettings();
        var legacy = ConsoleStyles.IsConsole(style) ? s.ConsoleStyleFor(style) : null;

        // ── startup picture / animation / video ──
        var startup = EffectiveStartupKind.None;
        string video = string.Empty, image = string.Empty, anim = string.Empty;
        switch (own.Startup)
        {
            case ThemeStartupKind.None:
                break;
            case ThemeStartupKind.Video when fileExists(own.StartupVideoPath):
                startup = EffectiveStartupKind.Video; video = own.StartupVideoPath; break;
            case ThemeStartupKind.Image:
                startup = EffectiveStartupKind.Image; image = own.StartupImagePath; break;
            case ThemeStartupKind.Animation:
                startup = EffectiveStartupKind.Animation; anim = ConcreteAnimation(own.StartupAnimationId, style); break;
            default:     // use general (also a video that has gone missing)
                if (s.EnableSplashVideo && legacy is not null && !string.IsNullOrWhiteSpace(legacy.StartupVideoPath) && fileExists(legacy.StartupVideoPath))
                { startup = EffectiveStartupKind.Video; video = legacy.StartupVideoPath; }
                else if (s.EnableSplashVideo && !string.IsNullOrWhiteSpace(s.SplashVideoPath) && fileExists(s.SplashVideoPath))
                { startup = EffectiveStartupKind.Video; video = s.SplashVideoPath; }
                else if (s.EnableSplashAnimation)
                { startup = EffectiveStartupKind.Animation; anim = ConcreteAnimation(s.SplashAnimationId, style); }
                else if (s.EnableSplashImage)
                    startup = EffectiveStartupKind.Image;
                break;
        }

        // ── startup sound ──
        var sound = EffectiveSoundKind.None;
        var soundPath = string.Empty;
        switch (own.StartupSound)
        {
            case ThemeSoundKind.None: break;
            case ThemeSoundKind.Random: sound = EffectiveSoundKind.Random; break;
            case ThemeSoundKind.File when fileExists(own.StartupSoundPath):
                sound = EffectiveSoundKind.File; soundPath = own.StartupSoundPath; break;
            default:
                if (s.EnableSplashSound) sound = EffectiveSoundKind.Random;
                break;
        }

        // ── loading screen ──
        var loading = own.Loading switch { ThemeToggle.On => true, ThemeToggle.Off => false, _ => s.ShowLoadingScreen };
        var loadingAnim = string.IsNullOrWhiteSpace(own.LoadingAnimationId) ? s.LoadingScreenAnimationId : own.LoadingAnimationId;
        var loadingSeconds = Math.Clamp(own.LoadingSeconds > 0 ? own.LoadingSeconds : s.LoadingScreenSeconds, 3, 120);

        // ── background sound ──
        var bg = string.Empty;
        switch (own.BackgroundSound)
        {
            case ThemeSoundKind.None: break;
            case ThemeSoundKind.File when fileExists(own.BackgroundSoundPath): bg = own.BackgroundSoundPath; break;
            default:
                if (legacy is not null && !string.IsNullOrWhiteSpace(legacy.BackgroundSoundPath) && fileExists(legacy.BackgroundSoundPath))
                    bg = legacy.BackgroundSoundPath;
                else if (s.EnableMenuBackgroundSound && !string.IsNullOrWhiteSpace(s.MenuBackgroundSoundPath) && fileExists(s.MenuBackgroundSoundPath))
                    bg = s.MenuBackgroundSoundPath;
                break;
        }

        var nav = NavigationSounds.IsKnown(own.NavigationSound) ? NavigationSounds.Find(own.NavigationSound).Id : NavigationSounds.DefaultFor(style);

        return new EffectiveThemeMedia(startup, video, image, anim, sound, soundPath, loading, loadingAnim, loadingSeconds, bg, nav);
    }
}
