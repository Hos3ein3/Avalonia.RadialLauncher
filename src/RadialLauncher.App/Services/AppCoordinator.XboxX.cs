using Avalonia.Controls;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using RadialLauncher.App.Views.XboxX;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

// The Xbox Series X|S theme (Views/Themes/XboxX): the home window, the Guide with its notification list, and what they need from the shared logic.
// The Store, Store detail, quick Settings, Login and Add account reuse the shared pages with the Xbox look (see AppCoordinator.Ps5.cs).
public sealed partial class AppCoordinator
{
    private XboxXHomeWindow? _xboxWindow;
    private XboxXGuideWindow? _xboxGuide;

    private static bool XboxActive => HeaderActions.CurrentStyle?.Invoke() == MenuStyleMode.XboxSeriesX;

    /// <summary>Either console theme that has its own Store / Settings pages (PlayStation 5 or Xbox Series X|S).</summary>
    private static bool ThemePagesActive => Ps5Active || XboxActive;

    private void ShowXboxMenu()
    {
        WirePs5Sounds();
        var activeRoot = ResolveAndApplyActiveProfile(showPopupIfChanged: true);
        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: !_currentConfig.Settings.RememberLastFolder, effectiveRoot: activeRoot);

        if (_xboxWindow is not null)
        {
            _xboxWindow.PrepareAndShow();
            return;
        }

        var window = new XboxXHomeWindow(_radialMenuViewModel, _soundFeedback);
        _xboxWindow = window;
        window.AppLaunchRequested += node => _ = LaunchNodeAsync(node);
        window.ManageRequested += () => ShowManageWindow(0);
        window.SettingsRequested += () => ShowManageWindow(1);
        window.NodeOptionsRequested += node => _ = ShowNodeOptionsAsync(node);
        window.BrowserRequested += url => _ = Browser.OpenAsync(url, window);
        window.QuickSettingsRequested += ShowPs5Settings;
        window.StoreRequested += ShowPs5Store;
        window.DetailRequested += node => _ = ShowPs5StoreDetailAsync(node);
        window.GuideRequested += ShowXboxGuide;
        AttachFocusLossClose(window);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_xboxWindow, window))
                _xboxWindow = null;
            OnTrackedWindowClosed();
        };
        window.PrepareAndShow();
    }

    private void BackToXboxHome()
    {
        if (_xboxWindow is { IsVisible: true } home)
            WindowFocusHelper.BringToFront(home);
    }

    private IReadOnlyList<MenuNode> RunningNodes()
    {
        var found = new List<MenuNode>();
        void Walk(MenuNode n)
        {
            if (n.Type == MenuNodeType.App && RunningAppDetector.IsRunning(n) && found.All(f => f.Id != n.Id))
                found.Add(n);
            foreach (var c in n.Children)
                Walk(c);
        }

        Walk(_currentConfig.Root);
        return found;
    }

    /// <summary>The Guide (Xbox button / View / G): a left panel with Home, Notifications and Profile &amp; system. <paramref name="tab"/>: 0, 1 or 2.</summary>
    private void ShowXboxGuide(int tab = 0)
    {
        WirePs5Sounds();
        if (_xboxGuide is { IsVisible: true })
        {
            _xboxGuide.Close();
            return;
        }

        var host = new XboxXGuideHost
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
        var window = new XboxXGuideWindow(_currentConfig.Settings, host, tab);
        _xboxGuide = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_xboxGuide, window))
                _xboxGuide = null;
            BackToXboxHome();
        };
        window.Show();
        WindowFocusHelper.BringToFrontSoon(window);
    }
}
