using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace RadialLauncher.App.Views.XboxOne;

/// <summary>
/// The skeleton loading shimmer: a soft light band that sweeps across a placeholder, one sweep every 1.2 s. One timer drives all the
/// shimmering boxes on screen and stops by itself when there are none (or when the user asked for reduced motion: the box is then a still, dim fill).
/// </summary>
internal static class XboxOneShimmer
{
    public static TimeSpan Period => XboxOneAnimation.ShimmerPeriod;

    public static int ActiveCount => XboxOneAnimation.ShimmerCount;

    /// <summary>A rounded see-through box with the light band moving over it (see <see cref="XboxOneAnimation.Shimmer"/>).</summary>
    public static Border Create(double radius, bool motion) => XboxOneAnimation.Shimmer(radius, motion);
}
