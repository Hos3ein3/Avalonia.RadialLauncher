using System.Reflection;
using System.Text.Json;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class UpdateCheckService : IUpdateCheckService
{
    private readonly HttpClient _http;

    public UpdateCheckService()
    {
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("RadialLauncher/1.0");
    }

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(string? feedUrl, CancellationToken cancellationToken = default)
    {
        var current = GetCurrentVersion();
        if (string.IsNullOrWhiteSpace(feedUrl))
            return new UpdateCheckResult(false, current, null, null, "Update URL is empty.");

        try
        {
            using var resp = await _http.GetAsync(feedUrl.Trim(), cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return new UpdateCheckResult(false, current, null, null, $"HTTP {(int)resp.StatusCode}");

            var json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() :
                      root.TryGetProperty("version", out var v) ? v.GetString() : null;
            var htmlUrl = root.TryGetProperty("html_url", out var u) ? u.GetString() : feedUrl;

            if (string.IsNullOrWhiteSpace(tag))
                return new UpdateCheckResult(false, current, null, htmlUrl);

            var cleanLatest = tag.Trim().TrimStart('v', 'V');
            bool newer = CompareVersions(cleanLatest, current) > 0;
            return new UpdateCheckResult(newer, current, cleanLatest, htmlUrl);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, current, null, null, ex.Message);
        }
    }

    public static string GetCurrentVersion()
    {
        var ver = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0);
        return $"{ver.Major}.{ver.Minor}.{Math.Max(0, ver.Build)}";
    }

    public static int CompareVersions(string latest, string current)
    {
        if (Version.TryParse(latest, out var vLatest) && Version.TryParse(current, out var vCurrent))
            return vLatest.CompareTo(vCurrent);

        return string.Compare(latest, current, StringComparison.OrdinalIgnoreCase);
    }
}
