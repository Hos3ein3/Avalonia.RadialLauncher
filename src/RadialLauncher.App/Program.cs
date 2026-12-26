using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Icons;
using RadialLauncher.Infrastructure.Ipc;
using RadialLauncher.Infrastructure.Launching;
using RadialLauncher.Infrastructure.Logging;
using RadialLauncher.Infrastructure.Platform;
using RadialLauncher.Infrastructure.Storage;

namespace RadialLauncher.App;

internal static class Program
{
    public static bool IsDevLaunch { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Any(a => string.Equals(a, "--self-test", StringComparison.OrdinalIgnoreCase)))
        {
            var selfTestPlatform = new PlatformService();
            var selfTestServices = ConfigureServices(selfTestPlatform);
            var overlayService = selfTestServices.GetRequiredService<IOverlaySetupService>();
            var report = overlayService.SelfTestAsync(null).GetAwaiter().GetResult();
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(
                report,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            selfTestServices.DisposeAsync().AsTask().GetAwaiter().GetResult();
            return report.OverallPassed ? 0 : 1;
        }

        if (args.Any(a => string.Equals(a, "--focus-self-test", StringComparison.OrdinalIgnoreCase)))
        {
            var focusTestPlatform = new PlatformService();
            var focusTestServices = ConfigureServices(focusTestPlatform);
            var focusMgr = focusTestServices.GetRequiredService<IFocusManager>();
            var focusReport = FocusSelfTestService.RunHeadless(focusMgr, focusTestPlatform.GetAppDataDirectory());
            Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(
                focusReport,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            focusTestServices.DisposeAsync().AsTask().GetAwaiter().GetResult();
            return focusReport.OverallPassed ? 0 : 1;
        }

        IsDevLaunch = args.Any(a => string.Equals(a, "--dev", StringComparison.OrdinalIgnoreCase)) ||
                      string.Equals(Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase);
        var initialCommand = ParseCommand(args);
        var initialLaunchNodeId = ParseLaunchNodeId(args);

        if (args.Any(a => string.Equals(a, CrashRecovery.RecoveredFlag, StringComparison.OrdinalIgnoreCase)))
            Thread.Sleep(1500);                      // let the crashed copy release the single-instance lock

        var platform = new PlatformService();
        var services = ConfigureServices(platform);
        if (IsDevLaunch && services.GetRequiredService<ICrashLogService>() is CrashLogService cls)
        {
            cls.MinimumLevel = DiagnosticLogLevel.Debug;
            cls.Log(DiagnosticLogLevel.Info, $"Launched with --dev flag on {Environment.OSVersion}");
        }
        var libCheck = NativeLibraryCheckService.CheckStartupLibraries();
        if (libCheck.MissingLibraries.Count > 0)
            services.GetService<ILoggerFactory>()?.CreateLogger("Startup").LogWarning("{Summary}", libCheck.Summary);
        AttachCrashHandlers(services);

        var singleInstance = services.GetRequiredService<ISingleInstanceService>();
        var coordinator = services.GetRequiredService<AppCoordinator>();

        var isPrimary = singleInstance
            .TryAcquirePrimaryAsync(
                coordinator.HandleCommandAsync,
                onLaunchNodeReceived: coordinator.HandleLaunchNodeByIdAsync)
            .GetAwaiter()
            .GetResult();

        if (!isPrimary)
        {
            if (initialLaunchNodeId is { } nodeId)
            {
                singleInstance.SendLaunchNodeToPrimaryAsync(nodeId).GetAwaiter().GetResult();
            }
            else
            {
                var commandToSend = initialCommand ?? AppCommand.Show;
                singleInstance.SendCommandToPrimaryAsync(commandToSend).GetAwaiter().GetResult();
            }
            services.DisposeAsync().AsTask().GetAwaiter().GetResult();
            return 0;
        }

        BuildAvaloniaApp(services, initialCommand, initialLaunchNodeId)
            .StartWithClassicDesktopLifetime(args);

        return 0;
    }

    public static AppBuilder BuildAvaloniaApp()
        => BuildAvaloniaApp(null, null, null);

    private static AppBuilder BuildAvaloniaApp(IServiceProvider? services, AppCommand? initialCommand, Guid? initialLaunchNodeId)
    {
        var builder = AppBuilder.Configure(() => services is null ? new App() : new App(services, initialCommand, initialLaunchNodeId))
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
        try
        {
            builder = RadialLauncher.App.Services.Browser.BrowserEngineSetup.Use(builder);        // the built-in browser's web engine (WebView2 / WebKitGTK)
        }
        catch
        {
            // no web engine on this computer: the browser falls back to an app window
        }

        return builder;
    }

    private static AppCommand? ParseCommand(string[] args)
    {
        foreach (var arg in args)
        {
            switch (arg.Trim().ToLowerInvariant())
            {
                case "--show":
                    return AppCommand.Show;
                case "--manage":
                    return AppCommand.Manage;
                case "--help-page":
                    return AppCommand.Help;
            }
        }

        return null;
    }

    private static Guid? ParseLaunchNodeId(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i].Trim();
            if (arg.Equals("--launch", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                if (Guid.TryParse(args[i + 1].Trim(), out var parsed))
                    return parsed;
            }
            else if (arg.StartsWith("--launch=", StringComparison.OrdinalIgnoreCase))
            {
                if (Guid.TryParse(arg["--launch=".Length..].Trim(), out var parsed))
                    return parsed;
            }
        }

        return null;
    }

