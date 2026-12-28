using System.Runtime.InteropServices;
using System.Text;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class SyntheticInputService : ISyntheticInputService, IDisposable
{
    private FileStream? _uinputStream;
    private bool _uinputInitialized;

    public void MoveMouseRelative(int dx, int dy)
    {
        if (dx == 0 && dy == 0)
            return;

        if (OperatingSystem.IsWindows())
        {
            var inp = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion { mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = MOUSEEVENTF_MOVE } }
            };
            SendInput(1, new[] { inp }, Marshal.SizeOf<INPUT>());
        }
        else if (OperatingSystem.IsMacOS())
        {
            var cur = GetMacCursorPos();
            var pt = new CGPoint(cur.X + dx, cur.Y + dy);
            var ev = CGEventCreateMouseEvent(nint.Zero, kCGEventMouseMoved, pt, 0);
            if (ev != nint.Zero)
            {
                CGEventPost(kCGHIDEventTap, ev);
                CFRelease(ev);
            }
        }
        else if (OperatingSystem.IsLinux() && EnsureLinuxUinput())
        {
            WriteUinputEvent(EV_REL, REL_X, dx);
            WriteUinputEvent(EV_REL, REL_Y, dy);
            WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
        }
    }

    public void MouseButton(bool isRightButton, bool isDown)
    {
        if (OperatingSystem.IsWindows())
        {
            uint flag = isRightButton
                ? (isDown ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP)
                : (isDown ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP);
            var inp = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion { mi = new MOUSEINPUT { dwFlags = flag } }
            };
            SendInput(1, new[] { inp }, Marshal.SizeOf<INPUT>());
        }
        else if (OperatingSystem.IsMacOS())
        {
            var cur = GetMacCursorPos();
            uint evType = isRightButton
                ? (isDown ? kCGEventRightMouseDown : kCGEventRightMouseUp)
                : (isDown ? kCGEventLeftMouseDown : kCGEventLeftMouseUp);
            uint btn = isRightButton ? 1u : 0u;
            var ev = CGEventCreateMouseEvent(nint.Zero, evType, cur, btn);
            if (ev != nint.Zero)
            {
                CGEventPost(kCGHIDEventTap, ev);
                CFRelease(ev);
            }
        }
        else if (OperatingSystem.IsLinux() && EnsureLinuxUinput())
        {
            ushort code = isRightButton ? BTN_RIGHT : BTN_LEFT;
            WriteUinputEvent(EV_KEY, code, isDown ? 1 : 0);
            WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
        }
    }

    public void MouseWheel(int delta)
    {
        if (delta == 0)
            return;

        if (OperatingSystem.IsWindows())
        {
            var inp = new INPUT
            {
                type = INPUT_MOUSE,
                U = new InputUnion { mi = new MOUSEINPUT { mouseData = (uint)(delta * 120), dwFlags = MOUSEEVENTF_WHEEL } }
            };
            SendInput(1, new[] { inp }, Marshal.SizeOf<INPUT>());
        }
        else if (OperatingSystem.IsMacOS())
        {
            var ev = CGEventCreateScrollWheelEvent(nint.Zero, 0 /* line */, 1, delta);
            if (ev != nint.Zero)
            {
                CGEventPost(kCGHIDEventTap, ev);
                CFRelease(ev);
            }
        }
        else if (OperatingSystem.IsLinux() && EnsureLinuxUinput())
        {
            WriteUinputEvent(EV_REL, REL_WHEEL, delta);
            WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
        }
    }

    // Key table: name -> (Windows virtual key, macOS key code, Linux evdev code).
    private static readonly Dictionary<string, (ushort Win, ushort Mac, ushort Linux)> KeyTable = BuildKeyTable();

    private static Dictionary<string, (ushort Win, ushort Mac, ushort Linux)> BuildKeyTable()
    {
        var t = new Dictionary<string, (ushort, ushort, ushort)>(StringComparer.OrdinalIgnoreCase)
        {
            ["Backspace"] = (0x08, 51, 14), ["Tab"] = (0x09, 48, 15), ["Enter"] = (0x0D, 36, 28), ["Escape"] = (0x1B, 53, 1),
            ["Space"] = (0x20, 49, 57), ["Left"] = (0x25, 123, 105), ["Up"] = (0x26, 126, 103), ["Right"] = (0x27, 124, 106),
            ["Down"] = (0x28, 125, 108), ["Home"] = (0x24, 115, 102), ["End"] = (0x23, 119, 107), ["PageUp"] = (0x21, 116, 104),
            ["PageDown"] = (0x22, 121, 109), ["Delete"] = (0x2E, 117, 111),
            ["."] = (0xBE, 47, 52), [","] = (0xBC, 43, 51), ["-"] = (0xBD, 27, 12), ["="] = (0xBB, 24, 13), ["/"] = (0xBF, 44, 53),
            [";"] = (0xBA, 41, 39), ["'"] = (0xDE, 39, 40), ["["] = (0xDB, 33, 26), ["]"] = (0xDD, 30, 27), ["\\"] = (0xDC, 42, 43),
            ["`"] = (0xC0, 50, 41),
            ["Shift"] = (0x10, 56, 42), ["Ctrl"] = (0x11, 59, 29), ["Alt"] = (0x12, 58, 56), ["Win"] = (0x5B, 55, 125),
            ["Insert"] = (0x2D, 114, 110), ["CapsLock"] = (0x14, 57, 58),
            // function keys, Print Screen and the media keys (the media keys have no key code on a Mac: the shortcuts skip them there)
            ["F1"] = (0x70, 122, 59), ["F2"] = (0x71, 120, 60), ["F3"] = (0x72, 99, 61), ["F4"] = (0x73, 118, 62), ["F5"] = (0x74, 96, 63), ["F6"] = (0x75, 97, 64),
            ["F7"] = (0x76, 98, 65), ["F8"] = (0x77, 100, 66), ["F9"] = (0x78, 101, 67), ["F10"] = (0x79, 109, 68), ["F11"] = (0x7A, 103, 87), ["F12"] = (0x7B, 111, 88),
            ["PrintScreen"] = (0x2C, 0, 99),
            ["VolumeMute"] = (0xAD, 0, 113), ["VolumeDown"] = (0xAE, 0, 114), ["VolumeUp"] = (0xAF, 0, 115), ["MediaPlayPause"] = (0xB3, 0, 164)
        };

        // Letters: Windows VK = ASCII code; macOS and Linux have their own physical layouts.
        ushort[] macLetters = [0, 11, 8, 2, 14, 3, 5, 4, 34, 38, 40, 37, 46, 45, 31, 35, 12, 15, 1, 17, 32, 9, 13, 7, 16, 6];
        ushort[] linuxLetters = [30, 48, 46, 32, 18, 33, 34, 35, 23, 36, 37, 38, 50, 49, 24, 25, 16, 19, 31, 20, 22, 47, 17, 45, 21, 44];
        macLetters[0] = 0;
        for (var i = 0; i < 26; i++)
            t[((char)('A' + i)).ToString()] = ((ushort)('A' + i), macLetters[i], linuxLetters[i]);

        ushort[] macDigits = [29, 18, 19, 20, 21, 23, 22, 26, 28, 25];
        ushort[] linuxDigits = [11, 2, 3, 4, 5, 6, 7, 8, 9, 10];
        for (var i = 0; i < 10; i++)
            t[i.ToString()] = ((ushort)('0' + i), macDigits[i], linuxDigits[i]);

        ushort[] macF = [122, 120, 99, 118, 96, 97, 98, 100, 101, 109, 103, 111];
        ushort[] linuxF = [59, 60, 61, 62, 63, 64, 65, 66, 67, 68, 87, 88];
        for (var i = 0; i < 12; i++)
            t[$"F{i + 1}"] = ((ushort)(0x70 + i), macF[i], linuxF[i]);

        return t;
    }

    /// <summary>Taps a key by name (letters, digits, arrows, F-keys, punctuation...). Prefix with "Shift+" for a shifted key.</summary>
    public void SendKeyTap(string keyName)
    {
        if (string.IsNullOrWhiteSpace(keyName))
            return;

        var shift = false;
        if (keyName.StartsWith("Shift+", StringComparison.OrdinalIgnoreCase) && keyName.Length > 6)
        {
            shift = true;
            keyName = keyName[6..];
        }

        if (!KeyTable.TryGetValue(keyName, out var codes))
            return;

        if (OperatingSystem.IsWindows())
        {
            var inputs = new List<INPUT>();
            INPUT Key(ushort vk, bool up) => new() { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? KEYEVENTF_KEYUP : 0 } } };
            if (shift) inputs.Add(Key(0x10, false));
            inputs.Add(Key(codes.Win, false));
            inputs.Add(Key(codes.Win, true));
            if (shift) inputs.Add(Key(0x10, true));
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
        }
        else if (OperatingSystem.IsMacOS())
        {
            if (shift) PostMacKey(56, true);
            PostMacKey(codes.Mac, true);
            PostMacKey(codes.Mac, false);
            if (shift) PostMacKey(56, false);
        }
        else if (OperatingSystem.IsLinux() && EnsureLinuxUinput())
        {
            if (shift)
            {
                WriteUinputEvent(EV_KEY, 42, 1);
                WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
            }
            WriteUinputEvent(EV_KEY, codes.Linux, 1);
            WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
            WriteUinputEvent(EV_KEY, codes.Linux, 0);
            WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
            if (shift)
            {
                WriteUinputEvent(EV_KEY, 42, 0);
                WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
            }
        }
    }

    private static bool IsExtendedWinKey(ushort vk) => vk is >= 0x21 and <= 0x28 or 0x2D or 0x2E or 0x5B;

    public void KeyEvent(string keyName, bool isDown)
    {
        if (string.IsNullOrWhiteSpace(keyName) || !KeyTable.TryGetValue(keyName.Trim(), out var codes))
            return;

        if (OperatingSystem.IsWindows())
        {
            uint flags = (isDown ? 0u : KEYEVENTF_KEYUP) | (IsExtendedWinKey(codes.Win) ? 0x0001u : 0u);
            var inp = new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = codes.Win, dwFlags = flags } } };
            SendInput(1, new[] { inp }, Marshal.SizeOf<INPUT>());
        }
        else if (OperatingSystem.IsMacOS())
        {
            PostMacKey(codes.Mac, isDown);
        }
        else if (OperatingSystem.IsLinux() && EnsureLinuxUinput())
        {
            WriteUinputEvent(EV_KEY, codes.Linux, isDown ? 1 : 0);
            WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
        }
    }

    public void MouseButtonEx(int button, bool isDown)
    {
        if (button <= 1)
        {
            MouseButton(button == 1, isDown);
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            var inp = new INPUT { type = INPUT_MOUSE, U = new InputUnion { mi = new MOUSEINPUT { dwFlags = isDown ? 0x0020u : 0x0040u } } };
            SendInput(1, new[] { inp }, Marshal.SizeOf<INPUT>());
        }
        else if (OperatingSystem.IsMacOS())
        {
            var ev = CGEventCreateMouseEvent(nint.Zero, isDown ? 25u : 26u, GetMacCursorPos(), 2);
            if (ev != nint.Zero)
            {
                CGEventPost(kCGHIDEventTap, ev);
                CFRelease(ev);
            }
        }
        else if (OperatingSystem.IsLinux() && EnsureLinuxUinput())
        {
            WriteUinputEvent(EV_KEY, 0x112 /* BTN_MIDDLE */, isDown ? 1 : 0);
            WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
        }
    }

    private static readonly Dictionary<char, string> LinuxShifted = new()
    {
        ['!'] = "Shift+1", ['@'] = "Shift+2", ['#'] = "Shift+3", ['$'] = "Shift+4", ['%'] = "Shift+5", ['^'] = "Shift+6",
        ['&'] = "Shift+7", ['*'] = "Shift+8", ['('] = "Shift+9", [')'] = "Shift+0", ['_'] = "Shift+-", ['+'] = "Shift+=",
        [':'] = "Shift+;", ['"'] = "Shift+'", ['<'] = "Shift+,", ['>'] = "Shift+.", ['?'] = "Shift+/", ['{'] = "Shift+[",
        ['}'] = "Shift+]", ['|'] = "Shift+\\", ['~'] = "Shift+`"
    };

    public void SendText(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        if (OperatingSystem.IsWindows())
        {
            var inputs = new List<INPUT>(text.Length * 2);
            foreach (char ch in text)
            {
                inputs.Add(new INPUT
                {
                    type = INPUT_KEYBOARD,
                    U = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE } }
                });
                inputs.Add(new INPUT
                {
                    type = INPUT_KEYBOARD,
                    U = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP } }
                });
            }
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
        }
        else if (OperatingSystem.IsMacOS())
        {
            var utf16 = text.ToCharArray();
            var down = CGEventCreateKeyboardEvent(nint.Zero, 0, true);
            var up = CGEventCreateKeyboardEvent(nint.Zero, 0, false);
            if (down != nint.Zero)
            {
                CGEventKeyboardSetUnicodeString(down, (nuint)utf16.Length, utf16);
                CGEventPost(kCGHIDEventTap, down);
                CFRelease(down);
            }
            if (up != nint.Zero)
            {
                CGEventKeyboardSetUnicodeString(up, (nuint)utf16.Length, utf16);
                CGEventPost(kCGHIDEventTap, up);
                CFRelease(up);
            }
        }
        else if (OperatingSystem.IsLinux())
        {
            // uinput has no "type this character": press the matching keys on a US layout.
            foreach (var ch in text)
            {
                if (ch == ' ')
                    SendKeyTap("Space");
                else if (ch == '\n')
                    SendKeyTap("Enter");
                else if (char.IsAsciiLetterUpper(ch))
                    SendKeyTap("Shift+" + ch);
                else if (char.IsAsciiLetterLower(ch) || char.IsAsciiDigit(ch))
                    SendKeyTap(ch.ToString());
                else if (LinuxShifted.TryGetValue(ch, out var shifted))
                    SendKeyTap(shifted);
                else
                    SendKeyTap(ch.ToString());
            }
        }
    }

    private static void PostMacKey(ushort keyCode, bool down)
    {
        var ev = CGEventCreateKeyboardEvent(nint.Zero, keyCode, down);
        if (ev != nint.Zero)
        {
            CGEventPost(kCGHIDEventTap, ev);
            CFRelease(ev);
        }
    }

    private static CGPoint GetMacCursorPos()
    {
        var ev = CGEventCreate(nint.Zero);
        if (ev == nint.Zero) return new CGPoint(0, 0);
        var pt = CGEventGetLocation(ev);
        CFRelease(ev);
        return pt;
    }

    // --- Linux uinput ---
    private const ushort EV_SYN = 0x00, EV_KEY = 0x01, EV_REL = 0x02;
    private const ushort SYN_REPORT = 0x00;
    private const ushort REL_X = 0x00, REL_Y = 0x01, REL_WHEEL = 0x08;
    private const ushort BTN_LEFT = 0x110, BTN_RIGHT = 0x111;

    private bool EnsureLinuxUinput()
    {
        if (_uinputInitialized)
            return _uinputStream is not null;
        _uinputInitialized = true;

        try
        {
            if (!File.Exists("/dev/uinput"))
                return false;

            _uinputStream = new FileStream("/dev/uinput", FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            int fd = (int)_uinputStream.SafeFileHandle.DangerousGetHandle();

            Ioctl(fd, 0x40045564 /* UI_SET_EVBIT */, EV_KEY);
            Ioctl(fd, 0x40045564 /* UI_SET_EVBIT */, EV_REL);
            Ioctl(fd, 0x40045566 /* UI_SET_RELBIT */, REL_X);
            Ioctl(fd, 0x40045566 /* UI_SET_RELBIT */, REL_Y);
            Ioctl(fd, 0x40045566 /* UI_SET_RELBIT */, REL_WHEEL);
            Ioctl(fd, 0x40045565 /* UI_SET_KEYBIT */, BTN_LEFT);
            Ioctl(fd, 0x40045565 /* UI_SET_KEYBIT */, BTN_RIGHT);
            Ioctl(fd, 0x40045565 /* UI_SET_KEYBIT */, 0x112 /* BTN_MIDDLE */);
            for (ushort k = 1; k < 255; k++)      // every ordinary key, so held keys from the controller mapper work too
                Ioctl(fd, 0x40045565, k);

            var dev = new UinputUserDev { name = Encoding.ASCII.GetBytes("RadialLauncher Virtual Input\0".PadRight(80, '\0'))[..80] };
            var bytes = new byte[Marshal.SizeOf<UinputUserDev>()];
            var ptr = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.StructureToPtr(dev, ptr, false);
                Marshal.Copy(ptr, bytes, 0, bytes.Length);
                _uinputStream.Write(bytes, 0, bytes.Length);
                _uinputStream.Flush();
            }
            finally { Marshal.FreeHGlobal(ptr); }

            Ioctl(fd, 0x5501 /* UI_DEV_CREATE */, 0);
            return true;
        }
        catch
        {
            _uinputStream?.Dispose();
            _uinputStream = null;
            return false;
        }
    }

    private void WriteUinputEvent(ushort type, ushort code, int value)
    {
        if (_uinputStream is null) return;
        Span<byte> ev = stackalloc byte[24];
        ev.Clear();
        BitConverter.TryWriteBytes(ev[16..20], type);
        BitConverter.TryWriteBytes(ev[18..20], code);
        BitConverter.TryWriteBytes(ev[20..24], value);
        try
        {
            _uinputStream.Write(ev);
            _uinputStream.Flush();
        }
        catch { }
    }

    public void Dispose()
    {
        _uinputStream?.Dispose();
        _uinputStream = null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UinputUserDev
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 80)]
        public byte[] name;
        public ushort id_bustype;
        public ushort id_vendor;
        public ushort id_product;
        public ushort id_version;
        public int ff_effects_max;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
        public int[] absmax;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
        public int[] absmin;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
        public int[] absfuzz;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 64)]
        public int[] absflat;
    }

    [DllImport("libc", EntryPoint = "ioctl")]
    private static extern int Ioctl(int fd, ulong request, int arg);

    // --- Windows SendInput ---
    private const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    private const uint MOUSEEVENTF_MOVE = 0x0001, MOUSEEVENTF_LEFTDOWN = 0x0002, MOUSEEVENTF_LEFTUP = 0x0004,
        MOUSEEVENTF_RIGHTDOWN = 0x0008, MOUSEEVENTF_RIGHTUP = 0x0010, MOUSEEVENTF_WHEEL = 0x0800;
    private const uint KEYEVENTF_KEYUP = 0x0002, KEYEVENTF_UNICODE = 0x0004;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion U; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public nint dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public nint dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    // --- macOS CGEvent ---
    private const uint kCGHIDEventTap = 0;
    private const uint kCGEventLeftMouseDown = 1, kCGEventLeftMouseUp = 2, kCGEventRightMouseDown = 3, kCGEventRightMouseUp = 4, kCGEventMouseMoved = 5;

    [StructLayout(LayoutKind.Sequential)]
    private struct CGPoint(double x, double y) { public double X = x; public double Y = y; }

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nint CGEventCreate(nint source);
    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern CGPoint CGEventGetLocation(nint ev);
    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nint CGEventCreateMouseEvent(nint source, uint mouseType, CGPoint mouseCursorPosition, uint mouseButton);
    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nint CGEventCreateScrollWheelEvent(nint source, uint units, uint wheelCount, int wheel1);
    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern nint CGEventCreateKeyboardEvent(nint source, ushort virtualKey, bool keyDown);
    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern void CGEventKeyboardSetUnicodeString(nint ev, nuint stringLength, char[] unicodeString);
    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern void CGEventPost(uint tap, nint ev);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(nint obj);
}
