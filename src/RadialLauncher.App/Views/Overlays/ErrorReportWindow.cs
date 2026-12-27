using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Platform;

namespace RadialLauncher.App.Views;

/// <summary>
/// "Something went wrong" screen. The user sees exactly what would be shared and decides: send to the developer (a pre-filled
/// GitHub issue plus the full report on the clipboard and a diagnostics zip on disk), save the zip, copy the text, or close.
/// Nothing is sent automatically. Fully usable with a controller.
/// </summary>
public static class ErrorReportWindow
{
    private static Window? _open;
    private static string _lastKey = string.Empty;
    private static DateTime _lastAt = DateTime.MinValue;

    public static bool IsOpen => _open is { IsVisible: true };

    /// <summary>Shows the screen for an exception (at most one at a time; the same error is not shown again within a minute).</summary>
    public static void ShowException(string source, Exception exception, ICrashLogService crashLog, AppSettings settings, IPlatformService? platform, bool force = false)
    {
        var key = exception.GetType().FullName + "|" + exception.Message;
        if (!force && (IsOpen || (key == _lastKey && (DateTime.UtcNow - _lastAt).TotalSeconds < 60)))
            return;
        if (IsOpen)
            _open?.Close();
        _lastKey = key;
        _lastAt = DateTime.UtcNow;
        Show("Something went wrong", "RadialLauncher hit an error but is still running. You can send the details to the developer so it can be fixed.",
            source, exception, crashLog.ReadLogTail(60), crashLog, settings, platform);
    }

    /// <summary>Shown at startup after the app closed unexpectedly last time.</summary>
    public static void ShowPreviousCrash(ICrashLogService crashLog, AppSettings settings, IPlatformService? platform)
    {
        if (IsOpen)
            return;
        var report = crashLog.ReadLatestCrashReport() ?? crashLog.ReadLogTail(80);
        Show("RadialLauncher closed unexpectedly", "The last time it ran, the app stopped because of an error. You can send the details to the developer.",
            "Previous run", null, report, crashLog, settings, platform);
    }

    /// <summary>The same screen from Settings → Diagnostics ("Send diagnostics to the developer").</summary>
    public static void ShowManual(ICrashLogService crashLog, AppSettings settings, IPlatformService? platform) =>
        Show("Send diagnostics", "Share your recent log with the developer. You see everything before it is sent.",
            "Manual report from Settings", null, crashLog.ReadLogTail(80), crashLog, settings, platform);

    /// <summary>Saves a diagnostics zip on the Desktop (or the temp folder).</summary>
    private static string? SaveZip(ICrashLogService crashLog)
    {
        try
        {
            var dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                dir = Path.GetTempPath();
            var path = Path.Combine(dir, $"RadialLauncher-Diagnostics-{DateTime.Now:yyyyMMdd-HHmm}.zip");
            crashLog.ExportDiagnosticsZip(path);
            return path;
        }
        catch { return null; }
    }

