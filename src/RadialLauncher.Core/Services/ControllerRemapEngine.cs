using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

/// <summary>
/// Turns controller readings into keyboard and mouse output following a <see cref="ControllerRemapProfile"/>:
/// button remaps (with turbo, toggle, shift layer and key combinations), stick modes (mouse, WASD, arrows, scroll) with dead zone and
/// response curve, and triggers as buttons. It has no UI and no platform code, so it is unit-tested with a fake output.
/// </summary>
public sealed class ControllerRemapEngine
{
    private readonly ISyntheticInputService _out;
    private ControllerRemapProfile _profile = new();

    // what each virtual button is currently holding down
    private readonly Dictionary<string, Held> _held = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _prevPressed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _toggleLatched = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _stickKeysDown = new(StringComparer.OrdinalIgnoreCase);
    private double _mouseRemX, _mouseRemY, _wheelRem;
    private double _clock;

    /// <summary>Raised for NextProfile / PreviousProfile bindings: +1 or -1.</summary>
    public event Action<int>? ProfileStep;

    private sealed class Held
    {
        public RemapBinding Binding = new();
        public bool Down;
        public double NextPulseAt;
        public double WheelNextAt;
    }

    public ControllerRemapProfile Profile
    {
        get => _profile;
        set
        {
            if (ReferenceEquals(value, _profile))
                return;
            ReleaseAll();
            _profile = value;
        }
    }

    public void ReleaseAll()
    {
        foreach (var kv in _held.ToList())
            if (kv.Value.Down)
                Apply(kv.Value.Binding, down: false);
        _held.Clear();
        _prevPressed.Clear();
        _toggleLatched.Clear();
        foreach (var k in _stickKeysDown.ToList())
            _out.KeyEvent(k, false);
        _stickKeysDown.Clear();
        _mouseRemX = _mouseRemY = _wheelRem = 0;
    }

    public ControllerRemapEngine(ISyntheticInputService output) => _out = output;

    // ── response curves ──────────────────────────────────────────────────────

    public static double Curve(ResponseCurve curve, double x)
    {
        x = Math.Clamp(x, 0, 1);
        return curve switch
        {
            ResponseCurve.EnhancedPrecision => x < 0.5 ? x * 0.6 : 0.3 + ((x - 0.5) * 1.4),
            ResponseCurve.Quadratic => x * x,
            ResponseCurve.Cubic => x * x * x,
            ResponseCurve.EaseOut => 1 - ((1 - x) * (1 - x)),
            _ => x
        };
    }

    /// <summary>Radial dead zone: inside it nothing; outside it the rest of the travel is stretched to 0..1 and shaped by the curve.</summary>
    public static (double X, double Y) ShapeStick(double x, double y, StickRemap s)
    {
        var m = Math.Sqrt((x * x) + (y * y));
        var dz = Math.Clamp(s.DeadZonePercent, 0, 90) / 100.0;
        if (m <= dz || m < 1e-6)
            return (0, 0);
        var scaled = Math.Min(1.0, (m - dz) / (1 - dz));
        var k = Curve(s.Curve, scaled) / m;
        var ox = x * k * (s.InvertX ? -1 : 1);
        var oy = y * k * (s.InvertY ? -1 : 1);
        return (ox, oy);
    }

    // ── main entry ───────────────────────────────────────────────────────────

