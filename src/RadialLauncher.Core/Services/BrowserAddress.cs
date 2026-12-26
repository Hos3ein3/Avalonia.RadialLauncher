using System.Text.Json;
using System.Text.RegularExpressions;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

/// <summary>What was typed in the address bar: an address, a host name or a search.</summary>
public static class BrowserAddress
{
    private static readonly Regex Host = new(@"^(localhost|(\d{1,3}\.){3}\d{1,3}|([a-z0-9-]+\.)+[a-z]{2,})(:\d+)?([/?#].*)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>"youtube.com" → https://youtube.com, "cats and dogs" → a search, "https://x.test" stays.</summary>
    public static string Normalize(string? input, string searchUrl)
    {
        var text = (input ?? string.Empty).Trim();
        if (text.Length == 0)
            return "about:blank";
        if (text.StartsWith("about:", StringComparison.OrdinalIgnoreCase) || text.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            return text;
        if (Uri.TryCreate(text, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https" && !text.Contains(' '))
            return absolute.AbsoluteUri;
        if (!text.Contains(' ') && Host.IsMatch(text))
            return "https://" + text;
        return string.Format(searchUrl.Contains("{0}") ? searchUrl : "https://duckduckgo.com/?q={0}", Uri.EscapeDataString(text));
    }

    /// <summary>True for web addresses a browser should open (http / https); steam://, heroic:// ... belong to their launchers.</summary>
    public static bool IsWebAddress(string? url) =>
        Uri.TryCreate((url ?? string.Empty).Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https";

    public static string DisplayHost(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && !string.IsNullOrEmpty(u.Host) ? u.Host.StartsWith("www.") ? u.Host[4..] : u.Host : (url ?? string.Empty);
}

public sealed record HistoryEntry(string Title, string Url, DateTime VisitedUtc);

/// <summary>The pages visited in the built-in browser (kept in the app data folder; private windows do not record).</summary>
public sealed class BrowserHistory
{
    /// <summary>The history of the running app (the browser window writes it, the Browser category reads it).</summary>
    public static BrowserHistory Shared { get; } = new();

    private readonly List<HistoryEntry> _items = new();
    private readonly object _gate = new();
    public int Capacity { get; init; } = 500;

    public IReadOnlyList<HistoryEntry> Recent(int count = 30)
    {
        lock (_gate)
            return _items.AsEnumerable().Reverse().Take(count).ToList();
    }

    public IReadOnlyList<HistoryEntry> Search(string text, int count = 30)
    {
        lock (_gate)
            return _items.AsEnumerable().Reverse().Where(i => i.Url.Contains(text, StringComparison.OrdinalIgnoreCase) || i.Title.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(count).ToList();
    }

    public int Count { get { lock (_gate) return _items.Count; } }

    public void Add(string title, string url, DateTime? at = null)
    {
        if (!BrowserAddress.IsWebAddress(url))
            return;
        lock (_gate)
        {
            if (_items.Count > 0 && _items[^1].Url == url)
                _items[^1] = _items[^1] with { Title = string.IsNullOrWhiteSpace(title) ? _items[^1].Title : title };
            else
                _items.Add(new HistoryEntry(string.IsNullOrWhiteSpace(title) ? BrowserAddress.DisplayHost(url) : title, url, at ?? DateTime.UtcNow));
            if (_items.Count > Capacity)
                _items.RemoveRange(0, _items.Count - Capacity);
        }
    }

    public void Clear()
    {
        lock (_gate)
            _items.Clear();
    }

    public void Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return;
            var data = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(path));
            if (data is null)
                return;
            lock (_gate)
            {
                _items.Clear();
                _items.AddRange(data.TakeLast(Capacity));
            }
        }
        catch { }
    }

    public void Save(string path)
    {
        try
        {
            List<HistoryEntry> copy;
            lock (_gate)
                copy = _items.ToList();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(copy));
        }
        catch { }
    }
}
