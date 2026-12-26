using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadialLauncher.Infrastructure.Platform;

/// <summary>Where error reports go when the person has no GitHub account. Read from Assets/report-endpoint.json (see docs/ERROR-REPORTS.md).</summary>
public sealed record ReportEndpoint(string Url, string AccessKey, string Email)
{
    public bool HasUrl => Uri.TryCreate(Url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps;
    public bool HasEmail => !string.IsNullOrWhiteSpace(Email) && Email.Contains('@');

    public static ReportEndpoint Load(string? baseDirectory = null)
    {
        foreach (var path in new[]
                 {
                     Path.Combine(baseDirectory ?? AppContext.BaseDirectory, "report-endpoint.json"),
                     Path.Combine(baseDirectory ?? AppContext.BaseDirectory, "Assets", "report-endpoint.json")
                 })
        {
            try
            {
                if (!File.Exists(path))
                    continue;
                var node = JsonNode.Parse(File.ReadAllText(path));
                return new ReportEndpoint(node?["url"]?.GetValue<string>() ?? string.Empty,
                    node?["accessKey"]?.GetValue<string>() ?? string.Empty,
                    node?["email"]?.GetValue<string>() ?? string.Empty);
            }
            catch { }
        }

        return new ReportEndpoint(string.Empty, string.Empty, string.Empty);
    }
}

/// <summary>Posts a report straight to the developer's form / webhook: no account, no browser, nothing else sent.</summary>
public static class ReportSender
{
    public const int MaxChars = 60_000;

    public static async Task<(bool Ok, string Message)> SendAsync(ReportEndpoint endpoint, string subject, string report, HttpMessageHandler? handler = null, CancellationToken ct = default)
    {
        if (!endpoint.HasUrl)
            return (false, "No report address is set up in this build.");
        try
        {
            using var http = handler is null ? new HttpClient() : new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(15);
            if (report.Length > MaxChars)
                report = report[..MaxChars] + "\n…(shortened)";
            // field names that Formspree, Web3Forms, Getform and most form relays understand
            var body = new Dictionary<string, string>
            {
                ["subject"] = subject,
                ["message"] = report,
                ["name"] = "RadialLauncher report",
                ["from_name"] = "RadialLauncher",
                ["_subject"] = subject
            };
            if (!string.IsNullOrWhiteSpace(endpoint.AccessKey))
                body["access_key"] = endpoint.AccessKey;
            using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.Url) { Content = JsonContent.Create(body) };
            request.Headers.Accept.ParseAdd("application/json");
            using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
            return response.IsSuccessStatusCode
                ? (true, "Sent. Thank you, the developer received your report.")
                : (false, $"The report could not be sent (the server answered {(int)response.StatusCode}).");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
        {
            return (false, "The report could not be sent (no internet connection?).");
        }
    }

    /// <summary>A mail link with the start of the report (long text does not fit in a link, so the full report is also copied).</summary>
    public static string MailtoUrl(string email, string subject, string report)
    {
        var shortBody = report.Length > 1500 ? report[..1500] + "\n…(the full report is on your clipboard: paste it here)" : report;
        return $"mailto:{email}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(shortBody)}";
    }
}
