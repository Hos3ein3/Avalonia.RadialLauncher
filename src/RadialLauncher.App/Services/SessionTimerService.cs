using Avalonia.Threading;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

public sealed class SessionTimerService : ISessionTimerService, IDisposable
{
    private readonly System.Timers.Timer _timer;
    private readonly ISoundFeedbackService _sound;
    private readonly object _gate = new();

    public bool IsRunning { get; private set; }
    public TimeSpan Remaining { get; private set; }
    public string Label { get; private set; } = "Timer";
    public string FormattedRemaining => Remaining.TotalHours >= 1
        ? Remaining.ToString(@"hh\:mm\:ss")
        : Remaining.ToString(@"mm\:ss");

    public event Action? TimerChanged;
    public event Action<string>? TimerCompleted;

    public SessionTimerService(ISoundFeedbackService sound)
    {
        _sound = sound;
        _timer = new System.Timers.Timer(1000) { AutoReset = true };
        _timer.Elapsed += OnElapsed;
    }

    public void Start(TimeSpan duration, string label = "Timer")
    {
        if (duration <= TimeSpan.Zero)
            return;

        lock (_gate)
        {
            Remaining = duration;
            Label = label;
            IsRunning = true;
            _timer.Start();
        }
        NotifyChangedOnUi();
    }

    public void AddTime(TimeSpan delta)
    {
        lock (_gate)
        {
            if (!IsRunning)
            {
                Remaining = delta;
                Label = "Timer";
                IsRunning = true;
                _timer.Start();
            }
            else
            {
                Remaining += delta;
                if (Remaining <= TimeSpan.Zero)
                {
                    _timer.Stop();
                    IsRunning = false;
                    Remaining = TimeSpan.Zero;
                }
            }
        }
        NotifyChangedOnUi();
    }

    public void Stop()
    {
        lock (_gate)
        {
            _timer.Stop();
            IsRunning = false;
            Remaining = TimeSpan.Zero;
        }
        NotifyChangedOnUi();
    }

    public MenuNode CreateTimerCategory()
    {
        return new MenuNode
        {
            Id = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0005"),
            Name = IsRunning ? $"Timer ({FormattedRemaining})" : "Timer",
            IconPath = "builtin:timer",
            Type = MenuNodeType.Category,
            IsEnabled = true,
            Children =
            {
                MakeTimerItem("eeeeeeee-ffff-0000-1111-000000000021", "Start 25m Focus", "builtin:play", "start:25"),
                MakeTimerItem("eeeeeeee-ffff-0000-1111-000000000022", "5m Break", "builtin:coffee", "start:5"),
                MakeTimerItem("eeeeeeee-ffff-0000-1111-000000000023", "Custom Time...", "builtin:clock", "custom"),
                MakeTimerItem("eeeeeeee-ffff-0000-1111-000000000024", "+5 Minutes", "builtin:alarm", "add:5"),
                MakeTimerItem("eeeeeeee-ffff-0000-1111-000000000025", "Stop Timer", "builtin:stop", "stop")
            }
        };
    }

    private void OnElapsed(object? sender, System.Timers.ElapsedEventArgs e)
    {
        string? completedLabel = null;
        lock (_gate)
        {
            if (!IsRunning)
                return;

            Remaining -= TimeSpan.FromSeconds(1);
            if (Remaining <= TimeSpan.Zero)
            {
                completedLabel = Label;
                _timer.Stop();
                IsRunning = false;
                Remaining = TimeSpan.Zero;
            }
        }

        if (completedLabel is not null)
        {
            _sound.PlayAlarm();
            Dispatcher.UIThread.Post(() =>
            {
                TimerChanged?.Invoke();
                TimerCompleted?.Invoke(completedLabel);
            });
            return;
        }

        NotifyChangedOnUi();
    }

    private void NotifyChangedOnUi() =>
        Dispatcher.UIThread.Post(() => TimerChanged?.Invoke());

    public void Dispose() => _timer.Dispose();

    private static MenuNode MakeTimerItem(string guid, string name, string icon, string command) => new()
    {
        Id = Guid.Parse(guid),
        Name = name,
        IconPath = icon,
        Type = MenuNodeType.App,
        IsEnabled = true,
        AppDetails = new AppItemDetails
        {
            LaunchType = LaunchType.TimerAction,
            Command = command
        }
    };
}
