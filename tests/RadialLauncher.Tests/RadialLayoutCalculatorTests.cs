using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using Xunit;

namespace RadialLauncher.Tests;

public sealed class RadialLayoutCalculatorTests
{
    private static List<MenuNode> CreateNodes(int count) =>
        Enumerable.Range(1, count)
            .Select(i => new MenuNode { Name = $"Item {i}", Type = MenuNodeType.App })
            .ToList();

    [Theory]
    [InlineData(1, 360.0)]
    [InlineData(2, 180.0)]
    [InlineData(4, 90.0)]
    [InlineData(6, 60.0)]
    [InlineData(12, 30.0)]
    public void CalculateSlices_DividesCircleEvenly(int count, double expectedSweep)
    {
        var nodes = CreateNodes(count);
        var slices = RadialLayoutCalculator.CalculateSlices(nodes, pageIndex: 0);

        Assert.Equal(count, slices.Count);
        Assert.All(slices, s => Assert.Equal(expectedSweep, s.SweepAngleDegrees, precision: 5));
        Assert.Equal(360.0, slices.Sum(s => s.SweepAngleDegrees), precision: 5);
    }

    [Fact]
    public void Pagination_SplitsAfter12Items()
    {
        var nodes = CreateNodes(15);

        Assert.Equal(2, RadialLayoutCalculator.GetPageCount(nodes.Count));
        var page0 = RadialLayoutCalculator.CalculateSlices(nodes, pageIndex: 0);
        var page1 = RadialLayoutCalculator.CalculateSlices(nodes, pageIndex: 1);

        Assert.Equal(12, page0.Count);
        Assert.Equal(3, page1.Count);
        Assert.Equal("Item 13", page1[0].Node.Name);
        Assert.Equal(12, page1[0].ItemIndex);
    }

    [Fact]
    public void HitTest_IdentifiesCenterOutsideAndSlices()
    {
        var centerHit = RadialLayoutCalculator.HitTest(0, 0, innerRadius: 50, outerRadius: 200, sliceCount: 4);
        Assert.Equal(RadialHitRegion.Center, centerHit.Region);

        var outsideHit = RadialLayoutCalculator.HitTest(210, 0, innerRadius: 50, outerRadius: 200, sliceCount: 4);
        Assert.Equal(RadialHitRegion.Outside, outsideHit.Region);

        // Top (-Y) should hit slice 0
        var topHit = RadialLayoutCalculator.HitTest(0, -120, innerRadius: 50, outerRadius: 200, sliceCount: 4);
        Assert.Equal(RadialHitRegion.Slice, topHit.Region);
        Assert.Equal(0, topHit.SliceIndex);

        // Right (+X) should hit slice 1
        var rightHit = RadialLayoutCalculator.HitTest(120, 0, innerRadius: 50, outerRadius: 200, sliceCount: 4);
        Assert.Equal(RadialHitRegion.Slice, rightHit.Region);
        Assert.Equal(1, rightHit.SliceIndex);
    }
}
