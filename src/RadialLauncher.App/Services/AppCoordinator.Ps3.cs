using Avalonia.Controls;
using RadialLauncher.App.Views.Ps3;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

// The PlayStation 3 theme (Views/Themes/PS3): its home is the classic console window (blue background, a row of square tiles), which stays where it is
// while the pages open over it; the Store, Store detail, quick Settings, Notifications, Login, Add account, toasts and dialogs are the Ps3 pages
// (see AppCoordinator.Ps5.cs for how the pages are chosen).
public sealed partial class AppCoordinator
{
    private Ps3NotificationCenterWindow? _ps3Notifications;

    private static bool Ps3Active => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.PlayStation3;

    private void BackToPs3Home()
    {
        // the Ps3 home is the classic console window: it stayed behind the page, so it comes back to the front
        if (Ps3Active && _consoleWindow is { IsVisible: true } home)
            WindowFocusHelper.BringToFront(home);
    }

    /// <summary>The Notifications screen (the bell of the top row): the whole blue screen with one row per notification.</summary>
    private void ShowPs3Notifications()
    {
        WirePs5Sounds();
        if (_ps3Notifications is { IsVisible: true })
        {
            _ps3Notifications.Close();
            return;
        }

        var window = new Ps3NotificationCenterWindow(_currentConfig.Settings);
        _ps3Notifications = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_ps3Notifications, window))
                _ps3Notifications = null;
            BackToPs3Home();
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);
    }
}
