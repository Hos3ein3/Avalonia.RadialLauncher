using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views.Help;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using Xunit;

namespace RadialLauncher.Tests;

public sealed class HelpPageProviderTests
{
    [Theory]
    [InlineData(true, false, false, HelpOsKind.Windows, typeof(WindowsHelpView))]
    [InlineData(false, true, false, HelpOsKind.Linux, typeof(LinuxHelpView))]
    [InlineData(false, false, true, HelpOsKind.MacOS, typeof(MacHelpView))]
    public void GetHelpViewType_SelectsCorrectViewForOs(
        bool isWin,
        bool isLinux,
        bool isMac,
        HelpOsKind expectedOs,
        Type expectedViewType)
    {
        var platform = new StubPlatformService(isWin, isLinux, isMac);
        var provider = new HelpPageProvider(platform, new HelpViewModel(platform));

        Assert.Equal(expectedOs, provider.GetTargetOs());
        Assert.Equal(expectedViewType, provider.GetHelpViewType());
    }

    private sealed class StubPlatformService : IPlatformService
    {
        public StubPlatformService(bool isWin, bool isLinux, bool isMac)
        {
            IsWindows = isWin;
            IsLinux = isLinux;
            IsMacOS = isMac;
        }

        public bool IsWindows { get; }
        public bool IsLinux { get; }
        public bool IsMacOS { get; }
        public bool IsRunningInFlatpak => false;
        public string GetAppDataDirectory() => ".";
        public string GetConfigFilePath() => "./menu.json";
        public string GetLogsDirectory() => "./logs";
        public string GetRuntimeDirectory() => "./run";
        public (int X, int Y)? TryGetCursorPosition() => null;
        public bool TrySnapCursorTo(int x, int y) => false;
    }
}
