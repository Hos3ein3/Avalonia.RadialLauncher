using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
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
    Back = 6,
    Close = 7,
    SwitchTab = 8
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
        var close = settings?.NavCloseKey ?? "Escape";
        var tab = settings?.NavTabKey ?? "Tab";

        if (Matches(pressed, close)) return MenuNavAction.Close;
        if (Matches(pressed, back)) return MenuNavAction.Back;
        if (Matches(pressed, confirm)) return MenuNavAction.Confirm;
        if (Matches(pressed, right)) return MenuNavAction.Right;
        if (Matches(pressed, left)) return MenuNavAction.Left;
        if (Matches(pressed, down)) return MenuNavAction.Down;
        if (Matches(pressed, up)) return MenuNavAction.Up;
        if (Matches(pressed, tab)) return MenuNavAction.SwitchTab;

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

    public static void AttachButtonRowNavigation(
        Window dialog,
        AppSettings? settings,
        int initialIndex,
        Action onCancel,
        params Button[] buttons)
    {
        if (buttons.Length == 0)
            return;

        var selectedIndex = Math.Clamp(initialIndex, 0, buttons.Length - 1);
        var originalBorders = buttons.Select(b => (b.BorderBrush, b.BorderThickness)).ToArray();

        void ApplySelection(int idx)
        {
            selectedIndex = ((idx % buttons.Length) + buttons.Length) % buttons.Length;
            for (var i = 0; i < buttons.Length; i++)
            {
                if (i == selectedIndex)
                {
                    buttons[i].BorderBrush = new SolidColorBrush(Color.Parse("#F59E0B"));
                    buttons[i].BorderThickness = new Thickness(2.5);
                }
                else
                {
                    buttons[i].BorderBrush = originalBorders[i].BorderBrush;
                    buttons[i].BorderThickness = originalBorders[i].BorderThickness;
                }
            }
            buttons[selectedIndex].Focus();
        }

        dialog.Opened += (_, _) => ApplySelection(selectedIndex);
        dialog.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            var nav = ResolveAction(e.Key, e.KeyModifiers, settings);
            if (e.Key == Key.Escape || nav == MenuNavAction.Close || nav == MenuNavAction.Back)
            {
                e.Handled = true;
                onCancel();
                return;
            }

            if (e.Key is Key.Right or Key.Down || nav is MenuNavAction.Right or MenuNavAction.Down ||
                (e.Key == Key.Tab && !e.KeyModifiers.HasFlag(KeyModifiers.Shift)) || nav == MenuNavAction.SwitchTab)
            {
                e.Handled = true;
                ApplySelection(selectedIndex + 1);
                return;
            }

            if (e.Key is Key.Left or Key.Up || nav is MenuNavAction.Left or MenuNavAction.Up ||
                (e.Key == Key.Tab && e.KeyModifiers.HasFlag(KeyModifiers.Shift)))
            {
                e.Handled = true;
                ApplySelection(selectedIndex - 1);
                return;
            }

            if (e.Key == Key.Enter || e.Key == Key.Space || nav == MenuNavAction.Confirm)
            {
                e.Handled = true;
                buttons[selectedIndex].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
        }, RoutingStrategies.Tunnel);
    }
}
