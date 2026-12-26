using System.Text.RegularExpressions;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Http;

namespace RadialLauncher.Infrastructure.GameArt;

/// <summary>Fetches the icon of each Store site from the site itself (its apple-touch-icon / PNG favicon), so the Store shows real logos.</summary>
public sealed class SiteIconService
{
    private static readonly Regex LinkTag = new(@"<link\b[^>]*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Attr = new(@"(\w[\w-]*)\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.Compiled);
    private readonly IHttpClientFactory? _factory;

    public SiteIconService(IHttpClientFactory? factory = null) => _factory = factory;

    /// <summary>Candidate icon addresses of a page, best first: apple-touch-icons (largest), then PNG icons; .ico / .svg cannot be shown.</summary>
    public static List<string> IconLinks(string html, Uri page)
    {
        var found = new List<(int Score, string Url)>();
        foreach (Match tag in LinkTag.Matches(html))
        {
            var attrs = Attr.Matches(tag.Value).ToDictionary(m => m.Groups[1].Value.ToLowerInvariant(), m => m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value);
            if (!attrs.TryGetValue("rel", out var rel) || !attrs.TryGetValue("href", out var href) || string.IsNullOrWhiteSpace(href))
                continue;
            rel = rel.ToLowerInvariant();
            if (!rel.Contains("icon"))
                continue;
            if (!Uri.TryCreate(page, href, out var abs) || abs.Scheme is not ("http" or "https"))
                continue;
            var path = abs.AbsolutePath.ToLowerInvariant();
            if (path.EndsWith(".ico") || path.EndsWith(".svg"))
                continue;
            var size = attrs.TryGetValue("sizes", out var sizes) && int.TryParse(sizes.Split('x')[0], out var px) ? px : 0;
            found.Add(((rel.Contains("apple-touch-icon") ? 1000 : 0) + size, abs.AbsoluteUri));
        }

        var list = found.OrderByDescending(f => f.Score).Select(f => f.Url).Distinct().ToList();
        foreach (var guess in new[] { "/apple-touch-icon.png", "/apple-touch-icon-precomposed.png", "/favicon.png" })
            list.Add(new Uri(page, guess).AbsoluteUri);
        return list;
    }

    private static bool IsImage(byte[] b) =>
        b.Length > 64 && ((b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) || (b[0] == 0xFF && b[1] == 0xD8) || (b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46));

    /// <summary>Saves the icons that are missing into <see cref="StoreSites.IconFolder"/>; returns how many were fetched.</summary>
    public async Task<int> FetchMissingAsync(IEnumerable<StoreSite> sites, int max = 60, CancellationToken ct = default)
    {
        var folder = StoreSites.IconFolder;
        if (string.IsNullOrWhiteSpace(folder))
            return 0;
        Directory.CreateDirectory(folder);
        var saved = 0;
        using var http = HttpFactory.Create(_factory, TimeSpan.FromSeconds(8), "Mozilla/5.0 RadialLauncher");
        foreach (var site in sites.Where(s => StoreSites.IconPath(s) is null).Take(max))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var page = new Uri(site.Url);
                var html = string.Empty;
                try
                {
                    using var res = await http.GetAsync(page, ct).ConfigureAwait(false);
                    if (res.IsSuccessStatusCode)
                    {
                        var text = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                        html = text.Length > 300_000 ? text[..300_000] : text;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }

                foreach (var url in IconLinks(html, page).Take(6))
                {
                    try
                    {
                        var bytes = await http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
                        if (!IsImage(bytes))
                            continue;
                        await File.WriteAllBytesAsync(Path.Combine(folder, StoreSites.Domain(site) + ".png"), bytes, ct).ConfigureAwait(false);
                        saved++;
                        break;
                    }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        return saved;
    }
}