    /// <param name="dt">Seconds since the previous call.</param>
    public void Process(GamepadSnapshot s, double dt)
    {
        dt = Math.Clamp(dt, 0.0005, 0.25);
        _clock += dt;
        var p = _profile;

        var pressed = new HashSet<string>(s.Buttons, StringComparer.OrdinalIgnoreCase);
        var thr = Math.Clamp(p.TriggerThresholdPercent, 5, 95) / 100.0;
        if (s.LT >= thr) pressed.Add("LT");
        if (s.RT >= thr) pressed.Add("RT");
        AddStickDirections(pressed, "LStick", s.LX, s.LY);
        AddStickDirections(pressed, "RStick", s.RX, s.RY);

        var shift = !string.IsNullOrWhiteSpace(p.ShiftButton) && pressed.Contains(p.ShiftButton);
        var layer = shift ? p.ShiftButtons : p.Buttons;

        var names = new HashSet<string>(pressed, StringComparer.OrdinalIgnoreCase);
        foreach (var k in _prevPressed.Keys) names.Add(k);
        foreach (var k in _held.Keys) names.Add(k);

        foreach (var name in names)
        {
            var isDown = pressed.Contains(name);
            var wasDown = _prevPressed.TryGetValue(name, out var pd) && pd;
            // The shift button itself never sends anything while it switches layers.
            var isShiftButton = shift && string.Equals(name, p.ShiftButton, StringComparison.OrdinalIgnoreCase);

            if (isDown && !wasDown && !isShiftButton)
            {
                if (layer.TryGetValue(name, out var b) && !b.IsDefault)
                    Press(name, b);
            }
            else if (!isDown && wasDown)
            {
                Release(name);
            }
            else if (isDown && _held.TryGetValue(name, out var h))
            {
                Hold(h);
            }

            _prevPressed[name] = isDown;
        }

        foreach (var gone in _prevPressed.Where(kv => !kv.Value && !_held.ContainsKey(kv.Key)).Select(kv => kv.Key).ToList())
            _prevPressed.Remove(gone);

        // The shift layer changed while buttons are held: drop what the old layer holds.
        // (A held button keeps its output until released, which is what DS4Windows does as well.)

        Stick(p.LeftStick, s.LX, s.LY, "LStick", dt, p);
        Stick(p.RightStick, s.RX, s.RY, "RStick", dt, p);
    }

    private static void AddStickDirections(HashSet<string> pressed, string prefix, double x, double y)
    {
        const double t = 0.55;
        if (y < -t) pressed.Add(prefix + "Up");
        if (y > t) pressed.Add(prefix + "Down");
        if (x < -t) pressed.Add(prefix + "Left");
        if (x > t) pressed.Add(prefix + "Right");
    }

    // ── buttons ──────────────────────────────────────────────────────────────

    private void Press(string name, RemapBinding b)
    {
        switch (b.Output)
        {
            case RemapOutput.Disabled:
                return;
            case RemapOutput.NextProfile:
                ProfileStep?.Invoke(+1);
                return;
            case RemapOutput.PreviousProfile:
                ProfileStep?.Invoke(-1);
                return;
        }

        if (b.Toggle)
        {
            var latched = _toggleLatched.TryGetValue(name, out var l) && l;
            _toggleLatched[name] = !latched;
            if (latched)
            {
                // second press releases
                if (_held.TryGetValue(name, out var oldHeld) && oldHeld.Down)
                    Apply(oldHeld.Binding, false);
                _held.Remove(name);
                return;
            }
        }

        var h = new Held { Binding = b.Clone(), Down = true, NextPulseAt = _clock + (1.0 / Math.Max(1, b.TurboPerSecond)) / 2 };
        _held[name] = h;
        Apply(b, true);
        if (b.Output is RemapOutput.WheelUp or RemapOutput.WheelDown)
            h.WheelNextAt = _clock + 0.4;
    }

    private void Release(string name)
    {
        if (!_held.TryGetValue(name, out var h))
            return;
        if (h.Binding.Toggle && _toggleLatched.TryGetValue(name, out var l) && l)
            return;                       // toggled on: stays held until the next press
        if (h.Down)
            Apply(h.Binding, false);
        _held.Remove(name);
    }

    private void Hold(Held h)
    {
        var b = h.Binding;
        if (b.Output is RemapOutput.WheelUp or RemapOutput.WheelDown)
        {
            if (_clock >= h.WheelNextAt)
            {
                Apply(b, true);
                h.WheelNextAt = _clock + 0.1;
            }
            return;
        }

        if (!b.Turbo || b.Toggle)
            return;
        if (_clock >= h.NextPulseAt)
        {
            h.Down = !h.Down;
            Apply(b, h.Down);
            h.NextPulseAt = _clock + (1.0 / Math.Max(1, b.TurboPerSecond)) / 2;
        }
    }

