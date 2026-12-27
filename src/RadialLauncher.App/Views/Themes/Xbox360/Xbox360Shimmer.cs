using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace RadialLauncher.App.Views.Xbox360;

/// <summary>
/// The skeleton loading shimmer: a soft light band that sweeps across a placeholder, one sweep every 1.2 s. One timer drives all the
/// shimmering boxes on screen and stops by itself when there are none (or when the user asked for reduced motion: the box is then a still, dim fill).
/// </summary>
internal static class Xbox360Shimmer
{
    public static TimeSpan Period => Xbox360Animation.ShimmerPeriod;

    public static int ActiveCount => Xbox360Animation.ShimmerCount;

    /// <summary>A rounded see-through box with the light band moving over it (see <see cref="Xbox360Animation.Shimmer"/>).</summary>
    public static Border Create(double radius, bool motion) => Xbox360Animation.Shimmer(radius, motion);
}
