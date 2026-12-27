using RadialLauncher.Core.Models;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

/// <summary>
/// Cross-platform gamepad input service:
/// - Optional SDL2 GameController listener (macOS / Linux / Windows when libSDL2 is present)
/// - Windows fallback: XInput (xinput1_4.dll) polling at 30 Hz
/// - Linux fallback: /dev/input/js0 kernel joystick event stream
/// </summary>
public sealed class GamepadInputService : IGamepadInputService
{
    private readonly IPlatformService _platform;
    private readonly ILogger<GamepadInputService> _logger;
    private CancellationTokenSource? _cts;
    private Task? _pollTask;

    public bool IsEnabled { get; private set; }

    public event Action<double, double>? StickMoved;
    public event Action<double, double>? RightStickMoved;
    public event Action<GamepadSnapshot>? SnapshotUpdated;
    private volatile int _pollIntervalMs = 33;
    private volatile bool _connected;
    public bool HasConnectedController => _connected;
    public int PollIntervalMs { get => _pollIntervalMs; set => _pollIntervalMs = Math.Clamp(value, 4, 100); }
    private void RaiseSnapshot(GamepadSnapshot snap) { var h = SnapshotUpdated; if (h is not null) Guard(() => h(snap)); }
    public event Action? ConfirmPressed;
    public event Action? BackPressed;
    public event Action<string>? ButtonPressed;
    public event Action<double, double>? TouchpadMoved;
    public event Action<int>? TouchpadTapped;
    public event Action<string>? ButtonReleased;
    public string ActiveBackendName { get; private set; } = "None";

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

        if (TryInitSdl2())
        {
            ActiveBackendName = "SDL2";
            _pollTask = Task.Run(() => PollSdl2LoopAsync(ct), ct);
        }
        else if (_platform.IsWindows)
        {
            ActiveBackendName = "XInput";
            _pollTask = Task.Run(() => PollXInputLoopAsync(ct), ct);
        }
        else if (_platform.IsLinux)
        {
            ActiveBackendName = "/dev/input/js0";
            _pollTask = Task.Run(() => ReadLinuxJoystickLoopAsync(ct), ct);
        }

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

