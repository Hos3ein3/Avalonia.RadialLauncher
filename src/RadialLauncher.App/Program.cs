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
    [STAThread]
    public static int Main(string[] args)
    {
        var initialCommand = ParseCommand(args);
        var initialLaunchNodeId = ParseLaunchNodeId(args);

        var platform = new PlatformService();
        var services = ConfigureServices(platform);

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
        => AppBuilder.Configure(() => services is null ? new App() : new App(services, initialCommand, initialLaunchNodeId))
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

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
        collection.AddSingleton<IRunningAppsService, RunningAppsService>();
        collection.AddSingleton<IConfigStore, JsonConfigStore>();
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
        collection.AddSingleton<IProfileSelectorService, ProfileSelectorService>();
        collection.AddSingleton<ISingleInstanceService, SingleInstanceService>();

        collection.AddSingleton<HelpViewModel>();
        collection.AddSingleton<IHelpPageProvider, HelpPageProvider>();
        collection.AddSingleton<RadialMenuViewModel>();
        collection.AddTransient<ManageViewModel>();
        collection.AddSingleton<TrayIconService>();
        collection.AddSingleton<AppCoordinator>();

        return collection.BuildServiceProvider();
    }
}
