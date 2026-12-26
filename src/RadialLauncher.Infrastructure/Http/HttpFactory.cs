namespace RadialLauncher.Infrastructure.Http;

/// <summary>
/// Every HTTP request of the app gets its client from an <see cref="IHttpClientFactory"/>: the one registered at start-up
/// (<c>services.AddHttpClient()</c>), or this simple one before it exists and in tests (which hand it a fake handler).
/// </summary>
public static class HttpFactory
{
    public const string ClientName = "radial";

    /// <summary>The app's factory; Program sets it to the dependency-injection one when the app starts.</summary>
    public static IHttpClientFactory Current { get; set; } = new SimpleHttpClientFactory();

    public static HttpClient Create(IHttpClientFactory? factory = null, TimeSpan? timeout = null, string userAgent = "RadialLauncher")
    {
        var client = (factory ?? Current).CreateClient(ClientName);
        if (timeout is { } t)
            client.Timeout = t;
        if (!string.IsNullOrWhiteSpace(userAgent) && client.DefaultRequestHeaders.UserAgent.Count == 0)
            client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
        return client;
    }
}

/// <summary>A minimal <see cref="IHttpClientFactory"/>: clients share one pooled handler (or the fake handler a test passes).</summary>
public sealed class SimpleHttpClientFactory : IHttpClientFactory
{
    private static readonly HttpMessageHandler Shared = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
    private readonly HttpMessageHandler _handler;

    public SimpleHttpClientFactory(HttpMessageHandler? handler = null) => _handler = handler ?? Shared;

    public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
}
