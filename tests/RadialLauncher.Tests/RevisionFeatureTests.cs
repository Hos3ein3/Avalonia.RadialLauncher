using System.Net.Sockets;
using Avalonia.Styling;
using Microsoft.Extensions.Logging.Abstractions;
using RadialLauncher.App.Resources;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.Ipc;
using RadialLauncher.Infrastructure.Platform;
using RadialLauncher.Infrastructure.Storage;
using Xunit;

namespace RadialLauncher.Tests;

public sealed class RevisionFeatureTests
{
    [Theory]
    [InlineData(ThemePreference.FollowSystem, "Default")]
    [InlineData(ThemePreference.Light, "Light")]
    [InlineData(ThemePreference.Dark, "Dark")]
    public void ThemeService_MapsPreferenceToThemeVariant(ThemePreference pref, string expectedKey)
    {
        var variant = ThemeService.ToThemeVariant(pref);
        var expected = expectedKey switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
        Assert.Equal(expected, variant);
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(29, 30)]
    [InlineData(30, 30)]
    [InlineData(75, 75)]
    [InlineData(100, 100)]
    [InlineData(150, 100)]
    public void OpacityClamping_Enforces30To100Range(int input, int expected)
    {
        var settings = new AppSettings { OpacityPercent = input };
        settings.Normalize();
        Assert.Equal(expected, settings.OpacityPercent);
    }

    [Theory]
    [InlineData(MenuStyleMode.Auto, true, null, MenuStyleMode.Radial)]
    [InlineData(MenuStyleMode.Auto, false, null, MenuStyleMode.Classic)]
    [InlineData(MenuStyleMode.Auto, true, false, MenuStyleMode.Classic)]
    [InlineData(MenuStyleMode.Radial, true, false, MenuStyleMode.Classic)]
    [InlineData(MenuStyleMode.Classic, true, true, MenuStyleMode.Classic)]
    public void CapabilityService_ResolvesUiModeAndFallback(
        MenuStyleMode requested,
        bool isMac,
        bool? runtimeTransparencyOk,
        MenuStyleMode expected)
    {
        var platform = new StubPlatform(isWin: false, isLinux: !isMac, isMac: isMac);
        var capabilities = new CapabilityService(platform);

        // On Linux without DISPLAY/WAYLAND_DISPLAY in test env, IsTransparencySupported() is false.
        var resolved = capabilities.ResolveEffectiveStyle(requested, runtimeTransparencyOk);
        if (!isMac && requested == MenuStyleMode.Auto && runtimeTransparencyOk is null)
            Assert.Equal(MenuStyleMode.Classic, resolved);
        else
            Assert.Equal(expected, resolved);
    }

    [Fact]
    public void LaunchTypeValidation_AllowsFlatpakAndDesktopOrUrl_WithoutPathCheck()
    {
        var tree = new MenuTreeService();
        var root = new MenuNode { Id = Guid.Empty, Name = "Home", Type = MenuNodeType.Category };

        var flatpak = tree.AddApp(root, "Steam Flatpak", "com.valvesoftware.Steam");
        flatpak.AppDetails!.LaunchType = LaunchType.Flatpak;

        var url = tree.AddApp(root, "YouTube", "https://www.youtube.com");
        url.AppDetails!.LaunchType = LaunchType.DesktopOrUrl;

        var missingExe = tree.AddApp(root, "MissingExe", "nonexistent-bin");
        missingExe.AppDetails!.LaunchType = LaunchType.Executable;

        var summary = tree.ValidateTree(root, new AlwaysMissingCommandChecker());

        Assert.False(summary.IsValid);
        Assert.Empty(summary.GetIssuesForNode(flatpak.Id));
        Assert.Empty(summary.GetIssuesForNode(url.Id));
        Assert.Single(summary.GetIssuesForNode(missingExe.Id));
    }

    [Fact]
    public void RingLayout_ScalesDownOnOverflow_AndHitTestsConcentricRings()
    {
        // Small 360x360 viewport with 3 concentric rings must scale down so TotalOuterRadius fits.
        var metrics = RadialLayoutCalculator.CalculateConcentricMetrics(360, 360, ringCount: 3, minHubRadius: 48);
        Assert.True(metrics.TotalOuterRadius <= 165.0);
        Assert.True(metrics.ScaleFactor < 1.0);

        // Dead zone at very center
        var deadHit = RadialLayoutCalculator.HitTestConcentric(2, 2, hubRadius: 50, ringThickness: 60, ringGap: 4, new[] { 4, 6 }, deadZoneRadius: 12);
        Assert.Equal(RadialHitRegion.Outside, deadHit.Region);

        // Hub hit
        var hubHit = RadialLayoutCalculator.HitTestConcentric(25, 0, hubRadius: 50, ringThickness: 60, ringGap: 4, new[] { 4, 6 }, deadZoneRadius: 12);
        Assert.Equal(RadialHitRegion.Center, hubHit.Region);

        // Ring 0 top slice
        var ring0Hit = RadialLayoutCalculator.HitTestConcentric(0, -80, hubRadius: 50, ringThickness: 60, ringGap: 4, new[] { 4, 6 }, deadZoneRadius: 12);
        Assert.Equal(RadialHitRegion.Slice, ring0Hit.Region);
        Assert.Equal(0, ring0Hit.RingIndex);
        Assert.Equal(0, ring0Hit.SliceIndex);

        // Ring 1 right slice (radius ~140)
        var ring1Hit = RadialLayoutCalculator.HitTestConcentric(140, 0, hubRadius: 50, ringThickness: 60, ringGap: 4, new[] { 4, 6 }, deadZoneRadius: 12);
        Assert.Equal(RadialHitRegion.Slice, ring1Hit.Region);
        Assert.Equal(1, ring1Hit.RingIndex);
    }

