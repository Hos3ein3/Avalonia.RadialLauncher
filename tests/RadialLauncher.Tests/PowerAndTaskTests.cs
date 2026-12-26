using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public class PowerAndTaskTests
{
    private sealed class Plat(bool win, bool linux, bool mac) : IPlatformService
    {
        public bool IsWindows => win;
        public bool IsLinux => linux;
        public bool IsMacOS => mac;
        public bool IsRunningInFlatpak => false;
        public string GetAppDataDirectory() => Path.GetTempPath();
        public string GetConfigFilePath() => Path.Combine(Path.GetTempPath(), "menu.json");
        public string GetLogsDirectory() => Path.GetTempPath();
        public string GetRuntimeDirectory() => Path.GetTempPath();
        public (int X, int Y)? TryGetCursorPosition() => null;
        public bool TrySnapCursorTo(int x, int y) => false;
    }

    [Fact]
    public void TaskManagerEntriesActInPlaceAndNeverCloseTheMenu()
    {
        Assert.True(new MenuNode { AppDetails = new AppItemDetails { LaunchType = LaunchType.EndTask, Command = "" } }.KeepsMenuOpen());       // a number row
        Assert.True(new MenuNode { AppDetails = new AppItemDetails { LaunchType = LaunchType.EndTask, Command = "chrome|1,2" } }.KeepsMenuOpen()); // a program to end
        Assert.False(new MenuNode { AppDetails = new AppItemDetails { LaunchType = LaunchType.Executable, Command = "x" } }.KeepsMenuOpen());
        Assert.False(new MenuNode().KeepsMenuOpen());
    }

    [Fact]
    public void ShutdownAndRestartAreForcedSoTheyDoNotWaitForPrograms()
    {
        var win = new PowerMenuProvider(new Plat(true, false, false)).CreatePowerCategory();
        Assert.Equal("/s /f /t 0", win.Children.First(c => c.Name == "Shutdown").AppDetails!.Arguments);
        Assert.Equal("/r /f /t 0", win.Children.First(c => c.Name == "Restart").AppDetails!.Arguments);
        Assert.All(new[] { "Shutdown", "Restart" }, n => Assert.True(win.Children.First(c => c.Name == n).AppDetails!.RequireConfirmation));     // and they ask first

        var linux = new PowerMenuProvider(new Plat(false, true, false)).CreatePowerCategory();
        Assert.Equal("poweroff -i", linux.Children.First(c => c.Name == "Shutdown").AppDetails!.Arguments);     // -i: ignore inhibitors
        Assert.Equal("reboot -i", linux.Children.First(c => c.Name == "Restart").AppDetails!.Arguments);
        Assert.Contains(linux.Children, c => c.Name == "Restart into another OS");                                  // offered on Linux and Windows
        Assert.Contains(win.Children, c => c.Name == "Restart into another OS");
    }

    [Fact]
    public void AnotherOsIsOfferedOnAMacOnlyWhenOneIsInstalled()
    {
        Assert.False(PowerMenuProvider.HasOtherOsPartition("   1: Apple_APFS Container disk1  494 GB\n   2: Apple_APFS_Recovery  5 GB"));
        Assert.True(PowerMenuProvider.HasOtherOsPartition("   3: Microsoft Basic Data BOOTCAMP  120 GB disk0s3"));
        Assert.True(PowerMenuProvider.HasOtherOsPartition("   4: Linux Filesystem  60 GB"));
        Assert.False(PowerMenuProvider.HasOtherOsPartition(null));
    }

    [Fact]
    public void EachPowerActionAsksItsOwnQuestion()
    {
        Assert.Equal("Shut down now", PowerQuestions.For("Shutdown")!.ConfirmLabel);
        Assert.Contains("Shut the computer down", PowerQuestions.For("Shut Down")!.Text);
        Assert.Contains("start Windows", PowerQuestions.For("Restart into Windows")!.Text);
        Assert.Equal("Restart now", PowerQuestions.For("Restart into Fedora Linux")!.ConfirmLabel);
        Assert.Contains("firmware", PowerQuestions.For("Restart to firmware (UEFI) settings")!.Text);
        Assert.Null(PowerQuestions.For("Sleep"));
        Assert.Null(PowerQuestions.For("Browser"));
        Assert.False(new AppSettings().AskForProfileAtStartup);                                // the previous profile is used unless you ask
        Assert.True(new AppSettings { AskForProfileAtStartup = true }.Clone().AskForProfileAtStartup);
    }
}
