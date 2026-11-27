using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

/// <summary>
/// Default no-op gamepad input service. Off by default; provides the abstraction
/// so an SDL2/XInput/GameController backend can be wired in without UI changes.
/// </summary>
public sealed class NullGamepadInputService : IGamepadInputService
{
    public bool IsEnabled { get; private set; }

#pragma warning disable CS0067
    public event Action<double, double>? StickMoved;
    public event Action? ConfirmPressed;
    public event Action? BackPressed;
#pragma warning restore CS0067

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

    public ValueTask DisposeAsync()
    {
        IsEnabled = false;
        return ValueTask.CompletedTask;
    }
}
