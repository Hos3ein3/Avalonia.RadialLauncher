using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace RadialLauncher.App.Views.XboxX;

/// <summary>
/// The skeleton loading shimmer: a soft light band that sweeps across a placeholder, one sweep every 1.2 s. One timer drives all the
/// shimmering boxes on screen and stops by itself when there are none (or when the user asked for reduced motion: the box is then a still, dim fill).
/// </summary>
internal static class XboxXShimmer
{
    public static TimeSpan Period => XboxXAnimation.ShimmerPeriod;

    public static int ActiveCount => XboxXAnimation.ShimmerCount;

    /// <summary>A rounded see-through box with the light band moving over it (see <see cref="XboxXAnimation.Shimmer"/>).</summary>
    public static Border Create(double radius, bool motion) => XboxXAnimation.Shimmer(radius, motion);
}