    private static ServiceProvider ConfigureServices(IPlatformService platform)
    {
        var collection = new ServiceCollection();
        collection.AddHttpClient();          // every HTTP request gets its client from IHttpClientFactory

        collection.AddSingleton(platform);
        collection.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            builder.AddProvider(new RollingFileLoggerProvider(platform.GetLogsDirectory(), LogLevel.Information));
        });

        collection.AddSingleton<ICapabilityService, CapabilityService>();
        collection.AddSingleton<IKeyboardShortcutService, KeyboardShortcutService>();
        collection.AddSingleton<ISessionTimerService, SessionTimerService>();
        collection.AddSingleton<IPresentationModeService, PresentationModeService>();
        collection.AddSingleton<IAudioDisplayService, AudioDisplayService>();
        collection.AddSingleton<IAutostartService, AutostartService>();
        collection.AddSingleton<IMenuShortcutService, MenuShortcutService>();
        collection.AddSingleton<IPowerMenuProvider, PowerMenuProvider>();
        collection.AddSingleton<ISoundFeedbackService, SoundFeedbackService>();
        collection.AddSingleton<ILaunchHistoryService, LaunchHistoryService>();
        collection.AddSingleton<IMediaControlService, MediaControlService>();
        collection.AddSingleton<RadialLauncher.Infrastructure.GameLibrary.GameLibraryService>();
        collection.AddSingleton<RadialLauncher.Infrastructure.Monitoring.ResourceMonitorService>();
        collection.AddSingleton<IRunningAppsService, RunningAppsService>();
        collection.AddSingleton<IConfigStore, JsonConfigStore>();
        collection.AddSingleton<RadialLauncher.Infrastructure.Storage.UserProfileService>();
        collection.AddSingleton<ICommandAvailabilityChecker, CommandAvailabilityChecker>();
        collection.AddSingleton<IProcessLauncher>(sp =>
            ProcessLauncherFactory.Create(
                sp.GetRequiredService<IPlatformService>(),
                sp.GetRequiredService<ICommandAvailabilityChecker>(),
                sp.GetRequiredService<ILoggerFactory>()));
        collection.AddSingleton<IIconDetector, IconDetector>();
        collection.AddSingleton<IInstalledAppsProvider, InstalledAppsProvider>();
        collection.AddSingleton<IGamepadInputService, GamepadInputService>();
        collection.AddSingleton<IBatteryStatusService, BatteryStatusService>();
        collection.AddSingleton<IDeviceInventoryService, DeviceInventoryService>();
        collection.AddSingleton<ISystemInfoService, SystemInfoService>();
        collection.AddSingleton<ISdl2InstallService, Sdl2InstallService>();
        collection.AddSingleton<IPermissionService, PermissionService>();
        collection.AddSingleton<IOverlaySelfTestHost, AvaloniaOverlaySelfTestHost>();
        collection.AddSingleton<IOverlaySetupService>(sp =>
            OverlaySetupServiceFactory.Create(
                sp.GetRequiredService<IPlatformService>(),
                sp.GetRequiredService<IPermissionService>()));
        collection.AddSingleton(sp =>
            new KWinFocusHelperService(
                new SystemProcessRunner(),
                new SystemFileSystem(),
                sp.GetRequiredService<IPlatformService>().GetAppDataDirectory()));
        collection.AddSingleton<IFocusManager>(sp =>
            FocusManagerFactory.Create(
                new SystemFileSystem(),
                sp.GetRequiredService<KWinFocusHelperService>(),
                sp.GetRequiredService<ILoggerFactory>().CreateLogger("FocusManager")));
        collection.AddSingleton<ISyntheticInputService, SyntheticInputService>();
        collection.AddSingleton<ControllerRemapService>();
        collection.AddSingleton(sp => new RadialLauncher.Infrastructure.Security.CredentialVault(sp.GetRequiredService<IPlatformService>().GetAppDataDirectory()));
        collection.AddSingleton<CredentialAutoFillService>();
        collection.AddSingleton<INarrationService, NarrationService>();
        collection.AddSingleton<IUpdateCheckService, UpdateCheckService>();
        collection.AddSingleton<ICrashLogService, CrashLogService>();
        collection.AddSingleton<IProfileSelectorService, ProfileSelectorService>();
        collection.AddSingleton<ISingleInstanceService, SingleInstanceService>();

        collection.AddSingleton<HelpViewModel>();
        collection.AddSingleton<IHelpPageProvider, HelpPageProvider>();
        collection.AddSingleton<RadialMenuViewModel>();
        collection.AddTransient<ManageViewModel>();
        collection.AddSingleton<TrayIconService>();
        collection.AddSingleton<GlobalHotkeyService>();
        collection.AddSingleton<AppCoordinator>();

        var provider = collection.BuildServiceProvider();
        RadialLauncher.Infrastructure.Http.HttpFactory.Current = provider.GetRequiredService<System.Net.Http.IHttpClientFactory>();
        return provider;
    }

    private static void AttachCrashHandlers(ServiceProvider services)
    {
        var crashLog = services.GetRequiredService<ICrashLogService>();
        var permissions = services.GetRequiredService<IPermissionService>();
        var gamepad = services.GetRequiredService<IGamepadInputService>();

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                crashLog.WriteCrashReport("AppDomain.UnhandledException", ex, gamepad.ActiveBackendName, permissions.CheckAll());
                // the runtime ends the process after this; start a fresh copy so the launcher is still there (the next start shows what happened)
                var dir = services.GetRequiredService<IPlatformService>().GetAppDataDirectory();
                if (CrashRecovery.InvolvesBrowser(ex))
                    CrashRecovery.MarkBrowserCrash(dir);
                CrashRecovery.TryRelaunch(dir);
            }
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            crashLog.WriteCrashReport("TaskScheduler.UnobservedTaskException", e.Exception, gamepad.ActiveBackendName, permissions.CheckAll());
            e.SetObserved();
        };
    }
}
