using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.Services;

/// <summary>What changed about the controllers since the last look.</summary>
public sealed record ControllerStatusEvent(NotificationKind Kind, string Title, string Message);

/// <summary>
/// Compares each look at the connected controllers with the one before and says what happened: a controller connected, disconnected, or its
/// battery got low (20 % or less, not charging; said once, again only after it was charged past 30 %). The first look only learns what is
/// already connected, so starting the launcher with a controller plugged in does not announce it.
/// </summary>
public sealed class ControllerStatusTracker
{
    public const int LowPercent = 20;
    public const int RecoveredPercent = 30;

    private sealed record Known(string Name, bool Warned);

    private readonly Dictionary<string, Known> _known = new(StringComparer.Ordinal);
    private bool _primed;

    private static string KeyOf(ControllerBatteryInfo pad) => string.IsNullOrWhiteSpace(pad.Id) ? pad.Name : pad.Id;

    public IReadOnlyList<ControllerStatusEvent> Update(IReadOnlyList<ControllerBatteryInfo> pads)
    {
        var events = new List<ControllerStatusEvent>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var pad in pads)
        {
            var key = KeyOf(pad);
            if (!seen.Add(key))
                continue;                                    // two entries for one controller

            var wasKnown = _known.TryGetValue(key, out var before);
            var warned = wasKnown && before!.Warned;

            if (_primed && !wasKnown)
                events.Add(new ControllerStatusEvent(NotificationKind.ControllerConnected, "Controller connected",
                    pad.BatteryPercent is { } p ? $"{pad.Name} · {p}%" : pad.Name));

            if (pad.BatteryPercent is { } percent)
            {
                if (pad.IsCharging || percent >= RecoveredPercent)
                    warned = false;
                else if (percent <= LowPercent && !warned)
                {
                    warned = true;
                    events.Add(new ControllerStatusEvent(NotificationKind.LowBattery, "Low battery",
                        $"{pad.Name} has {percent}% left. Connect a charging cable."));
                }
            }

            _known[key] = new Known(pad.Name, warned);
        }

        foreach (var key in _known.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            if (_primed)
                events.Add(new ControllerStatusEvent(NotificationKind.ControllerDisconnected, "Controller disconnected", _known[key].Name));
            _known.Remove(key);
        }

        _primed = true;
        return events;
    }
}
