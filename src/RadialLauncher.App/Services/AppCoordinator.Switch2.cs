using Avalonia.Controls;
using RadialLauncher.App.Views.Switch2;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

// The Switch 2 theme (Views/Themes/Switch2): its home is the classic console window (blue background, a row of square tiles), which stays where it is
// while the pages open over it; the Store, Store detail, quick Settings, Notifications, Login, Add account, toasts and dialogs are the Switch2 pages
// (see AppCoordinator.Ps5.cs for how the pages are chosen).
public sealed partial class AppCoordinator
{
    private Switch2NotificationCenterWindow? _switch2Notifications;

    private static bool Switch2Active => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.NintendoSwitch2;

    private void BackToSwitch2Home()
    {
        // the Switch2 home is the classic console window: it stayed behind the page, so it comes back to the front
        if (Switch2Active && _consoleWindow is { IsVisible: true } home)
            WindowFocusHelper.BringToFront(home);
    }

    /// <summary>The Notifications screen (the bell of the top row): the whole blue screen with one row per notification.</summary>
    private void ShowSwitch2Notifications()
    {
        WirePs5Sounds();
        if (_switch2Notifications is { IsVisible: true })
        {
            _switch2Notifications.Close();
            return;
        }

        var window = new Switch2NotificationCenterWindow(_currentConfig.Settings);
        _switch2Notifications = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_switch2Notifications, window))
                _switch2Notifications = null;
            BackToSwitch2Home();
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);
    }
}