    private void Apply(RemapBinding b, bool down)
    {
        switch (b.Output)
        {
            case RemapOutput.Key:
                KeyCombo(b.Key, down);
                break;
            case RemapOutput.MouseLeft: _out.MouseButtonEx(0, down); break;
            case RemapOutput.MouseRight: _out.MouseButtonEx(1, down); break;
            case RemapOutput.MouseMiddle: _out.MouseButtonEx(2, down); break;
            case RemapOutput.WheelUp: if (down) _out.MouseWheel(1); break;
            case RemapOutput.WheelDown: if (down) _out.MouseWheel(-1); break;
        }
    }

    private void KeyCombo(string combo, bool down)
    {
        if (string.IsNullOrWhiteSpace(combo))
            return;
        var parts = combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            parts = new[] { combo.Trim() };       // the "+" key itself
        if (down)
            foreach (var k in parts) _out.KeyEvent(k, true);
        else
            foreach (var k in parts.Reverse()) _out.KeyEvent(k, false);
    }

    // ── sticks ───────────────────────────────────────────────────────────────

    private void Stick(StickRemap cfg, double x, double y, string prefix, double dt, ControllerRemapProfile p)
    {
        switch (cfg.Mode)
        {
            case StickMode.Mouse:
            {
                var (ox, oy) = ShapeStick(x, y, cfg);
                var speed = p.MouseSpeedPixelsPerSecond * (cfg.SensitivityPercent / 100.0);
                _mouseRemX += ox * speed * dt;
                _mouseRemY += oy * speed * dt;
                var ix = (int)Math.Truncate(_mouseRemX);
                var iy = (int)Math.Truncate(_mouseRemY);
                if (ix != 0 || iy != 0)
                {
                    _mouseRemX -= ix;
                    _mouseRemY -= iy;
                    _out.MoveMouseRelative(ix, iy);
                }
                break;
            }
            case StickMode.Scroll:
            {
                var (_, oy) = ShapeStick(x, y, cfg);
                _wheelRem += -oy * 12 * (cfg.SensitivityPercent / 100.0) * dt;      // up to ~12 notches per second
                var notches = (int)Math.Truncate(_wheelRem);
                if (notches != 0)
                {
                    _wheelRem -= notches;
                    _out.MouseWheel(notches);
                }
                break;
            }
            case StickMode.Wasd:
                Directions(cfg, x, y, "W", "S", "A", "D", prefix);
                break;
            case StickMode.Arrows:
                Directions(cfg, x, y, "Up", "Down", "Left", "Right", prefix);
                break;
            default:
                // Default / Disabled: make sure no key stays down from an earlier mode.
                ReleaseStickKeys(prefix);
                break;
        }
    }

    private void Directions(StickRemap cfg, double x, double y, string up, string down, string left, string right, string prefix)
    {
        var (ox, oy) = ShapeStick(x, y, cfg);
        SetKey(prefix + up, up, oy < -0.35);
        SetKey(prefix + down, down, oy > 0.35);
        SetKey(prefix + left, left, ox < -0.35);
        SetKey(prefix + right, right, ox > 0.35);
    }

    private void SetKey(string id, string key, bool on)
    {
        var has = _stickKeysDown.Contains(id + "|" + key);
        if (on && !has)
        {
            _stickKeysDown.Add(id + "|" + key);
            _out.KeyEvent(key, true);
        }
        else if (!on && has)
        {
            _stickKeysDown.Remove(id + "|" + key);
            _out.KeyEvent(key, false);
        }
    }

    private void ReleaseStickKeys(string prefix)
    {
        foreach (var id in _stickKeysDown.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            _stickKeysDown.Remove(id);
            _out.KeyEvent(id[(id.IndexOf('|') + 1)..], false);
        }
    }
}
