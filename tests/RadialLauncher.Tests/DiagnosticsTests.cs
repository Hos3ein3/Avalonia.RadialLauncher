using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Logging;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public class DiagnosticsTests
{
    private static string Temp()
    {
        var d = Path.Combine(Path.GetTempPath(), "rl-logs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }

    private static void Make(string dir, string name, int ageDays, int bytes = 10)
    {
        var p = Path.Combine(dir, name);
        File.WriteAllBytes(p, new byte[bytes]);
        File.SetLastWriteTime(p, DateTime.Now.AddDays(-ageDays));
    }

    [Fact]
    public void OldLogsAreDeletedAfterTenDaysAndRecentOnesStay()
    {
        var d = Temp();
        try
        {
            Make(d, "radiallauncher-old.log", 11);
            Make(d, "radiallauncher-new.log", 2);
            Make(d, "app.log", 0);
            Make(d, ".last_crash", 30);                    // marker file is not a log: untouched
            Assert.Equal(1, LogRetention.Prune(d));
            Assert.False(File.Exists(Path.Combine(d, "radiallauncher-old.log")));
            Assert.True(File.Exists(Path.Combine(d, "radiallauncher-new.log")));
            Assert.True(File.Exists(Path.Combine(d, ".last_crash")));
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void OnlyTheNewestCrashReportsAndASizeCapAreKept()
    {
        var d = Temp();
        try
        {
            for (var i = 0; i < 14; i++) Make(d, $"crash-{i:00}.log", 0 + (i / 20), 10);
            for (var i = 0; i < 14; i++) File.SetLastWriteTime(Path.Combine(d, $"crash-{i:00}.log"), DateTime.Now.AddMinutes(-i));
            LogRetention.Prune(d);
            Assert.Equal(LogRetention.MaxCrashReports, Directory.GetFiles(d, "crash-*.log").Length);

            Make(d, "a.log", 3, 600); Make(d, "b.log", 2, 600); Make(d, "c.log", 1, 600);
            LogRetention.Prune(d, maxBytes: 1000);
            Assert.True(Directory.GetFiles(d).Sum(f => new FileInfo(f).Length) <= 1000 + 600);   // oldest go first, newest is always kept
            Assert.False(File.Exists(Path.Combine(d, "a.log")));
        }
        finally { Directory.Delete(d, true); }
    }

    [Fact]
    public void TheDeveloperReportIsRedactedAndTheIssueLinkStaysShort()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var ex = new InvalidOperationException($"boom at {Path.Combine(home, "secret", "file.txt")}");
        var report = CrashReportBuilder.Build("UI thread", ex, new string('x', 20000), "I pressed play");
        Assert.DoesNotContain(home, report);
        Assert.Contains("I pressed play", report);
        var url = CrashReportBuilder.IssueUrl(CrashReportBuilder.Title("UI thread", ex), report);
        Assert.StartsWith(CrashReportBuilder.IssuesUrl, url);
        Assert.True(url.Length < 8000, "GitHub rejects very long links");
    }

    [AvaloniaFact]
    public void TheErrorScreenStartsOnSendAndTheControllerCanCloseIt()
    {
        var log = new CrashLogService();
        ErrorReportWindow.ShowManual(log, new AppSettings(), null);
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
        Assert.True(ErrorReportWindow.IsOpen);
        var top = DialogOverlay.Top!;
        var focused = top.FocusManager?.GetFocusedElement() as Button;
        Assert.Equal("Send to developer", focused?.Content);
        DialogOverlay.HandleButton("FaceRight");           // B closes
        Dispatcher.UIThread.RunJobs();
        Assert.False(ErrorReportWindow.IsOpen);
    }

    [AvaloniaFact]
    public void TheDeveloperTestOpensTheErrorScreenEvenIfOneIsAlreadyOpenAndIsLabelledAsATest()
    {
        var log = new CrashLogService();
        ErrorReportWindow.ShowManual(log, new AppSettings(), null);
        Dispatcher.UIThread.RunJobs();
        Exception? caught = null;
        try { throw new InvalidOperationException("test"); } catch (Exception ex) { caught = ex; }
        ErrorReportWindow.ShowException("Developer test (Settings → Diagnostics)", caught!, log, new AppSettings(), null, force: true);
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
        Assert.True(ErrorReportWindow.IsOpen);
        Assert.StartsWith("[test]", CrashReportBuilder.Title("Developer test (Settings → Diagnostics)", caught));
        Assert.StartsWith("[crash]", CrashReportBuilder.Title("UI thread", caught));
        DialogOverlay.HandleButton("FaceRight");
        Dispatcher.UIThread.RunJobs();
    }
}

public class DiagnosticsLayoutTests
{
    [Fact]
    public void TheLogCardAndTheRedDeveloperButtonsLiveInsideTheDiagnosticsTab()
    {
        var xaml = File.ReadAllText(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "RadialLauncher.App", "Views", "Manage", "ManageWindow.axaml")));
        var tabStart = xaml.IndexOf("x:Name=\"DiagnosticsTab\"", StringComparison.Ordinal);
        var tabEnd = xaml.IndexOf("</TabItem>", tabStart, StringComparison.Ordinal);
        var tab = xaml[tabStart..tabEnd];
        Assert.Contains("Crash Logs &amp; Diagnostics", tab);
        Assert.Contains("Send diagnostics to the developer", tab);                      // everyone can send diagnostics
        Assert.Contains("OnReportTestExceptionClicked", tab);
        Assert.Contains("OnTestErrorScreenClicked", tab);
        // the developer-only buttons follow the --dev command line, not the Developer mode setting
        Assert.Matches("OnReportTestExceptionClicked\" IsVisible=\"\\{Binding IsDevCommandLaunch\\}\"", tab);
        Assert.Contains("Background=\"#DC2626\"", tab);
    }
}
