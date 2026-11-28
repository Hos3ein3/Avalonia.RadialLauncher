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

    public void SendKeyTap(string keyName)
    {
        if (OperatingSystem.IsWindows())
        {
            ushort vk = keyName switch
            {
                "Backspace" => 0x08,
                "Tab" => 0x09,
                "Enter" => 0x0D,
                "Escape" => 0x1B,
                "Space" => 0x20,
                "Left" => 0x25,
                "Up" => 0x26,
                "Right" => 0x27,
                "Down" => 0x28,
                _ => 0
            };
            if (vk == 0) return;
            var down = new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = vk } } };
            var up = new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = KEYEVENTF_KEYUP } } };
            SendInput(2, new[] { down, up }, Marshal.SizeOf<INPUT>());
        }
        else if (OperatingSystem.IsMacOS())
        {
            ushort code = keyName switch
            {
                "Backspace" => 51,
                "Tab" => 48,
                "Enter" => 36,
                "Escape" => 53,
                "Space" => 49,
                "Left" => 123,
                "Right" => 124,
                "Down" => 125,
                "Up" => 126,
                _ => ushort.MaxValue
            };
            if (code == ushort.MaxValue) return;
            PostMacKey(code, true);
            PostMacKey(code, false);
        }
        else if (OperatingSystem.IsLinux() && EnsureLinuxUinput())
        {
            ushort code = keyName switch
            {
                "Backspace" => 14,
                "Tab" => 15,
                "Enter" => 28,
                "Escape" => 1,
                "Space" => 57,
                "Left" => 105,
                "Right" => 106,
                "Up" => 103,
                "Down" => 108,
                _ => 0
            };
            if (code == 0) return;
            WriteUinputEvent(EV_KEY, code, 1);
            WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
            WriteUinputEvent(EV_KEY, code, 0);
            WriteUinputEvent(EV_SYN, SYN_REPORT, 0);
        }
    }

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
            // For ASCII/basic keys via uinput or xdotool/ydotool fallback if available
            if (text == " ")
                SendKeyTap("Space");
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
            foreach (ushort k in new ushort[] { 1, 14, 15, 28, 57, 103, 105, 106, 108 })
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
