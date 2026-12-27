using Avalonia;
using Avalonia.WebView.Desktop;
using AvaloniaWebView;

namespace RadialLauncher.App.Services.Browser;

/// <summary>Registers the web engine of the built-in browser (WebView2 on Windows, WebKitGTK on Linux).</summary>
public static class BrowserEngineSetup
{
    public static AppBuilder Use(AppBuilder builder)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RadialLauncher", "browser-engine");
        try { Directory.CreateDirectory(folder); }          // WebKitGTK / WebView2 keep their data here: the folder must exist
        catch { }
        AvaloniaWebViewBuilder.Initialize(config =>
        {
            config.AreDevToolEnabled = true;
            config.AreDefaultContextMenusEnabled = true;
            config.IsStatusBarEnabled = true;
            config.UserDataFolder = folder;
        });
        return builder.UseDesktopWebView();
    }
}
