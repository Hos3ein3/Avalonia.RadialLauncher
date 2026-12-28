using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

public enum ShortcutEventKind { Pass, Defer, Fire, Flush }

/// <summary>What to do with a button press: let it act normally (Pass), wait (Defer), run a shortcut (Fire) or act now as the normal press it was (Flush).</summary>
public readonly record struct ShortcutEvent(ShortcutEventKind Kind, string Button, ShortcutAction Action = ShortcutAction.None);

/// <summary>
/// Double presses and holds of controller buttons. A button that has a shortcut does not act the moment it goes down: a tap waits a moment for a second
/// press (double press) and a hold waits for its time (long press). If neither comes, the button acts as it always did (a Flush).
/// </summary>
public sealed class ControllerShortcutEngine
{
    private enum Phase { Held, WaitSecond, Consumed, FlushedHeld }

    private sealed class State
    {
        public Phase Phase;
        public DateTime At;
    }

    private readonly Func<DateTime> _now;
    private readonly Dictionary<string, State> _state = new(StringComparer.OrdinalIgnoreCase);
    private List<ControllerShortcut> _map = new();

    public double DoubleMs { get; set; } = 300;
    public double LongMs { get; set; } = 700;

    public ControllerShortcutEngine(Func<DateTime>? now = null) => _now = now ?? (() => DateTime.UtcNow);

    public void Configure(IEnumerable<ControllerShortcut> shortcuts)
    {
        _map = shortcuts.Where(x => x is not null && x.Action != ShortcutAction.None && !string.IsNullOrWhiteSpace(x.Button)).ToList();
        _state.Clear();
    }

    public bool HasPending => _state.Count > 0;
    public bool Handles(string button) => _map.Any(x => string.Equals(x.Button, button, StringComparison.OrdinalIgnoreCase));

    private ControllerShortcut? Find(string button, ShortcutGesture g) =>
        _map.FirstOrDefault(x => x.Gesture == g && string.Equals(x.Button, button, StringComparison.OrdinalIgnoreCase));

    public List<ShortcutEvent> Press(string button)
    {
        var events = Tick();                                           // old waits that ran out act first, in order
        var dbl = Find(button, ShortcutGesture.DoublePress);
        var lng = Find(button, ShortcutGesture.LongPress);
        if (dbl is null && lng is null)
        {
            events.Add(new ShortcutEvent(ShortcutEventKind.Pass, button));
            return events;
        }

        if (dbl is not null && _state.TryGetValue(button, out var st) && st.Phase == Phase.WaitSecond && (_now() - st.At).TotalMilliseconds <= DoubleMs)
        {
            st.Phase = Phase.Consumed;                                 // the second press: the shortcut
            events.Add(new ShortcutEvent(ShortcutEventKind.Fire, button, dbl.Action));
            return events;
        }

        _state[button] = new State { Phase = Phase.Held, At = _now() };
        events.Add(new ShortcutEvent(ShortcutEventKind.Defer, button));
        return events;
    }

    public List<ShortcutEvent> Release(string button)
    {
        var events = new List<ShortcutEvent>();
        if (!_state.TryGetValue(button, out var st))
            return events;
        switch (st.Phase)
        {
            case Phase.Held when Find(button, ShortcutGesture.DoublePress) is not null:
                st.Phase = Phase.WaitSecond;                           // a tap: wait to see whether a second one follows
                st.At = _now();
                break;
            case Phase.Held:                                           // only a hold is bound and this was a tap: the normal press
                _state.Remove(button);
                events.Add(new ShortcutEvent(ShortcutEventKind.Flush, button));
                break;
            case Phase.Consumed or Phase.FlushedHeld:
                _state.Remove(button);
                break;
        }

        return events;
    }

    /// <summary>Called every few milliseconds: a hold that reached its time fires, a tap whose second press never came acts as a normal press.</summary>
    public List<ShortcutEvent> Tick()
    {
        var events = new List<ShortcutEvent>();
        var now = _now();
        foreach (var (button, st) in _state.ToList())
        {
            var ms = (now - st.At).TotalMilliseconds;
            if (st.Phase == Phase.Held)
            {
                if (Find(button, ShortcutGesture.LongPress) is { } lng && ms >= LongMs)
                {
                    st.Phase = Phase.Consumed;
                    events.Add(new ShortcutEvent(ShortcutEventKind.Fire, button, lng.Action));
                }
                else if (Find(button, ShortcutGesture.LongPress) is null && ms >= LongMs * 1.5)
                {
                    st.Phase = Phase.FlushedHeld;                      // held for long with only a double press bound: it is just a normal press
                    events.Add(new ShortcutEvent(ShortcutEventKind.Flush, button));
                }
            }
            else if (st.Phase == Phase.WaitSecond && ms > DoubleMs)
            {
                _state.Remove(button);
                events.Add(new ShortcutEvent(ShortcutEventKind.Flush, button));
            }
        }

        return events;
    }

    /// <summary>Forget everything that waits (another button completed a chord with it, a keyboard opened ...).</summary>
    public void Cancel(string? button = null)
    {
        if (button is null) _state.Clear(); else _state.Remove(button);
    }
}
