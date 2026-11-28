using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

public enum RadialHitRegion
{
    Outside,
    Center,
    Slice
}

public readonly record struct RadialHitResult(RadialHitRegion Region, int SliceIndex, int RingIndex = 0);

public static class RadialLayoutCalculator
{
    public const int MaxItemsPerPage = 12;

    public static RingMetrics CalculateConcentricMetrics(
        double availableWidth,
        double availableHeight,
        int ringCount,
        double minHubRadius = 48.0,
        double uiScale = 1.0,
        bool shrinkToFit = true)
    {
        var safeRings = Math.Max(1, ringCount);
        var maxRadius = Math.Max(80.0, (Math.Min(availableWidth, availableHeight) / 2.0) - 24.0);

        var userScale = Math.Clamp(uiScale, 0.25, 4.0);
        var idealHub = 56.0 * userScale;
        var idealRingThickness = 88.0 * userScale;
        var ringGap = 4.0;

        var idealTotal = idealHub + (safeRings * idealRingThickness) + ((safeRings - 1) * ringGap);
        // shrinkToFit=false keeps every ring at its ideal size; the caller supplies enough room instead.
        var scale = shrinkToFit && idealTotal > maxRadius ? maxRadius / idealTotal : 1.0;
        if (!shrinkToFit)
            maxRadius = Math.Max(maxRadius, idealTotal);

        var hubRadius = Math.Max(minHubRadius * Math.Min(1.0, scale + 0.15), idealHub * scale);
        var remaining = Math.Max(40.0, maxRadius - hubRadius - ((safeRings - 1) * ringGap));
        var ringThickness = Math.Min(idealRingThickness * scale, remaining / safeRings);
        var totalOuter = hubRadius + (safeRings * ringThickness) + ((safeRings - 1) * ringGap);

        return new RingMetrics(hubRadius, ringThickness, totalOuter, scale * userScale);
    }

    public static RadialHitResult HitTestConcentric(
        double dx,
        double dy,
        double hubRadius,
        double ringThickness,
        double ringGap,
        IReadOnlyList<int> ringSliceCounts,
        double deadZoneRadius = 12.0)
    {
        var distance = Math.Sqrt((dx * dx) + (dy * dy));

        if (distance <= deadZoneRadius)
            return new RadialHitResult(RadialHitRegion.Outside, -1, -1);

        if (distance <= hubRadius)
            return new RadialHitResult(RadialHitRegion.Center, -1, -1);

        for (var ringIdx = 0; ringIdx < ringSliceCounts.Count; ringIdx++)
        {
            var rInner = hubRadius + (ringIdx * (ringThickness + ringGap));
            var rOuter = rInner + ringThickness;
            var hitUpper = ringIdx < ringSliceCounts.Count - 1 ? rOuter + ringGap : rOuter;
            if (distance >= rInner && distance <= hitUpper)
            {
                var count = ringSliceCounts[ringIdx];
                if (count <= 0)
                    return new RadialHitResult(RadialHitRegion.Outside, -1, ringIdx);

                if (count == 1)
                    return new RadialHitResult(RadialHitRegion.Slice, 0, ringIdx);

                var sweep = 360.0 / count;
                var firstStart = -90.0 - (sweep / 2.0);
                var angleDeg = Math.Atan2(dy, dx) * (180.0 / Math.PI);
                var relative = NormalizeAngle(angleDeg - firstStart);
                var sliceIndex = Math.Clamp((int)Math.Floor(relative / sweep), 0, count - 1);
                return new RadialHitResult(RadialHitRegion.Slice, sliceIndex, ringIdx);
            }
        }

        return new RadialHitResult(RadialHitRegion.Outside, -1, -1);
    }

    public static int ResolvePageSize(int? maxItemsPerPage) =>
        maxItemsPerPage is { } custom ? Math.Clamp(custom, 4, 16) : MaxItemsPerPage;

    public static int GetPageCount(int totalItems, int? maxItemsPerPage = null)
    {
        if (totalItems <= 0)
            return 1;

        var pageSize = ResolvePageSize(maxItemsPerPage);
        return (int)Math.Ceiling(totalItems / (double)pageSize);
    }

    public static IReadOnlyList<MenuNode> GetPageItems(IReadOnlyList<MenuNode> items, int pageIndex, int? maxItemsPerPage = null)
    {
        if (items.Count == 0)
            return Array.Empty<MenuNode>();

        var pageSize = ResolvePageSize(maxItemsPerPage);
        var pageCount = GetPageCount(items.Count, pageSize);
        var clampedPage = Math.Clamp(pageIndex, 0, pageCount - 1);
        return items
            .Skip(clampedPage * pageSize)
            .Take(pageSize)
            .ToList();
    }

    public static IReadOnlyList<SliceGeometryInfo> CalculateSlices(
        IReadOnlyList<MenuNode> allItems,
        int pageIndex = 0,
        int? maxItemsPerPage = null)
    {
        var pageSize = ResolvePageSize(maxItemsPerPage);
        var pageCount = GetPageCount(allItems.Count, pageSize);
        var clampedPage = Math.Clamp(pageIndex, 0, pageCount - 1);
        var pageItems = GetPageItems(allItems, clampedPage, pageSize);

        if (pageItems.Count == 0)
            return Array.Empty<SliceGeometryInfo>();

        var sweep = 360.0 / pageItems.Count;
        var firstStart = -90.0 - (sweep / 2.0);
        var result = new List<SliceGeometryInfo>(pageItems.Count);

        for (var i = 0; i < pageItems.Count; i++)
        {
            var start = firstStart + (i * sweep);
            var mid = start + (sweep / 2.0);
            var itemIndex = (clampedPage * pageSize) + i;

            result.Add(new SliceGeometryInfo(
                SliceIndex: i,
                ItemIndex: itemIndex,
                StartAngleDegrees: start,
                SweepAngleDegrees: sweep,
                MidAngleDegrees: mid,
                Node: pageItems[i]));
        }

        return result;
    }

    public static RadialHitResult HitTest(
        double dx,
        double dy,
        double innerRadius,
        double outerRadius,
        int sliceCount)
    {
        var distance = Math.Sqrt((dx * dx) + (dy * dy));

        if (distance <= innerRadius)
            return new RadialHitResult(RadialHitRegion.Center, -1);

        if (distance > outerRadius || sliceCount <= 0)
            return new RadialHitResult(RadialHitRegion.Outside, -1);

        if (sliceCount == 1)
            return new RadialHitResult(RadialHitRegion.Slice, 0);

        var sweep = 360.0 / sliceCount;
        var firstStart = -90.0 - (sweep / 2.0);
        var angleDeg = Math.Atan2(dy, dx) * (180.0 / Math.PI);
        var relative = NormalizeAngle(angleDeg - firstStart);
        var sliceIndex = (int)Math.Floor(relative / sweep);
        sliceIndex = Math.Clamp(sliceIndex, 0, sliceCount - 1);

        return new RadialHitResult(RadialHitRegion.Slice, sliceIndex);
    }

    private static double NormalizeAngle(double angle)
    {
        var result = angle % 360.0;
        return result < 0 ? result + 360.0 : result;
    }
}
