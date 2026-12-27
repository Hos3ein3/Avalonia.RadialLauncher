using Avalonia.Controls;
using RadialLauncher.App.Views.Switch;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

// The Switch theme (Views/Themes/Switch): its home is the classic console window (blue background, a row of square tiles), which stays where it is
// while the pages open over it; the Store, Store detail, quick Settings, Notifications, Login, Add account, toasts and dialogs are the Switch pages
// (see AppCoordinator.Ps5.cs for how the pages are chosen).
public sealed partial class AppCoordinator
{
    private SwitchNotificationCenterWindow? _switchNotifications;

    private static bool SwitchActive => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.NintendoSwitch;

    private void BackToSwitchHome()
    {
        // the Switch home is the classic console window: it stayed behind the page, so it comes back to the front
        if (SwitchActive && _consoleWindow is { IsVisible: true } home)
            WindowFocusHelper.BringToFront(home);
    }

    /// <summary>The Notifications screen (the bell of the top row): the whole blue screen with one row per notification.</summary>
    private void ShowSwitchNotifications()
    {
        WirePs5Sounds();
        if (_switchNotifications is { IsVisible: true })
        {
            _switchNotifications.Close();
            return;
        }

        var window = new SwitchNotificationCenterWindow(_currentConfig.Settings);
        _switchNotifications = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_switchNotifications, window))
                _switchNotifications = null;
            BackToSwitchHome();
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);
    }
}
