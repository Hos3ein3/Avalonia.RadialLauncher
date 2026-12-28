using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>The key combinations behind the shortcut actions that act on the computer (the ones that act on RadialLauncher itself are run by the coordinator).</summary>
public static class ControllerShortcutActions
{
    /// <summary>True when the action is a computer key combination handled here.</summary>
    public static bool Run(ShortcutAction action, ISyntheticInputService input, bool isMac)
    {
        var cmd = isMac ? "Win" : "Win";               // the "Win" key is the Command key on a Mac (and the Super key on Linux)
        switch (action)
        {
            case ShortcutAction.ShowDesktop:
                if (isMac) input.SendKeyTap("F11"); else Combo(input, new[] { cmd }, "D");               // Win / Super + D hides every window, and brings them back the next time
                return true;
            case ShortcutAction.SwitchWindow:
                Combo(input, new[] { isMac ? "Win" : "Alt" }, "Tab");
                return true;
            case ShortcutAction.CloseWindow:
                if (isMac) Combo(input, new[] { "Win" }, "W"); else Combo(input, new[] { "Alt" }, "F4");
                return true;
            case ShortcutAction.MinimizeWindow:
                if (isMac) Combo(input, new[] { "Win" }, "M"); else Combo(input, new[] { "Win" }, "Down");
                return true;
            case ShortcutAction.Screenshot:
                if (isMac) Combo(input, new[] { "Win", "Shift" }, "3");
                else if (OperatingSystem.IsWindows()) Combo(input, new[] { "Win", "Shift" }, "S");      // the snipping tool
                else input.SendKeyTap("PrintScreen");
                return true;
            case ShortcutAction.LockScreen:
                if (isMac) Combo(input, new[] { "Ctrl", "Win" }, "Q"); else Combo(input, new[] { "Win" }, "L");
                return true;
            case ShortcutAction.PlayPause when !isMac: input.SendKeyTap("MediaPlayPause"); return true;
            case ShortcutAction.VolumeUp when !isMac: input.SendKeyTap("VolumeUp"); return true;
            case ShortcutAction.VolumeDown when !isMac: input.SendKeyTap("VolumeDown"); return true;
            case ShortcutAction.Mute when !isMac: input.SendKeyTap("VolumeMute"); return true;
            default: return false;
        }
    }

    private static void Combo(ISyntheticInputService input, string[] modifiers, string key)
    {
        foreach (var m in modifiers) input.KeyEvent(m, true);
        input.SendKeyTap(key);
        foreach (var m in modifiers.Reverse()) input.KeyEvent(m, false);
    }
}
