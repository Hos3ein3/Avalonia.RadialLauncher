using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

public sealed class AvaloniaOverlaySelfTestHost : IOverlaySelfTestHost
{
    public async Task<OverlayHostWindowSnapshot> RunFullscreenWindowProbeAsync(CancellationToken cancellationToken = default)
    {
        return await Dispatcher.UIThread.InvokeAsync(async () =>
        {
            Window? testGameWindow = null;
            Window? overlayTestWindow = null;
            try
            {
                testGameWindow = new Window
                {
                    Title = "RadialLauncher SelfTest Fullscreen Target",
                    WindowState = WindowState.FullScreen,
                    SystemDecorations = SystemDecorations.None,
                    Background = Brushes.Black,
                    ShowInTaskbar = false,
                    Content = new TextBlock
                    {
                        Text = "Overlay Self-Test Target",
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };

                overlayTestWindow = new Window
                {
                    Title = "RadialLauncher SelfTest Overlay",
                    Width = 320,
                    Height = 160,
                    SystemDecorations = SystemDecorations.None,
                    Topmost = true,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Background = Brushes.DarkSlateBlue,
                    Content = new TextBlock
                    {
                        Text = "Overlay Probe",
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };

                testGameWindow.Show();
                await Task.Delay(120, cancellationToken);

                overlayTestWindow.Show();
                WindowFocusHelper.ApplyOverlayWindowFlags(overlayTestWindow, noActivate: true);
                await Task.Delay(150, cancellationToken);

                var testShown = testGameWindow.IsVisible;
                var overlayShown = overlayTestWindow.IsVisible;

                bool? visibleNative = null;
                bool? aboveInZOrder = null;
                bool? activated = null;
                bool? dwmCloaked = null;
                bool? x11Above = null;
                long? macLevel = null;
                ulong? macBehavior = null;
                string? note = null;

                if (OperatingSystem.IsWindows())
                {
                    var testHwnd = testGameWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                    var overHwnd = overlayTestWindow.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                    visibleNative = WindowFocusHelper.IsWindowVisibleNative(overHwnd);
                    aboveInZOrder = WindowFocusHelper.IsWindowAboveInZOrder(overHwnd, testHwnd);
                    dwmCloaked = WindowFocusHelper.IsWindowCloakedDwm(overHwnd);
                    activated = WindowFocusHelper.DidForegroundActivationSucceed(overlayTestWindow);
                    note = $"Win32 HWND probe: Visible={visibleNative}, AboveTest={aboveInZOrder}, Activated={activated}, DwmCloaked={dwmCloaked}";
                }
                else if (OperatingSystem.IsMacOS())
                {
                    (macLevel, macBehavior) = WindowFocusHelper.ReadMacOverlayWindowState(overlayTestWindow);
                    note = $"macOS NSWindow probe: Level={macLevel}, CollectionBehavior={macBehavior} (needs verification on a real Mac)";
                }
                else if (OperatingSystem.IsLinux())
                {
                    x11Above = WindowFocusHelper.CheckX11StateAbove(overlayTestWindow);
                    note = x11Above is not null
                        ? $"Linux X11 probe: _NET_WM_STATE_ABOVE={x11Above}"
                        : "Linux Wayland probe: overlay window shown over fullscreen test window.";
                }

                return new OverlayHostWindowSnapshot(
                    testShown,
                    overlayShown,
                    visibleNative,
                    aboveInZOrder,
                    activated,
                    dwmCloaked,
                    x11Above,
                    macLevel,
                    macBehavior,
                    note);
            }
            finally
            {
                try { overlayTestWindow?.Close(); } catch { }
                try { testGameWindow?.Close(); } catch { }
            }
        });
    }
}
