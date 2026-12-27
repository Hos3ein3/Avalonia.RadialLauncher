using RadialLauncher.Core.Interfaces;
using Avalonia.Media;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

/// <summary>
/// The light bar of each PlayStation controller, set from its own entry in Settings (static colour, rainbow, battery level, off).
/// Controllers are told apart by their identity, so two DualSense pads can wear two colours. It stays out of the way (does nothing) while
/// the controller mapper is on, because the mapper's profile then owns the light bar.
/// </summary>
public sealed class ControllerLightbarService
{
    private readonly Dictionary<string, (byte R, byte G, byte B)> _last = new(StringComparer.Ordinal);

    /// <summary>The colour a controller should show, or null when it should be left alone. <paramref name="seconds"/> drives the rainbow.</summary>
    public static (byte R, byte G, byte B)? ColorFor(ControllerIdentity id, int? batteryPercent, bool charging, double seconds)
    {
        switch (id.LightbarMode)
        {
            case LightbarMode.Static:
                return Color.TryParse(id.LightbarColorHex, out var c) ? (c.R, c.G, c.B) : ((byte)45, (byte)125, (byte)255);
            case LightbarMode.Off:
                return ((byte)0, (byte)0, (byte)0);
            case LightbarMode.Battery:
            {
                if (batteryPercent is not { } p || charging)
                    return ((byte)46, (byte)189, (byte)107);                                           // unknown or charging: green
                var t = Math.Clamp(p / 100.0, 0, 1);
                return t >= 0.5 ? Lerp((245, 197, 66), (46, 189, 107), (t - 0.5) * 2) : Lerp((229, 57, 63), (245, 197, 66), t * 2);
            }
            case LightbarMode.Rainbow:
                return Hsv((seconds * 60) % 360, 1, 1);
            default:
                return null;
        }
    }

    private static (byte, byte, byte) Lerp((int R, int G, int B) a, (int R, int G, int B) b, double t) =>
        ((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private static (byte, byte, byte) Hsv(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs((h / 60.0 % 2) - 1));
        var m = v - c;
        var (r, g, b) = h switch { < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x), < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x) };
        return ((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }

    public bool HasAnimated(AppSettings s) => s.Controllers.Any(c => c.LightbarMode == LightbarMode.Rainbow);

    /// <summary>Sets the light bar of every connected PlayStation controller that has a mode; only sends what changed.</summary>
    public void Apply(AppSettings settings, IGamepadInputService pads, IReadOnlyList<ControllerBatteryInfo> connected, double seconds)
    {
        if (settings.ControllerRemap.Enabled)
            return;
        foreach (var pad in connected)
        {
            var key = string.IsNullOrWhiteSpace(pad.Id) ? "slot:" + pad.Name + ":1" : pad.Id;
            if (settings.Controllers.FirstOrDefault(c => c.Id == key) is not { } id || !ControllerRoster.IsPlayStationPad(id.DeviceName))
                continue;
            if (ColorFor(id, pad.BatteryPercent, pad.IsCharging, seconds) is not { } color)
            {
                _last.Remove(key);
                continue;
            }

            if (_last.TryGetValue(key, out var before) && before == color)
                continue;
            if (pads.SetControllerLightbar(pad.Id, color.R, color.G, color.B))
                _last[key] = color;
        }
    }

    /// <summary>Forget what was sent, so the next <see cref="Apply"/> sends again (after a settings change).</summary>
    public void Reset() => _last.Clear();
}
