using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

/// <summary>
/// Cross-platform gamepad input service:
/// - Windows: XInput (xinput1_4.dll) polling at 30 Hz
/// - Linux: /dev/input/js0 kernel joystick event stream
/// - macOS: Safe no-op fallback (no native GameController binding)
/// </summary>
public sealed class GamepadInputService : IGamepadInputService
{
    private readonly IPlatformService _platform;
    private readonly ILogger<GamepadInputService> _logger;
    private CancellationTokenSource? _cts;
    private Task? _pollTask;

    public bool IsEnabled { get; private set; }

    public event Action<double, double>? StickMoved;
    public event Action? ConfirmPressed;
    public event Action? BackPressed;

    public GamepadInputService(IPlatformService platform, ILogger<GamepadInputService> logger)
    {
        _platform = platform;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (IsEnabled)
            return Task.CompletedTask;

        IsEnabled = true;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var ct = _cts.Token;

        if (_platform.IsWindows)
            _pollTask = Task.Run(() => PollXInputLoopAsync(ct), ct);
        else if (_platform.IsLinux)
            _pollTask = Task.Run(() => ReadLinuxJoystickLoopAsync(ct), ct);

        return Task.CompletedTask;
    }

    public async Task StopAsync()
    {
        IsEnabled = false;
        if (_cts is not null)
        {
            _cts.Cancel();
            if (_pollTask is not null)
            {
                try { await _pollTask.ConfigureAwait(false); } catch { }
            }
            _cts.Dispose();
            _cts = null;
            _pollTask = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
    }

    private async Task PollXInputLoopAsync(CancellationToken ct)
    {
        ushort prevButtons = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (XInputGetState(0, out var state) == 0)
                {
                    var nx = Math.Clamp(state.Gamepad.sThumbLX / 32767.0, -1.0, 1.0);
                    var ny = Math.Clamp(-state.Gamepad.sThumbLY / 32767.0, -1.0, 1.0);
                    if (Math.Sqrt((nx * nx) + (ny * ny)) >= 0.35)
                        StickMoved?.Invoke(nx, ny);

                    var buttons = state.Gamepad.wButtons;
                    if ((buttons & 0x1000) != 0 && (prevButtons & 0x1000) == 0) // A
                        ConfirmPressed?.Invoke();
                    if ((buttons & 0x2000) != 0 && (prevButtons & 0x2000) == 0) // B
                        BackPressed?.Invoke();
                    prevButtons = buttons;
                }
            }
            catch (DllNotFoundException)
            {
                _logger.LogDebug("XInput DLL not available.");
                break;
            }
            catch
            {
                // Ignore transient read errors.
            }

            await Task.Delay(33, ct).ConfigureAwait(false);
        }
    }

    private async Task ReadLinuxJoystickLoopAsync(CancellationToken ct)
    {
        const string devicePath = "/dev/input/js0";
        if (!File.Exists(devicePath))
        {
            _logger.LogDebug("No Linux joystick device found at {DevicePath}.", devicePath);
            return;
        }

        try
        {
            await using var fs = new FileStream(devicePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64, useAsync: true);
            var buffer = new byte[8];
            double axisX = 0;
            double axisY = 0;

            while (!ct.IsCancellationRequested)
            {
                var read = await fs.ReadAsync(buffer.AsMemory(0, 8), ct).ConfigureAwait(false);
                if (read < 8)
                    break;

                var value = BitConverter.ToInt16(buffer, 4);
                var type = buffer[6] & ~0x80;
                var number = buffer[7];

                if (type == 0x01 && value == 1) // Button press
                {
                    if (number == 0) ConfirmPressed?.Invoke();
                    else if (number == 1) BackPressed?.Invoke();
                }
                else if (type == 0x02) // Axis
                {
                    if (number == 0) axisX = Math.Clamp(value / 32767.0, -1.0, 1.0);
                    else if (number == 1) axisY = Math.Clamp(value / 32767.0, -1.0, 1.0);

                    if (Math.Sqrt((axisX * axisX) + (axisY * axisY)) >= 0.35)
                        StickMoved?.Invoke(axisX, axisY);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Linux joystick loop stopped.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint dwPacketNumber;
        public XInputGamepad Gamepad;
    }

    public void Rumble(float strength = 0.4f, int durationMs = 45)
    {
        if (!OperatingSystem.IsWindows())
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                var speed = (ushort)(Math.Clamp(strength, 0f, 1f) * ushort.MaxValue);
                var vib = new XInputVibration { wLeftMotorSpeed = speed, wRightMotorSpeed = speed };
                XInputSetState(0, ref vib);
                await Task.Delay(Math.Clamp(durationMs, 15, 500)).ConfigureAwait(false);
                var zero = new XInputVibration();
                XInputSetState(0, ref zero);
            }
            catch
            {
                // Ignore if XInput vibration is unavailable.
            }
        });
    }

    private struct XInputVibration
    {
        public ushort wLeftMotorSpeed;
        public ushort wRightMotorSpeed;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint dwUserIndex, out XInputState pState);

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputSetState(uint dwUserIndex, ref XInputVibration pVibration);
}
