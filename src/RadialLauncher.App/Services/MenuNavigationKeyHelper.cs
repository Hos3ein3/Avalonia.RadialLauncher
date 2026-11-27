using Avalonia.Input;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

public enum MenuNavAction
{
    None = 0,
    Left = 1,
    Right = 2,
    Up = 3,
    Down = 4,
    Confirm = 5,
    Back = 6
}

public static class MenuNavigationKeyHelper
{
    public static MenuNavAction ResolveAction(
        Key key,
        KeyModifiers modifiers,
        AppSettings? settings,
        bool allowSpaceAsDefaultConfirm = false)
    {
        if (IsModifierOnlyKey(key))
            return MenuNavAction.None;

        var pressed = FormatKeyGesture(key, modifiers);
        var right = settings?.NavRightKey ?? "Right";
        var left = settings?.NavLeftKey ?? "Left";
        var down = settings?.NavDownKey ?? "Down";
        var up = settings?.NavUpKey ?? "Up";
        var confirm = settings?.NavConfirmKey ?? "Enter";
        var back = settings?.NavBackKey ?? "Backspace";

        if (Matches(pressed, back)) return MenuNavAction.Back;
        if (Matches(pressed, confirm)) return MenuNavAction.Confirm;
        if (Matches(pressed, right)) return MenuNavAction.Right;
        if (Matches(pressed, left)) return MenuNavAction.Left;
        if (Matches(pressed, down)) return MenuNavAction.Down;
        if (Matches(pressed, up)) return MenuNavAction.Up;

        if (allowSpaceAsDefaultConfirm &&
            key == Key.Space &&
            modifiers == KeyModifiers.None &&
            Matches(confirm, "Enter") &&
            !Matches("Space", back) &&
            !Matches("Space", right) &&
            !Matches("Space", left) &&
            !Matches("Space", down) &&
            !Matches("Space", up))
        {
            return MenuNavAction.Confirm;
        }

        return MenuNavAction.None;
    }

    public static bool IsModifierOnlyKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftAlt or Key.RightAlt or
        Key.LeftShift or Key.RightShift or
        Key.LWin or Key.RWin or
        Key.System;

    public static string FormatKeyGesture(Key key, KeyModifiers modifiers)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(KeyModifiers.Meta))
            parts.Add(OperatingSystem.IsMacOS() ? "Cmd" : (OperatingSystem.IsWindows() ? "Win" : "Super"));

        parts.Add(FormatKeyName(key));
        return string.Join("+", parts);
    }

    private static bool Matches(string pressed, string? configured) =>
        !string.IsNullOrWhiteSpace(configured) &&
        string.Equals(pressed, configured.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string FormatKeyName(Key key)
    {
        if (key >= Key.D0 && key <= Key.D9)
            return ((char)('0' + (key - Key.D0))).ToString();
        if (key >= Key.NumPad0 && key <= Key.NumPad9)
            return $"Num{(char)('0' + (key - Key.NumPad0))}";

        return key switch
        {
            Key.Return => "Enter",
            Key.Back => "Backspace",
            Key.Prior => "PageUp",
            Key.Next => "PageDown",
            _ => key.ToString()
        };
    }
}
