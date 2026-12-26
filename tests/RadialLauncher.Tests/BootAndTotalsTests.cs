using RadialLauncher.Infrastructure.Monitoring;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public class BootAndTotalsTests
{
    [Fact]
    public void EfiBootMgrOutputBecomesEntriesWithoutTheRunningOne()
    {
        const string output = """
            BootCurrent: 0001
            Timeout: 1 seconds
            BootOrder: 0001,0000,0003
            Boot0000* Windows Boot Manager	HD(1,GPT,7a3b,0x800,0x32000)/File(\EFI\Microsoft\Boot\bootmgfw.efi)WINDOWS
            Boot0001* Fedora	HD(1,GPT,7a3b,0x800,0x32000)/File(\EFI\fedora\shimx64.efi)
            Boot0003* UEFI: USB Flash Drive	PciRoot(0x0)/Pci(0x14,0x0)/USB(2,0)
            Boot0004* Bazzite	HD(1,GPT,7a3b,0x800,0x32000)/File(\EFI\bazzite\shimx64.efi)
            """;
        var list = PowerMenuProvider.ParseEfiBootMgr(output);
        Assert.Contains(list, e => e.Id == "0000" && e.Name == "Windows Boot Manager");
        Assert.Contains(list, e => e.Id == "0004" && e.Name == "Bazzite");
        Assert.DoesNotContain(list, e => e.Id == "0001");           // the OS running now
        Assert.DoesNotContain(list, e => e.Name.StartsWith("UEFI:"));
    }

    [Fact]
    public void BcdEditFirmwareOutputBecomesEntries()
    {
        const string output = "Firmware Boot Manager\r\n---------------------\r\nidentifier              {fwbootmgr}\r\ndisplayorder            {bootmgr}\r\n\r\n" +
                              "Firmware Application (101fffff)\r\n-------------------------------\r\nidentifier              {a1b2c3d4-0000-1111-2222-333344445555}\r\ndescription             Bazzite\r\n\r\n" +
                              "Firmware Application (101fffff)\r\n-------------------------------\r\nidentifier              {99999999-0000-1111-2222-333344445555}\r\ndescription             Windows Boot Manager\r\n";
        var list = PowerMenuProvider.ParseBcdFirmware(output);
        Assert.Equal(2, list.Count);
        Assert.Equal("Bazzite", list[0].Name);
        Assert.Equal("{a1b2c3d4-0000-1111-2222-333344445555}", list[0].Id);
    }

    [Fact]
    public void SystemMemoryReportsInstalledRamAndSampleHasTotals()
    {
        var (used, total) = ResourceMonitorService.SystemMemory();
        Assert.True(total > 0);
        Assert.InRange(used, 0, total);

        using var monitor = new ResourceMonitorService();
        monitor.Sample();
        var snap = monitor.Sample();
        Assert.NotNull(snap.Totals);
        Assert.InRange(snap.Totals!.CpuPercent, 0, 100);
        Assert.True(snap.Totals.RamTotalBytes > 0);
    }
}
