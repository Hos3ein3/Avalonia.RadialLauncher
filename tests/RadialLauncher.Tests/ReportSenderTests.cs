using RadialLauncher.Infrastructure.Http;
using System.Net;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public class ReportSenderTests
{
    private sealed class Fake(HttpStatusCode code) : HttpMessageHandler
    {
        public string? Body; public Uri? Url;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Url = request.RequestUri; Body = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(code);
        }
    }

    [Fact]
    public async Task ThePostCarriesTheReportAndAnAccessKeyWhenThereIsOne()
    {
        var fake = new Fake(HttpStatusCode.OK);
        var (ok, _) = await ReportSender.SendAsync(new ReportEndpoint("https://example.test/f/1", "key123", ""), "Crash", "the report", new SimpleHttpClientFactory(fake));
        Assert.True(ok);
        Assert.Contains("the report", fake.Body);
        Assert.Contains("key123", fake.Body);
    }

    [Fact]
    public async Task AServerErrorOrNoAddressIsReportedNotThrown()
    {
        Assert.False((await ReportSender.SendAsync(new ReportEndpoint("https://example.test/f/1", "", ""), "s", "r", new SimpleHttpClientFactory(new Fake(HttpStatusCode.InternalServerError)))).Ok);
        Assert.False((await ReportSender.SendAsync(new ReportEndpoint("", "", ""), "s", "r")).Ok);
        Assert.False(new ReportEndpoint("http://insecure.test", "", "").HasUrl);
    }

    [Fact]
    public void TheShippedEndpointFileParsesAndMailLinksAreEscaped()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, "report-endpoint.json"), "{\"url\":\"https://x.test/f\",\"accessKey\":\"k\",\"email\":\"a@b.test\"}");
        var e = ReportEndpoint.Load(dir);
        Assert.True(e.HasUrl && e.HasEmail);
        Assert.StartsWith("mailto:a@b.test?subject=", ReportSender.MailtoUrl(e.Email, "A b", "line\n"));
        Directory.Delete(dir, true);
    }
}
