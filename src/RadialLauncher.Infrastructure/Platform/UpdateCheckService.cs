using System.Reflection;
using System.Text.Json;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class UpdateCheckService : IUpdateCheckService
{
    private readonly HttpClient _http;

    public UpdateCheckService(IHttpClientFactory? factory = null) =>
        _http = RadialLauncher.Infrastructure.Http.HttpFactory.Create(factory, TimeSpan.FromSeconds(6), "RadialLauncher/1.0");

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(string? feedUrl, CancellationToken cancellationToken = default)
    {
        var current = GetCurrentVersion();
        if (string.IsNullOrWhiteSpace(feedUrl))
            return new UpdateCheckResult(false, current, null, null, "Update URL is empty.");

        try
        {
            using var resp = await _http.GetAsync(feedUrl.Trim(), cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return new UpdateCheckResult(false, current, null, null, resp.StatusCode == System.Net.HttpStatusCode.NotFound
                    ? "No release is published on GitHub yet (or the repository is private)."
                    : $"HTTP {(int)resp.StatusCode}");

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
            var notes = root.TryGetProperty("body", out var b) ? b.GetString() : null;
            string? download = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                var list = assets.EnumerateArray()
                    .Select(a => (Name: a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                                  Url: a.TryGetProperty("browser_download_url", out var d) ? d.GetString() : null))
                    .Where(a => a.Url is not null && a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                download = PickAsset(list)?.Url;
            }

            return new UpdateCheckResult(newer, current, cleanLatest, htmlUrl, null, download, notes);
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, current, null, null, ex.Message);
        }
    }

    /// <summary>Chooses the .zip for this OS (name contains win / linux / osx|mac), falling back to the only zip.</summary>
    public static (string Name, string? Url)? PickAsset(IReadOnlyList<(string Name, string? Url)> zips)
    {
        if (zips.Count == 0)
            return null;
        string[] keys = OperatingSystem.IsWindows() ? new[] { "win" }
            : OperatingSystem.IsMacOS() ? new[] { "osx", "mac", "darwin" }
            : new[] { "linux" };
        var arch = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        var forOs = zips.Where(z => keys.Any(k => z.Name.Contains(k, StringComparison.OrdinalIgnoreCase))).ToList();
        if (forOs.Count == 0)
            return zips.Count == 1 ? zips[0] : null;
        var token = arch.Contains("arm") ? "arm" : "x64";
        return forOs.FirstOrDefault(z => z.Name.Contains(token, StringComparison.OrdinalIgnoreCase)) is { Url: not null } m ? m : forOs[0];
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
