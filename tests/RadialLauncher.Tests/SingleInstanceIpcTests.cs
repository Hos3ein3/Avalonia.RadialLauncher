using Microsoft.Extensions.Logging.Abstractions;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Ipc;
using Xunit;

namespace RadialLauncher.Tests;

public sealed class SingleInstanceIpcTests
{
    [Theory]
    [InlineData(AppCommand.Show, "SHOW")]
    [InlineData(AppCommand.Manage, "MANAGE")]
    [InlineData(AppCommand.Help, "HELP")]
    public void CommandSerialization_RoundTrips(AppCommand command, string expectedWire)
    {
        var wire = SingleInstanceService.SerializeCommand(command);
        Assert.Equal(expectedWire, wire);
        Assert.True(SingleInstanceService.TryParseCommand(wire, out var parsed));
        Assert.Equal(command, parsed);
    }

    [Fact]
    public async Task PrimaryAndSecondary_ExchangeCommandsOverIpc()
    {
        var pipeName = $"RLT.{Guid.NewGuid():N}"[..12];
        var socketPath = Path.Combine(Path.GetTempPath(), $"rl-test-{Guid.NewGuid():N}.sock");
        var platform = new CurrentOsPlatformStub();

        var received = new List<AppCommand>();
        var tcs = new TaskCompletionSource();

        await using var primary = new SingleInstanceService(
            platform,
            NullLogger<SingleInstanceService>.Instance,
            pipeNameOverride: pipeName,
            unixSocketPathOverride: socketPath);

        var acquired = await primary.TryAcquirePrimaryAsync(cmd =>
        {
            received.Add(cmd);
            if (received.Count >= 2)
                tcs.TrySetResult();
            return Task.CompletedTask;
        });

        Assert.True(acquired);

        await using var secondary = new SingleInstanceService(
            platform,
            NullLogger<SingleInstanceService>.Instance,
            pipeNameOverride: pipeName,
            unixSocketPathOverride: socketPath);

        Assert.False(await secondary.TryAcquirePrimaryAsync(_ => Task.CompletedTask));
        Assert.True(await secondary.SendCommandToPrimaryAsync(AppCommand.Show));
        Assert.True(await secondary.SendCommandToPrimaryAsync(AppCommand.Manage));

        await Task.WhenAny(tcs.Task, Task.Delay(3000));
        Assert.Equal(new[] { AppCommand.Show, AppCommand.Manage }, received);
    }

    private sealed class CurrentOsPlatformStub : IPlatformService
    {
        public bool IsWindows => OperatingSystem.IsWindows();
        public bool IsLinux => OperatingSystem.IsLinux();
        public bool IsMacOS => OperatingSystem.IsMacOS();
        public bool IsRunningInFlatpak => false;
        public string GetAppDataDirectory() => Path.GetTempPath();
        public string GetConfigFilePath() => Path.Combine(Path.GetTempPath(), "menu.json");
        public string GetLogsDirectory() => Path.GetTempPath();
        public string GetRuntimeDirectory() => Path.GetTempPath();
        public (int X, int Y)? TryGetCursorPosition() => null;
        public bool TrySnapCursorTo(int x, int y) => false;
    }
}
