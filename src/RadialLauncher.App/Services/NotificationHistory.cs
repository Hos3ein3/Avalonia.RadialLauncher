namespace RadialLauncher.App.Services;

public enum NotificationKind { Info, ControllerConnected, ControllerDisconnected, LowBattery, Store, Warning }

/// <summary>One thing the launcher told the user (a toast); kept so the theme's Notification Center can list it later.</summary>
public sealed record NotificationEntry(Guid Id, string Title, string Message, NotificationKind Kind, DateTime TimeLocal, bool Read);

/// <summary>
/// The list of recent notifications, newest first (the last 100). Every toast is recorded here whatever theme shows it, so a theme's
/// Notification Center is only a view of this list. Thread-safe; <see cref="Changed"/> can come from any thread.
/// </summary>
public static class NotificationHistory
{
    public const int Capacity = 100;

    private static readonly object Gate = new();
    private static readonly List<NotificationEntry> Entries = new();

    public static event Action? Changed;

    public static IReadOnlyList<NotificationEntry> Items
    {
        get { lock (Gate) return Entries.ToList(); }
    }

    public static int UnreadCount
    {
        get { lock (Gate) return Entries.Count(e => !e.Read); }
    }

    public static NotificationEntry Add(string title, string message, NotificationKind kind = NotificationKind.Info, DateTime? timeLocal = null)
    {
        var entry = new NotificationEntry(Guid.NewGuid(), title, message, kind, timeLocal ?? DateTime.Now, false);
        lock (Gate)
        {
            Entries.Insert(0, entry);
            if (Entries.Count > Capacity)
                Entries.RemoveRange(Capacity, Entries.Count - Capacity);
        }

        Changed?.Invoke();
        return entry;
    }

    public static bool Remove(Guid id)
    {
        bool removed;
        lock (Gate)
            removed = Entries.RemoveAll(e => e.Id == id) > 0;
        if (removed)
            Changed?.Invoke();
        return removed;
    }

    public static void Clear()
    {
        bool any;
        lock (Gate)
        {
            any = Entries.Count > 0;
            Entries.Clear();
        }

        if (any)
            Changed?.Invoke();
    }

    public static void MarkAllRead()
    {
        bool any;
        lock (Gate)
        {
            any = Entries.Any(e => !e.Read);
            for (var i = 0; i < Entries.Count; i++)
                Entries[i] = Entries[i] with { Read = true };
        }

        if (any)
            Changed?.Invoke();
    }
}