    [Fact]
    public async Task StaleUnixSocket_IsReplacedSafely_WhenNoProcessIsListening()
    {
        var socketPath = Path.Combine(Path.GetTempPath(), $"rl-stale-{Guid.NewGuid():N}.sock");
        try
        {
            // Simulate a leftover stale socket file from a crashed process (no listener active)
            await File.WriteAllTextAsync(socketPath, string.Empty);
            Assert.True(Path.Exists(socketPath));

            var linuxStub = new StubPlatform(isWin: false, isLinux: true, isMac: false);
            await using var service = new SingleInstanceService(
                linuxStub,
                NullLogger<SingleInstanceService>.Instance,
                unixSocketPathOverride: socketPath);

            var acquired = await service.TryAcquirePrimaryAsync(_ => Task.CompletedTask);
            Assert.True(acquired);
        }
        finally
        {
            if (Path.Exists(socketPath))
                File.Delete(socketPath);
        }
    }

    [Theory]
    [InlineData(true, false, false, new[] { "Shutdown", "Restart", "Sleep", "Hibernate", "Lock", "Restart into another OS" })]
    [InlineData(false, true, false, new[] { "Shutdown", "Restart", "Sleep", "Hibernate", "Log Out", "Restart into another OS" })]
    [InlineData(false, false, true, new[] { "Sleep", "Lock Screen", "Restart", "Shut Down" })]
    public void PowerMenuProvider_GeneratesOsSpecificPowerActions(
        bool isWin,
        bool isLinux,
        bool isMac,
        string[] expectedNames)
    {
        var platform = new StubPlatform(isWin, isLinux, isMac);
        var provider = new PowerMenuProvider(platform);
        var category = provider.CreatePowerCategory();

        Assert.Equal("Power", category.Name);
        Assert.Equal("builtin:power", category.IconPath);
        Assert.Equal(expectedNames, category.Children.Select(c => c.Name).ToArray());
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(15, 15)]
    public void AutoCloseSeconds_ClampsNegativeToZero(int input, int expected)
    {
        var settings = new AppSettings { AutoCloseSeconds = input };
        settings.Normalize();
        Assert.Equal(expected, settings.AutoCloseSeconds);
    }

    [Theory]
    [InlineData(20, 50)]
    [InlineData(50, 50)]
    [InlineData(120, 120)]
    [InlineData(200, 200)]
    [InlineData(300, 300)]
    [InlineData(700, 550)]
    public void UiScalePercent_Clamps50To550(int input, int expected)
    {
        var settings = new AppSettings { UiScalePercent = input };
        settings.Normalize();
        Assert.Equal(expected, settings.UiScalePercent);
    }

