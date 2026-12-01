using Avalonia.Controls;
using Avalonia.Input;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// Lets controller buttons drive every menu style. Windows other than Radial are keyboard-driven, so a controller
/// action is delivered to the open window as the key the user configured for it (Settings → Navigation keys).
/// </summary>
internal static class MenuControllerInput
{
    public static void Send(Window window, AppSettings settings, MenuNavAction action)
    {
        var gesture = action switch
        {
            MenuNavAction.Left => settings.NavLeftKey,
            MenuNavAction.Right => settings.NavRightKey,
            MenuNavAction.Up => settings.NavUpKey,
            MenuNavAction.Down => settings.NavDownKey,
            MenuNavAction.Confirm => settings.NavConfirmKey,
            MenuNavAction.Back => settings.NavBackKey,
            MenuNavAction.Close => settings.NavCloseKey,
            MenuNavAction.SwitchTab => settings.NavTabKey,
            _ => string.Empty
        };

        if (string.IsNullOrWhiteSpace(gesture))
            return;

        Key key;
        KeyModifiers modifiers;
        var plain = gesture.Trim();
        if (plain.Equals("Enter", StringComparison.OrdinalIgnoreCase)) { key = Key.Return; modifiers = KeyModifiers.None; }
        else if (plain.Equals("Backspace", StringComparison.OrdinalIgnoreCase)) { key = Key.Back; modifiers = KeyModifiers.None; }
        else
        try
        {
            var parsed = KeyGesture.Parse(gesture);
            key = parsed.Key;
            modifiers = parsed.KeyModifiers;
        }
        catch
        {
            if (!Enum.TryParse(gesture, ignoreCase: true, out key))
                return;
            modifiers = KeyModifiers.None;
        }

        var target = window.FocusManager?.GetFocusedElement() as InputElement ?? window;
        var args = new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = key,
            KeyModifiers = modifiers,
            Source = target
        };
        target.RaiseEvent(args);
    }

    /// <summary>Turns a stick position into a direction (dominant axis, ignoring the dead zone).</summary>
    public static MenuNavAction? DirectionFromStick(double dx, double dy, double deadZone = 0.55)
    {
        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < deadZone)
            return null;

        return Math.Abs(dx) >= Math.Abs(dy)
            ? (dx > 0 ? MenuNavAction.Right : MenuNavAction.Left)
            : (dy > 0 ? MenuNavAction.Down : MenuNavAction.Up);
    }
}
