using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App;

public partial class App : Application
{
    private readonly IServiceProvider? _services;
    private readonly AppCommand? _initialCommand;
    private readonly Guid? _initialLaunchNodeId;

    public App()
    {
    }

    public App(IServiceProvider services, AppCommand? initialCommand, Guid? initialLaunchNodeId = null)
    {
        _services = services;
        _initialCommand = initialCommand;
        _initialLaunchNodeId = initialLaunchNodeId;
    }

    public override void Initialize()
    {
        RadialLauncher.App.Services.UiTranslator.Install();
        // Every picture (app icons, cover art) is scaled with the best filter, so enlarged icons stay sharp in all menus.
        Avalonia.Controls.Image.SourceProperty.Changed.AddClassHandler<Avalonia.Controls.Image>((img, _) =>
            Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(img, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality));
        AvaloniaXamlLoader.Load(this);
        RadialLauncher.App.Services.AppIcon.Install();
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        try
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && _services is not null)
            {
                var crashLog = _services.GetRequiredService<ICrashLogService>();
                var permissions = _services.GetRequiredService<IPermissionService>();
                var gamepad = _services.GetRequiredService<IGamepadInputService>();
                Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) =>
                {
                    crashLog.WriteCrashReport("Dispatcher.UIThread.UnhandledException", e.Exception, gamepad.ActiveBackendName, permissions.CheckAll());
                    e.Handled = true;           // a tray launcher should survive a UI error; the user is shown what happened
                    var ex = e.Exception;
                    Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                    {
                        try
                        {
                            var coord = _services.GetRequiredService<AppCoordinator>();
                            ErrorReportWindow.ShowException("UI thread", ex, crashLog, coord.CurrentSettings, _services.GetService<IPlatformService>());
                        }
                        catch { }
                    });
                };

                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                var coordinator = _services.GetRequiredService<AppCoordinator>();
                var trayService = _services.GetRequiredService<TrayIconService>();
                var logger = _services.GetRequiredService<ILogger<App>>();

                await coordinator.InitializeAsync();
                try
                {
                    var dir = _services.GetRequiredService<IPlatformService>().GetAppDataDirectory();
                    if (CrashRecovery.ConsumeBrowserCrash(dir) && coordinator.CurrentSettings.BrowserMode is RadialLauncher.Core.Models.BrowserMode.Embedded or RadialLauncher.Core.Models.BrowserMode.InMenu)
                    {
                        coordinator.CurrentSettings.BrowserMode = RadialLauncher.Core.Models.BrowserMode.AppWindow;     // safe mode: the web engine crashed
                        crashLog.Log(RadialLauncher.Core.Models.DiagnosticLogLevel.Warning, "The built-in web engine crashed; the browser now opens in an app window (Settings → Features & System).");
                    }
                }
                catch { }
                var splashDone = StartupSplashWindow.ShowIfAvailable(coordinator.CurrentSettings, _services.GetService<IPlatformService>(), _services.GetService<ICapabilityService>()?.ResolveEffectiveStyle(coordinator.CurrentSettings.MenuStyle));

                var trayInitialized = trayService.TryInitialize(
                    this,
                    onShowMenu: coordinator.ShowRadialMenu,
                    onManage: () => coordinator.ShowManageWindow(0),
                    onHelp: coordinator.ShowHelpWindow,
                    onSwitchStyle: coordinator.SwitchMenuStyle,
                    onQuit: () => coordinator.RequestQuit(desktop));

                if (trayInitialized && !coordinator.CurrentSettings.ShowInStatusBar)
                    trayService.SetVisible(this, false);

                Avalonia.Threading.Dispatcher.UIThread.Post(
                    () => coordinator.ApplyShellVisibility(coordinator.CurrentSettings),
                    Avalonia.Threading.DispatcherPriority.Background);

                _ = Task.Run(async () =>
                {
                    try
                    {
                        var overlay = _services.GetRequiredService<IOverlaySetupService>();
                        if (await overlay.ShouldRunStartupSelfTestAsync())
                        {
                            var host = _services.GetService<IOverlaySelfTestHost>();
                            await overlay.SelfTestAsync(host);
                        }
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Startup overlay self-test failed.");
                    }
                });

                coordinator.ShowSettingsAfterUpdateIfNeeded();

                // Features & System → "Ask who is using RadialLauncher": the profile page comes first
                var profileChosen = false;
                if (coordinator.CurrentSettings.AskForProfileAtStartup)
                {
                    await splashDone;
                    profileChosen = await coordinator.AskForProfileAtStartupAsync();      // true: a profile was switched or added, and that opens the menu by itself
                }

                if (!trayInitialized)
                {
                    logger.LogWarning("Tray icon is not supported on this desktop. Opening Manage window on launch.");
                    if (_initialCommand is null && _initialLaunchNodeId is null)
                        coordinator.ShowManageWindow(0);
                }

                if (profileChosen)
                {
                }
                else if (_initialLaunchNodeId is { } launchNodeId)
                {
                    await coordinator.HandleLaunchNodeByIdAsync(launchNodeId);
                }
                else if (_initialCommand is not null)
                {
                    await coordinator.HandleCommandAsync(_initialCommand.Value);
                }
                else if (coordinator.CurrentSettings.ShowMenuOnStartup)
                {
                    // "Show the menu when the launcher starts" (also at login): open it once everything is ready.
                    // ...but only after the splash (animation / video / image) has finished, otherwise the menu covers it.
                    _ = splashDone.ContinueWith(
                        _ => Avalonia.Threading.Dispatcher.UIThread.Post(coordinator.ShowRadialMenu, Avalonia.Threading.DispatcherPriority.Background),
                        TaskScheduler.Default);
                }

                desktop.Exit += async (_, _) =>
                {
                    trayService.Dispose();
                    if (_services.GetService<ISingleInstanceService>() is { } ipc)
                        await ipc.DisposeAsync();
                    if (_services is IAsyncDisposable asyncDisposable)
                        await asyncDisposable.DisposeAsync();
                    else if (_services is IDisposable disposable)
                        disposable.Dispose();
                };
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            _services?.GetService<ILogger<App>>()?.LogCritical(ex, "Fatal error during OnFrameworkInitializationCompleted.");
        }

        base.OnFrameworkInitializationCompleted();
    }
}
