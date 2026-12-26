using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

/// <summary>
/// Default no-op gamepad input service. Off by default; provides the abstraction
/// so an SDL2/XInput/GameController backend can be wired in without UI changes.
/// </summary>
public sealed class NullGamepadInputService : IGamepadInputService
{
    public bool IsEnabled { get; private set; }
    public int PollIntervalMs { get; set; } = 33;
    public bool HasConnectedController => false;

#pragma warning disable CS0067
    public event Action<double, double>? StickMoved;
    public event Action<double, double>? RightStickMoved;
    public event Action? ConfirmPressed;
    public event Action? BackPressed;
    public event Action<string>? ButtonPressed;
    public event Action<double, double>? TouchpadMoved;
    public event Action<int>? TouchpadTapped;
    public event Action<string>? ButtonReleased;
    public event Action<RadialLauncher.Core.Models.GamepadSnapshot>? SnapshotUpdated;
#pragma warning restore CS0067
    public string ActiveBackendName => "None";

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        IsEnabled = true;
        return Task.CompletedTask;
    }

    public Task StopAsync()
    {
        IsEnabled = false;
        return Task.CompletedTask;
    }

    public void Rumble(float strength = 0.4f, int durationMs = 45)
    {
    }

    public void SetLightbarColor(byte r, byte g, byte b)
    {
    }

    public IReadOnlyList<ControllerBatteryInfo> GetConnectedControllers() => Array.Empty<ControllerBatteryInfo>();

    public ValueTask DisposeAsync()
    {
        IsEnabled = false;
        return ValueTask.CompletedTask;
    }
}
