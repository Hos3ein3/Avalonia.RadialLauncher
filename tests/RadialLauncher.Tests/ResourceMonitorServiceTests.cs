using RadialLauncher.Infrastructure.Monitoring;
using Xunit;

namespace RadialLauncher.Tests;

public class ResourceMonitorServiceTests
{
    [Fact]
    public async Task EachProgramAppearsInOnlyOneList()
    {
        using var monitor = new ResourceMonitorService();
        monitor.Sample();               // first pass only primes the CPU / network deltas
        await Task.Delay(1200);
        var snap = monitor.Sample();

        var all = snap.Gpu.Concat(snap.Network).Concat(snap.Cpu).Concat(snap.Ram).Select(p => p.Name).ToList();
        Assert.Equal(all.Count, all.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.True(snap.Cpu.Count <= 3 && snap.Ram.Count <= 3 && snap.Gpu.Count <= 3 && snap.Network.Count <= 3);
        Assert.NotEmpty(snap.Ram);      // there is always something using memory
    }

    [Fact]
    public void ProtectedSystemProgramsCannotBeEnded()
    {
        using var monitor = new ResourceMonitorService();
        Assert.Contains("system program", monitor.EndTask("launchd", [1]));
    }
}
