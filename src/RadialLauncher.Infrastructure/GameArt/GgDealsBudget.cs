namespace RadialLauncher.Infrastructure.GameArt;

/// <summary>
/// The gg.deals API allows 100 records a minute and 1000 an hour, every requested id counting as one record, and a request that asks for more than is
/// left is refused with a 429 and returns nothing. This keeps count so that a refresh asks for what is allowed, waits for the next minute when it has to,
/// and never throws away a whole batch of prices.
/// </summary>
public sealed class GgDealsBudget
{
    public static GgDealsBudget Shared { get; } = new();

    public int PerMinute { get; init; } = 100;
    public int PerHour { get; init; } = 1000;
    public Func<DateTime> Now { get; init; } = () => DateTime.UtcNow;
    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = (t, c) => Task.Delay(t, c);

    private readonly object _lock = new();
    private readonly List<(DateTime At, int Count)> _used = new();

    private int Used(TimeSpan window)
    {
        var from = Now() - window;
        _used.RemoveAll(u => u.At < Now() - TimeSpan.FromHours(1));
        return _used.Where(u => u.At >= from).Sum(u => u.Count);
    }

    /// <summary>How many records can be asked for right now.</summary>
    public int Available
    {
        get
        {
            lock (_lock)
                return Math.Max(0, Math.Min(PerMinute - Used(TimeSpan.FromMinutes(1)), PerHour - Used(TimeSpan.FromHours(1))));
        }
    }

    /// <summary>Takes up to <paramref name="wanted"/> records from the budget, waiting for the next minute when too little is left; 0 when the hour is used up.</summary>
    public async Task<int> ReserveAsync(int wanted, CancellationToken ct = default, IProgress<string>? progress = null)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            TimeSpan wait;
            lock (_lock)
            {
                var hourLeft = PerHour - Used(TimeSpan.FromHours(1));
                if (hourLeft <= 0)
                    return 0;
                var minuteLeft = PerMinute - Used(TimeSpan.FromMinutes(1));
                var n = Math.Min(wanted, Math.Min(hourLeft, minuteLeft));
                if (n >= Math.Min(wanted, 20))
                {
                    _used.Add((Now(), n));
                    return n;
                }

                var oldest = _used.Where(u => u.At >= Now() - TimeSpan.FromMinutes(1)).Select(u => u.At).DefaultIfEmpty(Now()).Min();
                wait = oldest + TimeSpan.FromSeconds(61) - Now();
            }

            progress?.Report("gg.deals allows 100 games a minute - waiting for the next minute…");
            await Delay(wait > TimeSpan.Zero ? wait : TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
        }

        return 0;
    }

    /// <summary>Takes records only when they are free this very moment (no waiting); false when they are not.</summary>
    public bool TryReserve(int count)
    {
        lock (_lock)
        {
            if (Math.Min(PerMinute - Used(TimeSpan.FromMinutes(1)), PerHour - Used(TimeSpan.FromHours(1))) < count)
                return false;
            _used.Add((Now(), count));
            return true;
        }
    }

    /// <summary>gg.deals said "too many": the minute is full, whatever our own count was.</summary>
    public void MinuteIsFull()
    {
        lock (_lock)
            _used.Add((Now(), PerMinute));
    }
}