    // Listeners run on the polling thread. A listener that throws must never stop the polling loop (that used to make the
    // controller go dead after the first problem), so every raise is guarded.
    private void Guard(Action raise)
    {
        try
        {
            raise();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "A gamepad listener threw; input polling continues.");
        }
    }

    private void RaiseStick(double x, double y) => Guard(() => StickMoved?.Invoke(x, y));
    private void RaiseRightStick(double x, double y) => Guard(() => RightStickMoved?.Invoke(x, y));
    private void RaiseReleased(string key) => Guard(() => ButtonReleased?.Invoke(key));

    private void EmitButton(string key)
    {
        Guard(() => ButtonPressed?.Invoke(key));
        if (key == "FaceBottom")
            Guard(() => ConfirmPressed?.Invoke());
        else if (key == "FaceRight")
            Guard(() => BackPressed?.Invoke());
    }

    private async Task PollXInputLoopAsync(CancellationToken ct)
    {
        ushort prevButtons = 0;
        bool prevLt = false;
        bool prevRt = false;

        var xinputMap = new (ushort Mask, string Key)[]
        {
            (0x0001, "DpadUp"),
            (0x0002, "DpadDown"),
            (0x0004, "DpadLeft"),
            (0x0008, "DpadRight"),
            (0x0010, "Start"),
            (0x0020, "Back"),
            (0x0040, "L3"),
            (0x0080, "R3"),
            (0x0100, "LB"),
            (0x0200, "RB"),
            (0x1000, "FaceBottom"),
            (0x2000, "FaceRight"),
            (0x4000, "FaceLeft"),
            (0x8000, "FaceTop")
        };

        while (!ct.IsCancellationRequested)
        {
            try
            {
                // Use the first connected pad (it is not always slot 0, e.g. after a reconnect or with a second pad).
                XInputState state = default;
                var connected = false;
                for (uint slot = 0; slot < 4 && !connected; slot++)
                    connected = XInputGetState(slot, out state) == 0;

                _connected = connected;
                if (connected)
                {
                    var nx = Math.Clamp(state.Gamepad.sThumbLX / 32767.0, -1.0, 1.0);
                    var ny = Math.Clamp(-state.Gamepad.sThumbLY / 32767.0, -1.0, 1.0);
                    if (Math.Sqrt((nx * nx) + (ny * ny)) >= 0.35)
                        RaiseStick(nx, ny);

                    var rx = Math.Clamp(state.Gamepad.sThumbRX / 32767.0, -1.0, 1.0);
                    var ry = Math.Clamp(-state.Gamepad.sThumbRY / 32767.0, -1.0, 1.0);
                    if (Math.Sqrt((rx * rx) + (ry * ry)) >= 0.25)
                        RaiseRightStick(rx, ry);

                    var buttons = state.Gamepad.wButtons;
                    foreach (var (mask, key) in xinputMap)
                    {
                        bool down = (buttons & mask) != 0;
                        bool wasDown = (prevButtons & mask) != 0;
                        if (down && !wasDown)
                            EmitButton(key);
                        else if (!down && wasDown)
                            RaiseReleased(key);
                    }
                    prevButtons = buttons;

                    if (SnapshotUpdated is not null)
                    {
                        var held = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var (mask, key) in xinputMap)
                            if ((buttons & mask) != 0)
                                held.Add(key);
                        RaiseSnapshot(new GamepadSnapshot(held, nx, ny, rx, ry, state.Gamepad.bLeftTrigger / 255.0, state.Gamepad.bRightTrigger / 255.0));
                    }

                    bool lt = state.Gamepad.bLeftTrigger > 128;
                    if (lt && !prevLt) EmitButton("LT");
                    prevLt = lt;

                    bool rt = state.Gamepad.bRightTrigger > 128;
                    if (rt && !prevRt) EmitButton("RT");
                    prevRt = rt;
                }
            }
            catch (Exception ex)
            {
                // Keep polling: one failed read must not leave the controller dead until restart.
                _logger.LogDebug(ex, "XInput poll error.");
                await Task.Delay(250, ct).ConfigureAwait(false);
            }

            await Task.Delay(_pollIntervalMs, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Waits for a joystick device (/dev/input/js0..7) and re-opens it whenever it disappears, so a controller connected after the
    /// launcher started (or unplugged and plugged back in) works without restarting the app.
    /// </summary>
    private async Task ReadLinuxJoystickLoopAsync(CancellationToken ct)
    {
        var announced = false;
        while (!ct.IsCancellationRequested)
        {
            var dev = Enumerable.Range(0, 8).Select(i => $"/dev/input/js{i}").FirstOrDefault(File.Exists);
            if (dev is null)
            {
                announced = false;
                try { await Task.Delay(1500, ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
                continue;
            }

            if (!announced)
            {
                _logger.LogInformation("Controller connected: {Device}", dev);
                announced = true;
            }

            await ReadLinuxJoystickOnceAsync(dev, ct).ConfigureAwait(false);      // returns when the device goes away
            _connected = false;
            if (ct.IsCancellationRequested)
                return;
            announced = false;
            try { await Task.Delay(800, ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task ReadLinuxJoystickOnceAsync(string devPath, CancellationToken ct)
    {
        try
        {
            await using var fs = new FileStream(devPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 64, useAsync: true);
            _connected = true;
            var buf = new byte[8];
            double axisX = 0, axisY = 0;

            while (!ct.IsCancellationRequested)
            {
                var read = await fs.ReadAsync(buf.AsMemory(0, 8), ct).ConfigureAwait(false);
                if (read < 8)
                    break;

                var value = BitConverter.ToInt16(buf, 4);
                var type = buf[6] & 0x7F;
                var number = buf[7];

                if (type == 1 && value == 1) // button press
                {
                    var key = number switch
                    {
                        0 => "FaceBottom",
                        1 => "FaceRight",
                        2 => "FaceLeft",
                        3 => "FaceTop",
                        4 => "LB",
                        5 => "RB",
                        6 => "Back",
                        7 => "Start",
                        8 => "Guide",
                        9 => "L3",
                        10 => "R3",
                        _ => null
                    };
                    if (key is not null)
                        EmitButton(key);
                }
                else if (type == 2) // axis
                {
                    if (number == 0) axisX = Math.Clamp(value / 32767.0, -1.0, 1.0);
                    else if (number == 1) axisY = Math.Clamp(value / 32767.0, -1.0, 1.0);
                    else if (number == 6)
                    {
                        if (value < -16000) EmitButton("DpadLeft");
                        else if (value > 16000) EmitButton("DpadRight");
                    }
                    else if (number == 7)
                    {
                        if (value < -16000) EmitButton("DpadUp");
                        else if (value > 16000) EmitButton("DpadDown");
                    }

                    if (Math.Sqrt((axisX * axisX) + (axisY * axisY)) >= 0.35)
                        RaiseStick(axisX, axisY);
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

    // --- Optional SDL2 GameController backend (when SDL2 native library is installed) ---
    private nint _sdlHandle;
    private readonly List<nint> _sdlControllers = new();
    private delegate int SdlInitFn(uint flags);
    private delegate void SdlUpdateFn();
    private delegate int SdlNumJoysticksFn();
    private delegate int SdlIsGameControllerFn(int index);
    private delegate nint SdlGameControllerOpenFn(int index);
    private delegate void SdlGameControllerCloseFn(nint ctrl);
    private delegate byte SdlGameControllerGetButtonFn(nint ctrl, int button);
    private delegate short SdlGameControllerGetAxisFn(nint ctrl, int axis);
    private delegate int SdlGameControllerSetLedFn(nint ctrl, byte r, byte g, byte b);
    private delegate nint SdlGameControllerNameFn(nint ctrl);
    private delegate nint SdlGameControllerGetJoystickFn(nint ctrl);
    private delegate int SdlJoystickCurrentPowerLevelFn(nint joy);
    private delegate nint SdlJoystickGetSerialFn(nint joy);
    private delegate int SdlGameControllerRumbleFn(nint ctrl, ushort lowFreq, ushort highFreq, uint durationMs);
    private delegate void SdlPumpEventsFn();
    private delegate int SdlGetAttachedFn(nint ctrl);
    private delegate int SdlGetTouchpadFingerFn(nint ctrl, int touchpad, int finger, out byte state, out float x, out float y, out float pressure);
    private delegate int SdlSetHintFn([MarshalAs(UnmanagedType.LPStr)] string name, [MarshalAs(UnmanagedType.LPStr)] string value);

    private SdlUpdateFn? _sdlUpdate;
    private SdlNumJoysticksFn? _sdlNumJoysticks;
    private SdlIsGameControllerFn? _sdlIsGameController;
    private SdlGameControllerOpenFn? _sdlOpen;
    private SdlGameControllerCloseFn? _sdlClose;
    private SdlGameControllerGetButtonFn? _sdlGetButton;
    private SdlGameControllerGetAxisFn? _sdlGetAxis;
    private SdlGameControllerSetLedFn? _sdlSetLed;
    private SdlGameControllerNameFn? _sdlGetName;
    private SdlGameControllerGetJoystickFn? _sdlGetJoystick;
    private SdlJoystickCurrentPowerLevelFn? _sdlPowerLevel;
    private SdlJoystickGetSerialFn? _sdlGetSerial;
    private SdlGameControllerRumbleFn? _sdlRumble;
    private SdlPumpEventsFn? _sdlPump;
    private SdlGetAttachedFn? _sdlGetAttached;
    private SdlGetTouchpadFingerFn? _sdlGetFinger;

    private bool TryInitSdl2()
    {
        if (_sdlHandle != nint.Zero)
            return true;

        string[] candidates = OperatingSystem.IsMacOS()
            ? ["libSDL2-2.0.dylib", "libSDL2.dylib", "/opt/homebrew/lib/libSDL2-2.0.dylib", "/usr/local/lib/libSDL2-2.0.dylib"]
            : OperatingSystem.IsLinux()
                ? ["libSDL2-2.0.so.0", "libSDL2.so"]
                : ["SDL2.dll", Path.Combine(_platform.GetAppDataDirectory(), "SDL2.dll")];

        foreach (var lib in candidates)
        {
            if (NativeLibrary.TryLoad(lib, out var handle))
            {
                _sdlHandle = handle;
                break;
            }
        }

        if (_sdlHandle == nint.Zero)
            return false;

        try
        {
            var init = GetSdlProc<SdlInitFn>("SDL_Init");
            _sdlUpdate = GetSdlProc<SdlUpdateFn>("SDL_GameControllerUpdate");
            _sdlNumJoysticks = GetSdlProc<SdlNumJoysticksFn>("SDL_NumJoysticks");
            _sdlIsGameController = GetSdlProc<SdlIsGameControllerFn>("SDL_IsGameController");
            _sdlOpen = GetSdlProc<SdlGameControllerOpenFn>("SDL_GameControllerOpen");
            _sdlClose = GetSdlProc<SdlGameControllerCloseFn>("SDL_GameControllerClose");
            _sdlGetButton = GetSdlProc<SdlGameControllerGetButtonFn>("SDL_GameControllerGetButton");
            _sdlGetAxis = GetSdlProc<SdlGameControllerGetAxisFn>("SDL_GameControllerGetAxis");
            TryGetOptionalSdlProc("SDL_GameControllerSetLED", out _sdlSetLed);
            TryGetOptionalSdlProc("SDL_GameControllerName", out _sdlGetName);
            TryGetOptionalSdlProc("SDL_GameControllerGetJoystick", out _sdlGetJoystick);
            TryGetOptionalSdlProc("SDL_JoystickCurrentPowerLevel", out _sdlPowerLevel);
            TryGetOptionalSdlProc("SDL_JoystickGetSerial", out _sdlGetSerial);
            TryGetOptionalSdlProc("SDL_GameControllerRumble", out _sdlRumble);

            TryGetOptionalSdlProc("SDL_PumpEvents", out _sdlPump);
            TryGetOptionalSdlProc("SDL_GameControllerGetAttached", out _sdlGetAttached);
            TryGetOptionalSdlProc("SDL_GameControllerGetTouchpadFinger", out _sdlGetFinger);
            // Controllers must keep working while the launcher has no window in front, and be noticed when they are plugged in later.
            if (NativeLibrary.TryGetExport(_sdlHandle, "SDL_SetHint", out var hintPtr))
            {
                var setHint = Marshal.GetDelegateForFunctionPointer<SdlSetHintFn>(hintPtr);
                setHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
                setHint("SDL_JOYSTICK_HIDAPI", "1");
            }

            const uint SDL_INIT_GAMECONTROLLER = 0x00002000;
            return init(SDL_INIT_GAMECONTROLLER) == 0;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "SDL2 GameController initialization skipped.");
            return false;
        }
    }

    private void TryGetOptionalSdlProc<T>(string name, out T? fn) where T : Delegate
    {
        if (NativeLibrary.TryGetExport(_sdlHandle, name, out var ptr))
            fn = Marshal.GetDelegateForFunctionPointer<T>(ptr);
        else
            fn = null;
    }

    private T GetSdlProc<T>(string name) where T : Delegate
    {
        var ptr = NativeLibrary.GetExport(_sdlHandle, name);
        return Marshal.GetDelegateForFunctionPointer<T>(ptr);
    }

    private double _touchX = 0.5;
    private int _touchMaxFingers;
    public double TouchpadX => _touchX;

    /// <summary>Reads the first two fingers of the first touchpad (PS4 / PS5) and raises movement and tap events.</summary>
    private void PollTouchpad(nint controller, ref bool touching, ref DateTime touchStart, ref float lastX, ref float lastY, ref float travel)
    {
        if (_sdlGetFinger is null || (TouchpadMoved is null && TouchpadTapped is null))
            return;
        try
        {
            if (_sdlGetFinger(controller, 0, 0, out var state, out var x, out var y, out _) != 0)
                return;             // this pad has no touchpad
            var fingers = state != 0 ? 1 : 0;
            if (fingers == 1 && _sdlGetFinger(controller, 0, 1, out var state2, out _, out _, out _) == 0 && state2 != 0)
                fingers = 2;
            if (fingers > 0)
            {
                _touchX = x;
                if (!touching) { touching = true; touchStart = DateTime.UtcNow; travel = 0; _touchMaxFingers = fingers; }
                else
                {
                    _touchMaxFingers = Math.Max(_touchMaxFingers, fingers);
                    var dx = x - lastX; var dy = y - lastY;
                    travel += Math.Abs(dx) + Math.Abs(dy);
                    if (fingers == 1 && _touchMaxFingers == 1 && (dx != 0 || dy != 0))
                        Guard(() => TouchpadMoved?.Invoke(dx * 1920.0, dy * 1080.0));
                }
                lastX = x; lastY = y;
            }
            else if (touching)
            {
                touching = false;
                if (travel < 0.03f && (DateTime.UtcNow - touchStart).TotalMilliseconds < 250)
                {
                    var count = _touchMaxFingers;
                    Guard(() => TouchpadTapped?.Invoke(count));
                }
            }
        }
        catch { }
    }

    private async Task PollSdl2LoopAsync(CancellationToken ct)
    {
        nint controller = nint.Zero;
        var prevButtons = new bool[24];
        bool prevLt = false, prevRt = false;
        bool touching = false; DateTime touchStart = DateTime.MinValue; float lastX = 0, lastY = 0, touchTravel = 0;

        var sdlButtons = new (int Index, string Key)[]
        {
            (0, "FaceBottom"), (1, "FaceRight"), (2, "FaceLeft"), (3, "FaceTop"),
            (4, "Back"), (5, "Guide"), (6, "Start"),
            (7, "L3"), (8, "R3"), (9, "LB"), (10, "RB"),
            (11, "DpadUp"), (12, "DpadDown"), (13, "DpadLeft"), (14, "DpadRight"),
            (15, "Misc1"),   // SDL_CONTROLLER_BUTTON_MISC1: PS5 mic-mute, Xbox Share
            (20, "Touchpad") // SDL_CONTROLLER_BUTTON_TOUCHPAD (PS4 / PS5 pads)
        };

        while (!ct.IsCancellationRequested)
        {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                // SDL only notices controllers that are connected (or removed) after start-up when its event queue is pumped.
                _sdlPump?.Invoke();
                _sdlUpdate?.Invoke();

                if (controller != nint.Zero && _sdlGetAttached is not null && _sdlGetAttached(controller) == 0)
                {
                    // unplugged: forget it so the next one plugged in is opened
                    _logger.LogInformation("Controller disconnected.");
                    _connected = false;
                    CloseSdlController(ref controller);
                    Array.Clear(prevButtons);
                }

                if (controller == nint.Zero && _sdlNumJoysticks is not null && _sdlIsGameController is not null && _sdlOpen is not null)
                {
                    var count = _sdlNumJoysticks();
                    for (int i = 0; i < count; i++)
                    {
                        if (_sdlIsGameController(i) != 0)
                        {
                            controller = _sdlOpen(i);
                            if (controller != nint.Zero)
                            {
                                lock (_sdlControllers)
                                    _sdlControllers.Add(controller);
                                _logger.LogInformation("Controller connected (SDL2).");
                                _connected = true;
                                break;
                            }
                        }
                    }
                }

                if (controller != nint.Zero && _sdlGetButton is not null && _sdlGetAxis is not null)
                {
                    var lx = Math.Clamp(_sdlGetAxis(controller, 0) / 32767.0, -1.0, 1.0);
                    var ly = Math.Clamp(_sdlGetAxis(controller, 1) / 32767.0, -1.0, 1.0);
                    if (Math.Sqrt((lx * lx) + (ly * ly)) >= 0.35)
                        RaiseStick(lx, ly);

                    var rx = Math.Clamp(_sdlGetAxis(controller, 2) / 32767.0, -1.0, 1.0);
                    var ry = Math.Clamp(_sdlGetAxis(controller, 3) / 32767.0, -1.0, 1.0);
                    if (Math.Sqrt((rx * rx) + (ry * ry)) >= 0.25)
                        RaiseRightStick(rx, ry);

                    foreach (var (idx, key) in sdlButtons)
                    {
                        bool pressed = _sdlGetButton(controller, idx) != 0;
                        if (pressed && !prevButtons[idx])
                            EmitButton(key);
                        else if (!pressed && prevButtons[idx])
                            RaiseReleased(key);
                        prevButtons[idx] = pressed;
                    }

                    PollTouchpad(controller, ref touching, ref touchStart, ref lastX, ref lastY, ref touchTravel);

                    bool lt = _sdlGetAxis(controller, 4) > 16000;
                    if (lt && !prevLt) EmitButton("LT");
                    prevLt = lt;

                    bool rt = _sdlGetAxis(controller, 5) > 16000;
                    if (rt && !prevRt) EmitButton("RT");
                    prevRt = rt;

                    if (SnapshotUpdated is not null)
                    {
                        var held = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var (idx, key) in sdlButtons)
                            if (prevButtons[idx])
                                held.Add(key);
                        RaiseSnapshot(new GamepadSnapshot(held, lx, ly, rx, ry,
                            Math.Clamp(_sdlGetAxis(controller, 4) / 32767.0, 0, 1), Math.Clamp(_sdlGetAxis(controller, 5) / 32767.0, 0, 1)));
                    }
                }

                await Task.Delay(_pollIntervalMs, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            break; // normal shutdown
        }
        catch (Exception ex)
        {
            // Keep the controller alive: drop the handle (it is reopened on the next pass) and carry on.
            _logger.LogDebug(ex, "SDL2 poll error; reopening the controller.");
            CloseSdlController(ref controller);
            Array.Clear(prevButtons);
            try { await Task.Delay(500, ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
        }
        }

        CloseSdlController(ref controller);
    }

    private void CloseSdlController(ref nint controller)
    {
        if (controller == nint.Zero)
            return;

        lock (_sdlControllers)
            _sdlControllers.Remove(controller);
        try { _sdlClose?.Invoke(controller); } catch { /* handle already invalid */ }
        controller = nint.Zero;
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
        var clampedStrength = Math.Clamp(strength, 0f, 1f);
        var clampedMs = Math.Clamp(durationMs, 15, 500);
        var speed = (ushort)(clampedStrength * ushort.MaxValue);

        if (_sdlRumble is not null)
        {
            lock (_sdlControllers)
            {
                if (_sdlControllers.Count > 0)
                {
                    foreach (var ctrl in _sdlControllers)
                    {
                        try { _sdlRumble(ctrl, speed, speed, (uint)clampedMs); } catch { }
                    }
                    return;
                }
            }
        }

        if (!OperatingSystem.IsWindows())
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                var vib = new XInputVibration { wLeftMotorSpeed = speed, wRightMotorSpeed = speed };
                XInputSetState(0, ref vib);
                await Task.Delay(clampedMs).ConfigureAwait(false);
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

    public bool IdentifyController(string controllerId, byte r, byte g, byte b)
    {
        var match = GetConnectedControllers().ToList().FindIndex(c => c.Id == controllerId);
        lock (_sdlControllers)
        {
            if (match < 0 || match >= _sdlControllers.Count)
                return false;
            var ctrl = _sdlControllers[match];
            try { _sdlSetLed?.Invoke(ctrl, r, g, b); } catch { }
            try { _sdlRumble?.Invoke(ctrl, 40000, 40000, 400); } catch { }
            return _sdlSetLed is not null || _sdlRumble is not null;
        }
    }

    public bool SetControllerLightbar(string controllerId, byte r, byte g, byte b)
    {
        var match = GetConnectedControllers().ToList().FindIndex(c => c.Id == controllerId);
        lock (_sdlControllers)
        {
            if (_sdlSetLed is null || match < 0 || match >= _sdlControllers.Count)
                return false;
            try { _sdlSetLed(_sdlControllers[match], r, g, b); return true; } catch { return false; }
        }
    }

    public bool RumbleController(string controllerId, float strength = 0.6f, int durationMs = 400)
    {
        var match = GetConnectedControllers().ToList().FindIndex(c => c.Id == controllerId);
        lock (_sdlControllers)
        {
            if (_sdlRumble is null || match < 0 || match >= _sdlControllers.Count)
                return false;
            var speed = (ushort)(Math.Clamp(strength, 0f, 1f) * 65535);
            try { _sdlRumble(_sdlControllers[match], speed, speed, (uint)Math.Clamp(durationMs, 20, 2000)); return true; } catch { return false; }
        }
    }

    public void SetLightbarColor(byte r, byte g, byte b)
    {
        if (_sdlSetLed is null)
            return;

        lock (_sdlControllers)
        {
            foreach (var ctrl in _sdlControllers)
            {
                try { _sdlSetLed(ctrl, r, g, b); } catch { }
            }
        }
    }

    /// <summary>
    /// SDL often cannot read a pad's charge on Linux (Bluetooth, or while charging over USB). The kernel lists those pads as power supplies
    /// (ps-controller-battery-*, sony_controller_battery_*, xpad, nintendo switch): their percentage and "Charging" state fill the gaps.
    /// </summary>
    public static void MergeLinuxPadBatteries(List<ControllerBatteryInfo> list, string powerRoot = "/sys/class/power_supply")
    {
        try
        {
            if (!Directory.Exists(powerRoot))
                return;
            var supplies = new List<(string Kind, int? Cap, bool Charging)>();
            foreach (var dir in Directory.GetDirectories(powerRoot).OrderBy(d => d, StringComparer.Ordinal))
            {
                var dn = Path.GetFileName(dir).ToLowerInvariant();
                var kind = dn.Contains("ps-controller") || dn.Contains("sony") || dn.Contains("playstation") ? "ps"
                    : dn.Contains("xpad") || dn.Contains("xone") || dn.Contains("xbox") ? "xbox"
                    : dn.Contains("switch") || dn.Contains("nintendo") ? "nintendo" : null;
                if (kind is null)
                    continue;
                string Read(string f) { var fp = Path.Combine(dir, f); return File.Exists(fp) ? File.ReadAllText(fp).Trim() : string.Empty; }
                int? cap = int.TryParse(Read("capacity"), out var c) ? Math.Clamp(c, 0, 100) : null;
                var st = Read("status");
                supplies.Add((kind, cap, string.Equals(st, "Charging", StringComparison.OrdinalIgnoreCase)));
            }
            if (supplies.Count == 0)
                return;
            var used = new HashSet<int>();
            for (var i = 0; i < list.Count; i++)
            {
                var n = list[i].Name;
                var kind = n.Contains("DualSense", StringComparison.OrdinalIgnoreCase) || n.Contains("DualShock", StringComparison.OrdinalIgnoreCase) || n.Contains("Sony", StringComparison.OrdinalIgnoreCase) || n.Contains("PS", StringComparison.Ordinal) || n.Contains("Wireless Controller", StringComparison.OrdinalIgnoreCase) ? "ps"
                    : n.Contains("Xbox", StringComparison.OrdinalIgnoreCase) || n.Contains("X-Box", StringComparison.OrdinalIgnoreCase) ? "xbox"
                    : n.Contains("Nintendo", StringComparison.OrdinalIgnoreCase) || n.Contains("Switch", StringComparison.OrdinalIgnoreCase) ? "nintendo" : null;
                if (kind is null)
                    continue;
                var at = supplies.FindIndex(x => x.Kind == kind && !used.Contains(supplies.IndexOf(x)));
                if (at < 0)
                    continue;
                used.Add(at);
                var sup = supplies[at];
                list[i] = list[i] with { BatteryPercent = sup.Cap ?? list[i].BatteryPercent, IsCharging = sup.Charging || list[i].IsCharging };
            }
        }
        catch { }
    }

    public IReadOnlyList<ControllerBatteryInfo> GetConnectedControllers()
    {
        var list = new List<ControllerBatteryInfo>();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        lock (_sdlControllers)
        {
            foreach (var ctrl in _sdlControllers)
            {
                var namePtr = _sdlGetName?.Invoke(ctrl) ?? nint.Zero;
                var name = namePtr != nint.Zero ? Marshal.PtrToStringUTF8(namePtr) ?? "Controller" : "Controller";
                int? pct = null;
                bool charging = false;
                if (_sdlGetJoystick is not null && _sdlPowerLevel is not null)
                {
                    var joy = _sdlGetJoystick(ctrl);
                    if (joy != nint.Zero)
                    {
                        var level = _sdlPowerLevel(joy);
                        (pct, charging) = level switch
                        {
                            0 => (10, false),   // EMPTY
                            1 => (25, false),   // LOW
                            2 => (60, false),   // MEDIUM
                            3 => (95, false),   // FULL
                            4 => ((int?)null, true),   // WIRED: cable, level not known (the OS battery entry below fills it in on Linux)
                            _ => ((int?)null, false)
                        };
                    }
                }
                // two pads of the same model: the serial (PlayStation pads report one) keeps them apart, otherwise their order
                var serial = string.Empty;
                if (_sdlGetSerial is not null && _sdlGetJoystick is not null)
                {
                    try
                    {
                        var joy = _sdlGetJoystick(ctrl);
                        var sp = joy != nint.Zero ? _sdlGetSerial(joy) : nint.Zero;
                        serial = sp != nint.Zero ? Marshal.PtrToStringUTF8(sp) ?? string.Empty : string.Empty;
                    }
                    catch { }
                }

                seen[name] = seen.TryGetValue(name, out var n) ? n + 1 : 1;
                list.Add(new ControllerBatteryInfo(name, pct, charging) { Id = string.IsNullOrWhiteSpace(serial) ? $"slot:{name}:{seen[name]}" : "sn:" + serial });
            }
        }

        if (list.Count > 0 && OperatingSystem.IsLinux())
            MergeLinuxPadBatteries(list);

        if (list.Count == 0 && OperatingSystem.IsWindows())
        {
            for (uint i = 0; i < 4; i++)
            {
                try
                {
                    if (XInputGetState(i, out _) == 0)
                    {
                        int? pct = null;
                        bool charging = false;
                        if (XInputGetBatteryInformation(i, 0, out var bat) == 0)
                        {
                            charging = bat.BatteryType == 1; // BATTERY_TYPE_WIRED
                            pct = bat.BatteryLevel switch
                            {
                                0 => 10,
                                1 => 35,
                                2 => 70,
                                3 => 100,
                                _ => null
                            };
                        }
                        list.Add(new ControllerBatteryInfo($"Xbox #{i + 1}", pct, charging));
                    }
                }
                catch { }
            }
        }
        else if (list.Count == 0 && OperatingSystem.IsLinux())
        {
            try
            {
                const string powerRoot = "/sys/class/power_supply";
                if (Directory.Exists(powerRoot))
                {
                    foreach (var dir in Directory.GetDirectories(powerRoot))
                    {
                        var dirName = Path.GetFileName(dir);
                        if (!dirName.Contains("sony", StringComparison.OrdinalIgnoreCase) &&
                            !dirName.Contains("ps-controller", StringComparison.OrdinalIgnoreCase) &&
                            !dirName.Contains("xpad", StringComparison.OrdinalIgnoreCase) &&
                            !dirName.Contains("switch", StringComparison.OrdinalIgnoreCase))
                            continue;

                        var capFile = Path.Combine(dir, "capacity");
                        if (!File.Exists(capFile)) continue;
                        if (int.TryParse(File.ReadAllText(capFile).Trim(), out var cap))
                        {
                            var stFile = Path.Combine(dir, "status");
                            var st = File.Exists(stFile) ? File.ReadAllText(stFile).Trim() : string.Empty;
                            bool charging = string.Equals(st, "Charging", StringComparison.OrdinalIgnoreCase);
                            list.Add(new ControllerBatteryInfo(dirName.Replace('_', ' '), Math.Clamp(cap, 0, 100), charging));
                        }
                    }
                }
            }
            catch { }
        }

        return list;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputBatteryInformation
    {
        public byte BatteryType;
        public byte BatteryLevel;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetBatteryInformation(uint dwUserIndex, byte devType, out XInputBatteryInformation pBatteryInformation);

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint dwUserIndex, out XInputState pState);

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputSetState(uint dwUserIndex, ref XInputVibration pVibration);
}
