using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// The skeleton loading shimmer: a soft light band that sweeps across a placeholder, one sweep every 1.2 s. One timer drives all the
/// shimmering boxes on screen and stops by itself when there are none (or when the user asked for reduced motion: the box is then a still, dim fill).
/// </summary>
internal static class Switch2Shimmer
{
    public static TimeSpan Period => Switch2Animation.ShimmerPeriod;

    public static int ActiveCount => Switch2Animation.ShimmerCount;

    /// <summary>A rounded see-through box with the light band moving over it (see <see cref="Switch2Animation.Shimmer"/>).</summary>
    public static Border Create(double radius, bool motion) => Switch2Animation.Shimmer(radius, motion);
}
