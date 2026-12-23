using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

public sealed class TrayIconService
{
    public static TrayIconService? Current { get; private set; }
    private readonly ILogger<TrayIconService> _logger;
    private TrayIcon? _trayIcon;
    private NativeMenu? _usersMenu;
    private NativeMenuItem? _usersRoot;

    public TrayIconService(ILogger<TrayIconService> logger)
    {
        _logger = logger;
    }

    public bool TryInitialize(
        Application app,
        Action onShowMenu,
        Action onManage,
        Action onHelp,
        Action<MenuStyleMode> onSwitchStyle,
        Action onQuit)
    {
        try
        {
            if (OperatingSystem.IsLinux() &&
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS")))
            {
                _logger.LogWarning("DBUS_SESSION_BUS_ADDRESS is not set; StatusNotifierItem tray icon may not be supported.");
                return false;
            }

            using var iconStream = AssetLoader.Open(new Uri("avares://RadialLauncher.App/Assets/tray-icon.png"));
            var windowIcon = new WindowIcon(iconStream);

            var showItem = new NativeMenuItem("Show Menu");
            showItem.Click += (_, _) => onShowMenu();

            var manageItem = new NativeMenuItem("Manage & Settings");
            manageItem.Click += (_, _) => onManage();

            var styleAuto = new NativeMenuItem("Auto");
            styleAuto.Click += (_, _) => onSwitchStyle(MenuStyleMode.Auto);
            var styleRadial = new NativeMenuItem("Radial UI");
            styleRadial.Click += (_, _) => onSwitchStyle(MenuStyleMode.Radial);
            var styleClassic = new NativeMenuItem("Classic UI");
            styleClassic.Click += (_, _) => onSwitchStyle(MenuStyleMode.Classic);
            var styleTiles = new NativeMenuItem("Windows 8 Tiles");
            styleTiles.Click += (_, _) => onSwitchStyle(MenuStyleMode.Windows8Tiles);
            var styleSpotlight = new NativeMenuItem("Spotlight Bar");
            styleSpotlight.Click += (_, _) => onSwitchStyle(MenuStyleMode.Spotlight);
            var styleDock = new NativeMenuItem("Floating Dock");
            styleDock.Click += (_, _) => onSwitchStyle(MenuStyleMode.DockBar);

            var styleCarousel = new NativeMenuItem("Carousel");
            styleCarousel.Click += (_, _) => onSwitchStyle(MenuStyleMode.Carousel);

            NativeMenuItem Console(MenuStyleMode style)
            {
                var item = new NativeMenuItem(ConsoleStyles.DisplayName(style));
                item.Click += (_, _) => onSwitchStyle(style);
                return item;
            }

            var styleSubmenu = new NativeMenu();
            styleSubmenu.Items.Add(styleAuto);
            styleSubmenu.Items.Add(styleRadial);
            styleSubmenu.Items.Add(styleClassic);
            styleSubmenu.Items.Add(styleTiles);
            styleSubmenu.Items.Add(styleSpotlight);
            styleSubmenu.Items.Add(styleDock);
            styleSubmenu.Items.Add(styleCarousel);
            styleSubmenu.Items.Add(new NativeMenuItemSeparator());
            foreach (var consoleStyle in ConsoleStyles.All)
                styleSubmenu.Items.Add(Console(consoleStyle));

            var styleRoot = new NativeMenuItem("Menu Mode") { Menu = styleSubmenu };

            _usersMenu = new NativeMenu();
            _usersRoot = new NativeMenuItem("Switch user") { Menu = _usersMenu, IsVisible = false };

            var helpItem = new NativeMenuItem("Help");
            helpItem.Click += (_, _) => onHelp();

            var quitItem = new NativeMenuItem("Quit");
            quitItem.Click += (_, _) => onQuit();

            var menu = new NativeMenu();
            menu.Items.Add(showItem);
            menu.Items.Add(manageItem);
            menu.Items.Add(styleRoot);
            menu.Items.Add(_usersRoot);
            menu.Items.Add(helpItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(quitItem);

            _trayIcon = new TrayIcon
            {
                Icon = windowIcon,
                ToolTipText = "RadialLauncher",
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => onShowMenu();

            TrayIcon.SetIcons(app, new TrayIcons { _trayIcon });
            Current = this;
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "TrayIcon initialization failed; desktop may not support tray icons.");
            return false;
        }
    }

    /// <summary>Fills the tray's "Switch user" list (hidden while there is only one user).</summary>
    public void SetUsers(IReadOnlyList<(Guid Id, string Name, bool Active)> users, Action<Guid> onSwitch)
    {
        if (_usersMenu is null || _usersRoot is null)
            return;

        try
        {
            _usersMenu.Items.Clear();
            foreach (var (id, name, active) in users)
            {
                var item = new NativeMenuItem(name) { ToggleType = NativeMenuItemToggleType.Radio, IsChecked = active };
                var captured = id;
                item.Click += (_, _) => onSwitch(captured);
                _usersMenu.Items.Add(item);
            }

            _usersRoot.IsVisible = users.Count > 1;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not update the tray user list.");
        }
    }

    public void SetVisible(Application? app, bool visible)
    {
        if (app is null || _trayIcon is null)
            return;

        try
        {
            if (_trayIcon.IsVisible != visible)
                _trayIcon.IsVisible = visible;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to update tray icon visibility to {Visible}.", visible);
        }
    }

    public void Dispose()
    {
        if (_trayIcon is not null)
        {
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
    }
}
