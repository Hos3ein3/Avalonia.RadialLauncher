using Avalonia.Media.Imaging;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

public enum HeaderActionKind { TaskManager, Profile, Power }

/// <summary>
/// Task manager, Profile and Power are shown as buttons next to Manage and Settings in every menu (not as cards).
/// A button appears when the built-in menu is enabled in the Menu editor and not hidden for the theme in use.
/// </summary>
public static class HeaderActions
{
    public static IReadOnlyList<HeaderActionKind> All { get; } = new[] { HeaderActionKind.TaskManager, HeaderActionKind.Profile, HeaderActionKind.Power };

    /// <summary>The Menu editor key of each button.</summary>
    public static string KeyOf(HeaderActionKind kind) => kind switch
    {
        HeaderActionKind.TaskManager => "monitor",
        HeaderActionKind.Profile => "profile",
        _ => "power"
    };

    public static string Title(HeaderActionKind kind) => kind switch
    {
        HeaderActionKind.TaskManager => "Task manager",
        HeaderActionKind.Profile => "Switch profile",
        _ => "Power"
    };

    public static string Icon(HeaderActionKind kind) => kind switch
    {
        HeaderActionKind.TaskManager => "builtin:desktop",
        HeaderActionKind.Profile => "builtin:user",
        _ => "builtin:shutdown"
    };

    public static bool Visible(AppSettings settings, MenuStyleMode style, HeaderActionKind kind)
    {
        var enabled = kind switch
        {
            HeaderActionKind.TaskManager => settings.ShowResourceMonitor,
            HeaderActionKind.Profile => settings.ShowProfileMenu,
            _ => settings.ShowPowerMenu
        };
        if (!enabled)
            return false;
        return !(settings.HiddenSystemCategoriesByStyle is { } hidden &&
                 hidden.TryGetValue(style.ToString(), out var list) && list.Contains(KeyOf(kind)));
    }

    // ── set by the coordinator ──
    public static Func<AppSettings?>? Settings { get; set; }
    public static Func<MenuStyleMode>? CurrentStyle { get; set; }
    public static Func<Bitmap?>? Avatar { get; set; }
    /// <summary>The name of the user in use (shown under the picture in the corner).</summary>
    public static Func<string>? UserName { get; set; }
    public static Action<HeaderActionKind>? Invoke { get; set; }

    /// <summary>Raised when the user or the settings changed, so open bars redraw.</summary>
    public static event Action? Changed;
    public static void NotifyChanged() => Changed?.Invoke();
}
