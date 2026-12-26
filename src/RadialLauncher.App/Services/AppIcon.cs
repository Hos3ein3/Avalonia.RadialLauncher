using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace RadialLauncher.App.Services;

/// <summary>Gives every window the RadialLauncher icon (title bar, taskbar, Alt+Tab); the .exe icon itself comes from the project's ApplicationIcon.</summary>
public static class AppIcon
{
    public static WindowIcon? Icon { get; private set; }
    private static bool _hooked;
    public static string? LastError { get; private set; }

    public static void Install()
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://RadialLauncher.App/Assets/app-icon.png"));
            Icon = new WindowIcon(stream);
            if (!_hooked)
            {
                _hooked = true;
                // windows that were created before / without the default still get it when they open
                Window.WindowOpenedEvent.AddClassHandler<Window>((w, _) => w.Icon ??= Icon);
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            // a missing icon must never stop the app
        }
    }
}
