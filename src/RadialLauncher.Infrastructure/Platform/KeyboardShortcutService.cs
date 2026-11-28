using System.Diagnostics;
using System.Runtime.InteropServices;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class KeyboardShortcutService : IKeyboardShortcutService
{
    private readonly IPlatformService _platform;
    private readonly ICommandAvailabilityChecker _commandChecker;

    public KeyboardShortcutService(IPlatformService platform, ICommandAvailabilityChecker commandChecker)
    {
        _platform = platform;
        _commandChecker = commandChecker;
    }

    public async Task<LaunchResult> SendShortcutAsync(string shortcut, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(shortcut))
            return LaunchResult.Fail("Shortcut is empty.");

        if (!TryParseShortcut(shortcut, out var modifiers, out var mainKey))
            return LaunchResult.Fail($"Unsupported shortcut format: '{shortcut}'.");

        try
        {
            if (_platform.IsMacOS)
                return await SendMacShortcutAsync(modifiers, mainKey, cancellationToken).ConfigureAwait(false);

            if (_platform.IsWindows)
                return SendWindowsShortcut(modifiers, mainKey);

            if (_platform.IsLinux)
                return await SendLinuxShortcutAsync(modifiers, mainKey, cancellationToken).ConfigureAwait(false);

            return LaunchResult.Fail("Keyboard shortcut simulation is not supported on this OS.");
        }
        catch (Exception ex)
        {
            return LaunchResult.Fail($"Failed to send shortcut '{shortcut}': {ex.Message}");
        }
    }

    public static bool TryParseShortcut(string shortcut, out ShortcutModifiers modifiers, out string mainKey)
    {
        modifiers = ShortcutModifiers.None;
        mainKey = string.Empty;

        var parts = shortcut.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return false;

        for (var i = 0; i < parts.Length; i++)
        {
            var token = parts[i];
            var normalized = token.ToUpperInvariant();
            switch (normalized)
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= ShortcutModifiers.Ctrl;
                    break;
                case "ALT":
                case "OPTION":
                    modifiers |= ShortcutModifiers.Alt;
                    break;
                case "SHIFT":
                    modifiers |= ShortcutModifiers.Shift;
                    break;
                case "CMD":
                case "COMMAND":
                case "META":
                case "SUPER":
                case "WIN":
                case "WINDOWS":
                    modifiers |= ShortcutModifiers.Meta;
                    break;
                default:
                    if (!string.IsNullOrEmpty(mainKey))
                        return false;
                    mainKey = token;
                    break;
            }
        }

        return !string.IsNullOrEmpty(mainKey);
    }

    private static async Task<LaunchResult> SendMacShortcutAsync(
        ShortcutModifiers modifiers,
        string mainKey,
        CancellationToken cancellationToken)
    {
        var usingList = new List<string>();
        if (modifiers.HasFlag(ShortcutModifiers.Meta)) usingList.Add("command down");
        if (modifiers.HasFlag(ShortcutModifiers.Ctrl)) usingList.Add("control down");
        if (modifiers.HasFlag(ShortcutModifiers.Alt)) usingList.Add("option down");
        if (modifiers.HasFlag(ShortcutModifiers.Shift)) usingList.Add("shift down");

        var usingClause = usingList.Count > 0 ? $" using {{{string.Join(", ", usingList)}}}" : string.Empty;
        string action;

        if (TryGetMacKeyCode(mainKey, out var keyCode))
        {
            action = $"tell application \"System Events\" to key code {keyCode}{usingClause}";
        }
        else if (mainKey.Length == 1)
        {
            var escaped = mainKey.ToLowerInvariant().Replace("\\", "\\\\").Replace("\"", "\\\"");
            action = $"tell application \"System Events\" to keystroke \"{escaped}\"{usingClause}";
        }
        else
        {
            return LaunchResult.Fail($"Unsupported macOS key '{mainKey}'.");
        }

        var psi = new ProcessStartInfo
        {
            FileName = "/usr/bin/osascript",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        psi.ArgumentList.Add("-e");
        psi.ArgumentList.Add(action);

        using var proc = Process.Start(psi);
        if (proc is null)
            return LaunchResult.Fail("Could not start osascript.");

        await proc.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        if (proc.ExitCode != 0)
        {
            var err = await proc.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            return LaunchResult.Fail(string.IsNullOrWhiteSpace(err) ? "osascript failed." : err.Trim());
        }

        return LaunchResult.Ok();
    }

    private async Task<LaunchResult> SendLinuxShortcutAsync(
        ShortcutModifiers modifiers,
        string mainKey,
        CancellationToken cancellationToken)
    {
        if (!_commandChecker.IsCommandAvailable("xdotool"))
            return LaunchResult.Fail("xdotool is required on Linux to simulate keyboard shortcuts.");

        var tokens = new List<string>();
        if (modifiers.HasFlag(ShortcutModifiers.Ctrl)) tokens.Add("ctrl");
        if (modifiers.HasFlag(ShortcutModifiers.Alt)) tokens.Add("alt");
        if (modifiers.HasFlag(ShortcutModifiers.Shift)) tokens.Add("shift");
        if (modifiers.HasFlag(ShortcutModifiers.Meta)) tokens.Add("super");
        tokens.Add(ToX11KeySym(mainKey));

        var psi = new ProcessStartInfo
        {
            FileName = "xdotool",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        psi.ArgumentList.Add("key");
        psi.ArgumentList.Add("--clearmodifiers");
        psi.ArgumentList.Add(string.Join("+", tokens));

        using var proc = Process.Start(psi);
        if (proc is null)
            return LaunchResult.Fail("Could not start xdotool.");

        await proc.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return proc.ExitCode == 0
            ? LaunchResult.Ok()
            : LaunchResult.Fail("xdotool returned a non-zero exit code.");
    }

    private static LaunchResult SendWindowsShortcut(ShortcutModifiers modifiers, string mainKey)
    {
        if (!TryGetWindowsVirtualKey(mainKey, out var vk))
            return LaunchResult.Fail($"Unsupported Windows key '{mainKey}'.");

        var modKeys = new List<ushort>();
        if (modifiers.HasFlag(ShortcutModifiers.Ctrl)) modKeys.Add(0x11); // VK_CONTROL
        if (modifiers.HasFlag(ShortcutModifiers.Alt)) modKeys.Add(0x12); // VK_MENU
        if (modifiers.HasFlag(ShortcutModifiers.Shift)) modKeys.Add(0x10); // VK_SHIFT
        if (modifiers.HasFlag(ShortcutModifiers.Meta)) modKeys.Add(0x5B); // VK_LWIN

        var inputs = new List<INPUT>();
        foreach (var mod in modKeys)
            inputs.Add(CreateKeyInput(mod, keyUp: false));

        inputs.Add(CreateKeyInput(vk, keyUp: false));
        inputs.Add(CreateKeyInput(vk, keyUp: true));

        for (var i = modKeys.Count - 1; i >= 0; i--)
            inputs.Add(CreateKeyInput(modKeys[i], keyUp: true));

        var arr = inputs.ToArray();
        var sent = SendInput((uint)arr.Length, arr, Marshal.SizeOf<INPUT>());
        return sent == arr.Length
            ? LaunchResult.Ok()
            : LaunchResult.Fail("Windows SendInput did not inject all key events.");
    }

    private static INPUT CreateKeyInput(ushort vk, bool keyUp) => new()
    {
        type = 1, // INPUT_KEYBOARD
        U = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                dwFlags = keyUp ? 0x0002u : 0u // KEYEVENTF_KEYUP
            }
        }
    };

    private static bool TryGetMacKeyCode(string key, out int code)
    {
        code = key.ToUpperInvariant() switch
        {
            "RETURN" or "ENTER" => 36,
            "TAB" => 48,
            "SPACE" => 49,
            "DELETE" or "BACKSPACE" or "BACK" => 51,
            "ESCAPE" or "ESC" => 53,
            "FORWARDDELETE" or "DEL" => 117,
            "HOME" => 115,
            "END" => 119,
            "PAGEUP" => 116,
            "PAGEDOWN" => 121,
            "LEFT" => 123,
            "RIGHT" => 124,
            "DOWN" => 125,
            "UP" => 126,
            "F1" => 122,
            "F2" => 120,
            "F3" => 99,
            "F4" => 118,
            "F5" => 96,
            "F6" => 97,
            "F7" => 98,
            "F8" => 100,
            "F9" => 101,
            "F10" => 109,
            "F11" => 103,
            "F12" => 111,
            "COMMA" => 43,
            // Digit row: key codes (not keystroke) so modifiers like Shift don't turn "4" into "$"
            // and so macOS system hotkeys (e.g. Cmd+Ctrl+Shift+4) are recognised.
            "1" => 18, "2" => 19, "3" => 20, "4" => 21, "5" => 23,
            "6" => 22, "7" => 26, "8" => 28, "9" => 25, "0" => 29,
            _ => -1
        };
        return code >= 0;
    }

    private static string ToX11KeySym(string key) => key.ToUpperInvariant() switch
    {
        "ENTER" => "Return",
        "ESC" or "ESCAPE" => "Escape",
        "BACKSPACE" or "BACK" => "BackSpace",
        "SPACE" => "space",
        "TAB" => "Tab",
        "DELETE" or "DEL" => "Delete",
        "UP" => "Up",
        "DOWN" => "Down",
        "LEFT" => "Left",
        "RIGHT" => "Right",
        "PAGEUP" => "Page_Up",
        "PAGEDOWN" => "Page_Down",
        "HOME" => "Home",
        "END" => "End",
        "PRINTSCREEN" or "PRINT" or "SNAPSHOT" => "Print",
        "COMMA" => "comma",
        _ when key.Length == 1 => key.ToLowerInvariant(),
        _ => key
    };

    private static bool TryGetWindowsVirtualKey(string key, out ushort vk)
    {
        var upper = key.ToUpperInvariant();
        if (upper.Length == 1)
        {
            var ch = upper[0];
            if ((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))
            {
                vk = ch;
                return true;
            }
        }

        vk = upper switch
        {
            "BACKSPACE" or "BACK" => 0x08,
            "TAB" => 0x09,
            "ENTER" or "RETURN" => 0x0D,
            "ESC" or "ESCAPE" => 0x1B,
            "SPACE" => 0x20,
            "PAGEUP" => 0x21,
            "PAGEDOWN" => 0x22,
            "END" => 0x23,
            "HOME" => 0x24,
            "LEFT" => 0x25,
            "UP" => 0x26,
            "RIGHT" => 0x27,
            "DOWN" => 0x28,
            "INSERT" => 0x2D,
            "PRINTSCREEN" or "PRINT" or "SNAPSHOT" => 0x2C,
            "DELETE" or "DEL" => 0x2E,
            "F1" => 0x70,
            "F2" => 0x71,
            "F3" => 0x72,
            "F4" => 0x73,
            "F5" => 0x74,
            "F6" => 0x75,
            "F7" => 0x76,
            "F8" => 0x77,
            "F9" => 0x78,
            "F10" => 0x79,
            "F11" => 0x7A,
            "F12" => 0x7B,
            _ => 0
        };
        return vk != 0;
    }

    [Flags]
    public enum ShortcutModifiers
    {
        None = 0,
        Ctrl = 1,
        Alt = 2,
        Shift = 4,
        Meta = 8
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }
}
