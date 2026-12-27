using Avalonia.Controls;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using RadialLauncher.App.Views.XboxOne;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

// The Xbox One theme (Views/Themes/XboxOne): the home window, the Guide with its notification list, and what they need from the shared logic.
// The Store, Store detail, quick Settings, Login and Add account reuse the shared pages with the Xbox look (see AppCoordinator.Ps5.cs).
public sealed partial class AppCoordinator
{
    private XboxOneGuideWindow? _xboxOneGuide;

    private static bool XboxOneActive => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.XboxOne;

    private void BackToXboxOneHome()
    {
        // the Xbox One home is the classic console window: it stayed behind the page, so it comes back to the front
        if (XboxOneActive && _consoleWindow is { IsVisible: true } home)
            WindowFocusHelper.BringToFront(home);
    }

    /// <summary>The Guide (Xbox button / View / G): a left panel with Home, Notifications and Profile &amp; system. <paramref name="tab"/>: 0, 1 or 2.</summary>
    private void ShowXboxOneGuide(int tab = 0)
    {
        WirePs5Sounds();
        if (_xboxOneGuide is { IsVisible: true })
        {
            _xboxOneGuide.Close();
            return;
        }

        var host = new XboxOneGuideHost
        {
            OpenStore = () => ShowPs5Store(new MenuNode()),
            OpenSettings = ShowPs5Settings,
            OpenAllSettings = () => ShowManageWindow(1),
            SwitchProfile = OpenProfilePickerFromMenu,
            AddProfile = OpenAddProfileFromMenu,
            TaskManager = () => _radialMenuViewModel.OpenHeaderCategory("monitor"),
            Power = () => _radialMenuViewModel.OpenHeaderCategory("power"),
            Running = RunningNodes,
            Resume = node => _ = LaunchNodeAsync(node),
            UserName = () => HeaderActions.UserName?.Invoke() ?? "Player"
        };
        var window = new XboxOneGuideWindow(_currentConfig.Settings, host, tab);
        _xboxOneGuide = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_xboxOneGuide, window))
                _xboxOneGuide = null;
            BackToXboxOneHome();
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);
    }
}
