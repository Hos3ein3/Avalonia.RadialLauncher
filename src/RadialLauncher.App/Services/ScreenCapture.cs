using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace RadialLauncher.App.Services;

/// <summary>
/// Grabs a snapshot of a monitor (whatever app/game is running under the menu). The menu windows
/// call this *before* they are shown so the snapshot never contains the menu itself.
/// </summary>
internal static class ScreenCapture
{
    public static string? LastError { get; private set; }

    public static Bitmap? TryCapture(Screen screen)
    {
        LastError = null;
        try
        {
            if (OperatingSystem.IsMacOS())
                return CaptureMac(screen);
            if (OperatingSystem.IsWindows())
                return CaptureWindows(screen);
            if (OperatingSystem.IsLinux())
                return CaptureLinux(screen);
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }

        return null;
    }

    /// <summary>Command-line screenshot tools, tried in order (Wayland-capable ones first).</summary>
    public static readonly (string Tool, string[] Args)[] LinuxTools =
    [
        ("spectacle", ["-b", "-n", "-f", "-o", "{file}"]),
        ("gnome-screenshot", ["-f", "{file}"]),
        ("grim", ["{file}"]),
        ("import", ["-window", "root", "{file}"]),
    ];

    public static string? FindOnPath(string tool)
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(':', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(dir, tool);
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    public static bool IsLinuxCaptureAvailable() => LinuxTools.Any(t => FindOnPath(t.Tool) is not null);

    private static Bitmap? CaptureLinux(Screen screen)
    {
        foreach (var (tool, args) in LinuxTools)
        {
            var exe = FindOnPath(tool);
            if (exe is null)
                continue;

            var file = Path.Combine(Path.GetTempPath(), $"radiallauncher-backdrop-{Guid.NewGuid():N}.png");
            try
            {
                var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
                foreach (var a in args)
                    psi.ArgumentList.Add(a == "{file}" ? file : a);

                using var proc = Process.Start(psi);
                if (proc is null)
                    continue;
                if (!proc.WaitForExit(5000))
                {
                    try { proc.Kill(); } catch { /* ignore */ }
                    continue;
                }

                if (proc.ExitCode != 0 || !File.Exists(file) || new FileInfo(file).Length == 0)
                {
                    LastError = $"{tool} exit code {proc.ExitCode}";
                    continue;
                }

                using var stream = File.OpenRead(file);
                var bmp = new Bitmap(stream);

                // These tools capture the whole desktop. Only trust the result when it matches this screen's shape
                // (single monitor); otherwise the snapshot would be misaligned.
                var shot = (double)bmp.PixelSize.Width / bmp.PixelSize.Height;
                var wanted = (double)screen.Bounds.Width / screen.Bounds.Height;
                if (Math.Abs(shot - wanted) / wanted > 0.02)
                {
                    LastError = $"{tool} captured {bmp.PixelSize} which does not match the target screen {screen.Bounds.Size} (multi-monitor?)";
                    bmp.Dispose();
                    continue;
                }

                return bmp;
            }
            catch (Exception ex)
            {
                LastError = $"{tool}: {ex.Message}";
            }
            finally
            {
                try { File.Delete(file); } catch { /* ignore */ }
            }
        }

        LastError ??= "no screenshot tool found (install spectacle, gnome-screenshot, grim or imagemagick)";
        return null;
    }

    private static Bitmap? CaptureMac(Screen screen)
    {
        var scale = WindowFocusHelper.UnitsPerDip(screen.Scaling); // mac: bounds already in points
        var b = screen.Bounds;
        var file = Path.Combine(Path.GetTempPath(), $"radiallauncher-backdrop-{Guid.NewGuid():N}.png");
        try
        {
            var region = FormattableString.Invariant($"{b.X / scale:0.##},{b.Y / scale:0.##},{b.Width / scale:0.##},{b.Height / scale:0.##}");
            var psi = new ProcessStartInfo("/usr/sbin/screencapture")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-x");
            psi.ArgumentList.Add("-t");
            psi.ArgumentList.Add("png");
            psi.ArgumentList.Add("-R");
            psi.ArgumentList.Add(region);
            psi.ArgumentList.Add(file);

            using var proc = Process.Start(psi);
            if (proc is null)
                return null;
            if (!proc.WaitForExit(3000))
            {
                try { proc.Kill(); } catch { /* ignore */ }
                return null;
            }

            if (proc.ExitCode != 0 || !File.Exists(file))
            {
                LastError = $"screencapture exit code {proc.ExitCode} (Screen Recording permission missing for this app/terminal?)";
                return null;
            }

            using var stream = File.OpenRead(file);
            return new Bitmap(stream);
        }
        finally
        {
            try { File.Delete(file); } catch { /* ignore */ }
        }
    }

    private static Bitmap? CaptureWindows(Screen screen)
    {
        var b = screen.Bounds;
        int w = b.Width, h = b.Height;
        if (w <= 0 || h <= 0)
            return null;

        var hdcScreen = GetDC(IntPtr.Zero);
        if (hdcScreen == IntPtr.Zero)
            return null;

        var hdcMem = IntPtr.Zero;
        var hBmp = IntPtr.Zero;
        var oldObj = IntPtr.Zero;
        try
        {
            hdcMem = CreateCompatibleDC(hdcScreen);
            hBmp = CreateCompatibleBitmap(hdcScreen, w, h);
            if (hdcMem == IntPtr.Zero || hBmp == IntPtr.Zero)
                return null;

            oldObj = SelectObject(hdcMem, hBmp);
            if (!BitBlt(hdcMem, 0, 0, w, h, hdcScreen, b.X, b.Y, SRCCOPY | CAPTUREBLT))
                return null;

            var info = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = w,
                biHeight = -h,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = 0
            };

            var buffer = new byte[w * h * 4];
            if (GetDIBits(hdcMem, hBmp, 0, (uint)h, buffer, ref info, 0) == 0)
                return null;

            var wb = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            using (var fb = wb.Lock())
            {
                var rowBytes = w * 4;
                for (var y = 0; y < h; y++)
                    Marshal.Copy(buffer, y * rowBytes, fb.Address + (y * fb.RowBytes), rowBytes);
            }

            return wb;
        }
        finally
        {
            if (hdcMem != IntPtr.Zero && oldObj != IntPtr.Zero)
                SelectObject(hdcMem, oldObj);
            if (hBmp != IntPtr.Zero)
                DeleteObject(hBmp);
            if (hdcMem != IntPtr.Zero)
                DeleteDC(hdcMem);
            ReleaseDC(IntPtr.Zero, hdcScreen);
        }
    }

    private const int SRCCOPY = 0x00CC0020;
    private const int CAPTUREBLT = 0x40000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr hdcDest, int x, int y, int w, int h, IntPtr hdcSrc, int xSrc, int ySrc, int rop);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr hdc, IntPtr hBmp, uint start, uint lines, [Out] byte[] bits, ref BITMAPINFOHEADER info, uint usage);
}
