using Avalonia.Controls;
using RadialLauncher.App.Views.Xbox360;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

// The Xbox 360 theme (Views/Themes/Xbox360): its home is the classic console window (blue background, a row of square tiles), which stays where it is
// while the pages open over it; the Store, Store detail, quick Settings, Notifications, Login, Add account, toasts and dialogs are the Xbox360 pages
// (see AppCoordinator.Ps5.cs for how the pages are chosen).
public sealed partial class AppCoordinator
{
    private Xbox360NotificationCenterWindow? _xbox360Notifications;

    private static bool Xbox360Active => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.Xbox360;

    private void BackToXbox360Home()
    {
        // the Xbox360 home is the classic console window: it stayed behind the page, so it comes back to the front
        if (Xbox360Active && _consoleWindow is { IsVisible: true } home)
            WindowFocusHelper.BringToFront(home);
    }

    /// <summary>The Notifications screen (the bell of the top row): the whole blue screen with one row per notification.</summary>
    private void ShowXbox360Notifications()
    {
        WirePs5Sounds();
        if (_xbox360Notifications is { IsVisible: true })
        {
            _xbox360Notifications.Close();
            return;
        }

        var window = new Xbox360NotificationCenterWindow(_currentConfig.Settings);
        _xbox360Notifications = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_xbox360Notifications, window))
                _xbox360Notifications = null;
            BackToXbox360Home();
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);
    }
}
