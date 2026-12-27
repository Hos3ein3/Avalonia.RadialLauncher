using Avalonia.Controls;
using RadialLauncher.App.Views.PS4;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

// The PlayStation 4 theme (Views/Themes/PS4): its home is the classic console window (blue background, a row of square tiles), which stays where it is
// while the pages open over it; the Store, Store detail, quick Settings, Notifications, Login, Add account, toasts and dialogs are the PS4 pages
// (see AppCoordinator.Ps5.cs for how the pages are chosen).
public sealed partial class AppCoordinator
{
    private Ps4NotificationCenterWindow? _ps4Notifications;

    private static bool Ps4Active => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.PlayStation4;

    private void BackToPs4Home()
    {
        // the PS4 home is the classic console window: it stayed behind the page, so it comes back to the front
        if (Ps4Active && _consoleWindow is { IsVisible: true } home)
            WindowFocusHelper.BringToFront(home);
    }

    /// <summary>The Notifications screen (the bell of the top row): the whole blue screen with one row per notification.</summary>
    private void ShowPs4Notifications()
    {
        WirePs5Sounds();
        if (_ps4Notifications is { IsVisible: true })
        {
            _ps4Notifications.Close();
            return;
        }

        var window = new Ps4NotificationCenterWindow(_currentConfig.Settings);
        _ps4Notifications = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_ps4Notifications, window))
                _ps4Notifications = null;
            BackToPs4Home();
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);
    }
}
