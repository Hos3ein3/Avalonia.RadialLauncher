namespace RadialLauncher.App.Services;

/// <summary>Lets any input (keyboard handled by the window, controller handled by the coordinator) skip the running startup splash.</summary>
public static class SplashSkipHub
{
    private static readonly List<Action> Active = new();

    public static bool IsActive { get { lock (Active) return Active.Count > 0; } }

    public static IDisposable Register(Action skip)
    {
        lock (Active) Active.Add(skip);
        return new Token(skip);
    }

    public static void SkipAll()
    {
        Action[] copy;
        lock (Active) copy = Active.ToArray();
        foreach (var skip in copy)
            skip();
    }

    private sealed class Token(Action skip) : IDisposable
    {
        public void Dispose() { lock (Active) Active.Remove(skip); }
    }
}
