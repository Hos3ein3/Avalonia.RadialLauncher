namespace RadialLauncher.App.Services;

/// <summary>What the Store is loading right now (logos, prices, covers, game information ...), shown as a small loading indicator on the menus.</summary>
public static class StoreActivity
{
    private static int _depth;
    private static string _message = string.Empty;

    public static bool Busy => Volatile.Read(ref _depth) > 0;
    public static string Message => _message;
    public static event Action? Changed;

    /// <summary>Starts (or updates) a loading step. Every Begin needs a matching <see cref="End"/>.</summary>
    public static void Begin(string message)
    {
        Interlocked.Increment(ref _depth);
        _message = message;
        Changed?.Invoke();
    }

    public static void Report(string message)
    {
        _message = message;
        Changed?.Invoke();
    }

    public static void End()
    {
        if (Interlocked.Decrement(ref _depth) <= 0)
        {
            Interlocked.Exchange(ref _depth, 0);
            _message = string.Empty;
        }

        Changed?.Invoke();
    }
}