    [Fact]
    public async Task LaunchHistoryService_RecordsDeduplicatesAndCapsAt8()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"rl-recent-{Guid.NewGuid():N}.json");
        try
        {
            var svc = new LaunchHistoryService(new StubPlatform(false, true, false), tempFile);
            for (var i = 1; i <= 10; i++)
            {
                await svc.RecordLaunchAsync(new MenuNode
                {
                    Name = $"App {i}",
                    Type = MenuNodeType.App,
                    AppDetails = new AppItemDetails { Command = $"app{i}" }
                });
            }

            // Re-launch App 1 -> should move to top and keep count 8
            await svc.RecordLaunchAsync(new MenuNode
            {
                Name = "App 1",
                Type = MenuNodeType.App,
                AppDetails = new AppItemDetails { Command = "app1" }
            });

            var recent = await svc.GetRecentAsync();
            Assert.Equal(8, recent.Count);
            Assert.Equal("App 1", recent[0].Name);
        }
        finally
        {
            if (File.Exists(tempFile))
                File.Delete(tempFile);
        }
    }

    [Fact]
    public void PowerMenu_SetsRequireConfirmationOnDestructiveActions()
    {
        var provider = new PowerMenuProvider(new StubPlatform(isWin: true, isLinux: false, isMac: false));
        var power = provider.CreatePowerCategory();

        var shutdown = power.Children.First(c => c.Name == "Shutdown");
        var sleep = power.Children.First(c => c.Name == "Sleep");

        Assert.True(shutdown.AppDetails?.RequireConfirmation);
        Assert.False(sleep.AppDetails?.RequireConfirmation);
    }

    [Fact]
    public void ShortcutKeyValidation_RejectsDuplicatesWithinSameLayer_AllowsAcrossLayers()
    {
        var tree = new MenuTreeService();
        var root = new MenuNode { Id = Guid.Empty, Name = "Home", Type = MenuNodeType.Category };
        var cat = tree.AddCategory(root, "Games");
        cat.ShortcutKey = "1";
        var app1 = tree.AddApp(root, "Steam", "steam");
        app1.ShortcutKey = "1"; // Duplicate in root!
        var app2 = tree.AddApp(cat, "Hades", "hades");
        app2.ShortcutKey = "1"; // Same shortcut in inner layer is valid!

        var summary = tree.ValidateTree(root, new AlwaysValidCommandChecker());
        Assert.False(summary.IsValid);
        Assert.Single(summary.GetIssuesForNode(app1.Id));
        Assert.Empty(summary.GetIssuesForNode(app2.Id));
    }

    private sealed class AlwaysValidCommandChecker : ICommandAvailabilityChecker
    {
        public bool IsCommandAvailable(string command, string? workingDirectory = null) => true;
        public bool IsAppAvailable(AppItemDetails? app) => true;
    }

    [Theory]
    [InlineData("en", "Home")]
    [InlineData("fa", "خانه")]
    [InlineData("it", "Home")]
    [InlineData("nl", "Home")]
    public void AppStrings_TranslatesHomeTitle(string code, string expected)
    {
        AppStrings.SetLanguage(code);
        Assert.Equal(expected, AppStrings.HomeTitle);
        AppStrings.SetLanguage("en");
    }

    [Fact]
    public void ProfileSelector_MatchesContextTriggers()
    {
        var defaultRoot = new MenuNode { Name = "Default", Type = MenuNodeType.Category };
        var gamingRoot = new MenuNode { Name = "Gaming", Type = MenuNodeType.Category };
        var workRoot = new MenuNode { Name = "Work", Type = MenuNodeType.Category };

        var config = new MenuConfig
        {
            Root = defaultRoot,
            Settings = new AppSettings { EnableSmartProfiles = true },
            Profiles = new List<MenuProfile>
            {
                new() { Name = "Gaming", Trigger = ProfileTriggerType.GamepadConnected, Root = gamingRoot },
                new() { Name = "Work", Trigger = ProfileTriggerType.TimeRange, TriggerValue = "09:00-17:00", Root = workRoot }
            }
        };

        var gamepadCtx = new ProfileContext(IsGamepadConnected: true, ScreenCount: 1, new TimeSpan(12, 0, 0), _ => false);
        Assert.Equal("Gaming", ProfileSelector.SelectEffectiveRoot(config, gamepadCtx).Name);

        var workCtx = new ProfileContext(IsGamepadConnected: false, ScreenCount: 1, new TimeSpan(10, 30, 0), _ => false);
        Assert.Equal("Work", ProfileSelector.SelectEffectiveRoot(config, workCtx).Name);

        var eveningCtx = new ProfileContext(IsGamepadConnected: false, ScreenCount: 1, new TimeSpan(20, 0, 0), _ => false);
        Assert.Equal("Default", ProfileSelector.SelectEffectiveRoot(config, eveningCtx).Name);

        config.Settings.EnableSmartProfiles = false;
        Assert.Equal("Default", ProfileSelector.SelectEffectiveRoot(config, gamepadCtx).Name);
    }

    private sealed class AlwaysMissingCommandChecker : ICommandAvailabilityChecker
    {
        public bool IsCommandAvailable(string command, string? workingDirectory = null) => false;
        public bool IsAppAvailable(AppItemDetails? app) => false;
    }

    private sealed class StubPlatform : IPlatformService
    {
        public StubPlatform(bool isWin, bool isLinux, bool isMac)
        {
            IsWindows = isWin;
            IsLinux = isLinux;
            IsMacOS = isMac;
        }

        public bool IsWindows { get; }
        public bool IsLinux { get; }
        public bool IsMacOS { get; }
        public bool IsRunningInFlatpak => false;
        public string GetAppDataDirectory() => Path.GetTempPath();
        public string GetConfigFilePath() => Path.Combine(Path.GetTempPath(), "menu.json");
        public string GetLogsDirectory() => Path.GetTempPath();
        public string GetRuntimeDirectory() => Path.GetTempPath();
        public (int X, int Y)? TryGetCursorPosition() => null;
        public bool TrySnapCursorTo(int x, int y) => false;
    }
}