    /// <summary>
    /// Reports to the developer's GitHub page: copies the full report to the clipboard, saves a diagnostics zip and opens a pre-filled
    /// "new issue" page (the user presses Submit). Returns the message to show.
    /// </summary>
    public static async Task<string> SendToGitHubAsync(string source, Exception? ex, string logTail, string note, ICrashLogService crashLog, TopLevel? top)
    {
        var full = CrashReportBuilder.Build(source, ex, logTail, note);
        if (top?.Clipboard is { } cb)
            await cb.SetTextAsync(full);
        var zip = SaveZip(crashLog);
        var url = CrashReportBuilder.IssueUrl(CrashReportBuilder.Title(source, ex), full);
        var opened = false;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = url, UseShellExecute = true });
            opened = true;
        }
        catch { }
        return opened
            ? "A GitHub page opened with the report filled in. Press Submit there (a free GitHub login is needed)." + (zip is null ? string.Empty : $" For more detail attach {zip}.") + " The full text is also on your clipboard."
            : "Could not open the browser. The full report is on your clipboard; paste it at " + CrashReportBuilder.IssuesUrl + (zip is null ? string.Empty : $" and attach {zip}.");
    }

    private static readonly ReportEndpoint Endpoint = ReportEndpoint.Load();

    /// <summary>Sends the report straight to the developer (no account needed); falls back to the GitHub page when no address is set up.</summary>
    public static async Task<string> SendDirectAsync(string source, Exception? ex, string logTail, string note, ICrashLogService crashLog, TopLevel? top)
    {
        if (!Endpoint.HasUrl)
            return await SendToGitHubAsync(source, ex, logTail, note, crashLog, top);
        var full = CrashReportBuilder.Build(source, ex, logTail, note);
        var (ok, message) = await ReportSender.SendAsync(Endpoint, CrashReportBuilder.Title(source, ex), full);
        if (ok)
            return message;
        if (top?.Clipboard is { } cb)
            await cb.SetTextAsync(full);
        return message + " The report is on your clipboard and in the zip you can save with the button below." + (Endpoint.HasEmail ? " You can also email it." : string.Empty);
    }

    private static async Task<string> EmailAsync(string source, Exception? ex, string logTail, string note, TopLevel? top)
    {
        var full = CrashReportBuilder.Build(source, ex, logTail, note);
        if (top?.Clipboard is { } cb)
            await cb.SetTextAsync(full);
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = ReportSender.MailtoUrl(Endpoint.Email, CrashReportBuilder.Title(source, ex), full), UseShellExecute = true });
            return "Your mail app opened with the report. Press Send there. The full text is also on your clipboard.";
        }
        catch { return "Could not open a mail app. The full report is on your clipboard: paste it into an email to " + Endpoint.Email; }
    }

    private static void Show(string title, string intro, string source, Exception? ex, string logTail, ICrashLogService crashLog, AppSettings settings, IPlatformService? platform)
    {
        var note = new TextBox { Watermark = "What were you doing? (optional, A opens the keyboard)", MinHeight = 44, AcceptsReturn = false };
        var reportText = CrashReportBuilder.Build(source, ex, logTail, string.Empty);
        var preview = new TextBox { Text = reportText, IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 170, FontSize = 11, FontFamily = new FontFamily("Menlo, Consolas, monospace") };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.85, IsVisible = false };

        var send = new Button { Content = "Send to developer", MinHeight = 48, MinWidth = 170, Tag = "default-focus", FontWeight = FontWeight.SemiBold };
        var save = new Button { Content = "Save diagnostics (zip)", MinHeight = 48, MinWidth = 150 };
        var copy = new Button { Content = "Copy details", MinHeight = 48, MinWidth = 120 };
        var close = new Button { Content = "Close", MinHeight = 48, MinWidth = 100 };

        string FullReport() => CrashReportBuilder.Build(source, ex, logTail, note.Text ?? string.Empty);

        void Say(string text) { status.Text = text; status.IsVisible = true; }

        copy.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(copy)?.Clipboard is { } cb)
                await cb.SetTextAsync(FullReport());
            Say("Copied.");
        };
        save.Click += (_, _) =>
        {
            var path = SaveZip(crashLog);
            Say(path is null ? "Could not save the zip." : "Saved: " + path);
        };
        send.Click += async (_, _) =>
        {
            send.IsEnabled = false;
            Say("Sending…");
            Say(await SendDirectAsync(source, ex, logTail, note.Text ?? string.Empty, crashLog, TopLevel.GetTopLevel(send)));
            send.IsEnabled = true;
        };
        var github = new Button { Content = "Report on GitHub", MinHeight = 48, MinWidth = 140, IsVisible = Endpoint.HasUrl };
        github.Click += async (_, _) => Say(await SendToGitHubAsync(source, ex, logTail, note.Text ?? string.Empty, crashLog, TopLevel.GetTopLevel(github)));
        var email = new Button { Content = "Email the developer", MinHeight = 48, MinWidth = 150, IsVisible = Endpoint.HasEmail };
        email.Click += async (_, _) => Say(await EmailAsync(source, ex, logTail, note.Text ?? string.Empty, TopLevel.GetTopLevel(email)));

        var card = new Border
        {
            Width = 640,
            Padding = new Thickness(26),
            CornerRadius = new CornerRadius(22),
            Background = DialogOverlay.CardSurfaceBrush(settings),
            BorderThickness = new Thickness(1.5),
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = intro, FontSize = 13, Opacity = 0.85, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = "This is exactly what is shared (file paths are shortened, passwords are never logged):", FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap },
                    preview,
                    note,
                    status,
                    new WrapPanel { Children = { send, email, github, save, copy, close } }
                }
            }
        };
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
        foreach (var b in new[] { send, email, github, save, copy, close })
            b.Margin = new Thickness(0, 0, 8, 6);

        var window = DialogOverlay.Create(title, card, settings, null);
        close.Click += (_, _) => window.Close();
        window.Closed += (_, _) => { if (ReferenceEquals(_open, window)) _open = null; };
        _open = window;
        window.Show();
    }
}
