using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.Infrastructure.Platform;

public sealed partial class BatteryStatusService : IBatteryStatusService
{
    private readonly IGamepadInputService _gamepad;

    public BatteryStatusService(IGamepadInputService gamepad)
    {
        _gamepad = gamepad;
    }

    public SystemBatterySnapshot GetStatus()
    {
        var (laptopPct, laptopCharging) = ReadLaptopBattery();
        var controllers = _gamepad.GetConnectedControllers();
        return new SystemBatterySnapshot(laptopPct, laptopCharging, controllers) { Peripherals = ReadPeripherals(controllers) };
    }

    /// <summary>Linux lists wireless mice, keyboards, headsets and pads as power supplies with scope "Device".</summary>
    public static IReadOnlyList<ControllerBatteryInfo> ReadPeripherals(IReadOnlyList<ControllerBatteryInfo> alreadyListed, string powerRoot = "/sys/class/power_supply")
    {
        var result = new List<ControllerBatteryInfo>();
        try
        {
            if (!Directory.Exists(powerRoot))
                return result;
            foreach (var dir in Directory.GetDirectories(powerRoot))
            {
                string Read(string f) { var p = Path.Combine(dir, f); return File.Exists(p) ? File.ReadAllText(p).Trim() : string.Empty; }
                if (!string.Equals(Read("scope"), "Device", StringComparison.OrdinalIgnoreCase))
                    continue;
                var name = Read("model_name");
                if (string.IsNullOrWhiteSpace(name))
                    name = Path.GetFileName(dir);
                if (alreadyListed.Any(c => c.Name.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(c.Name, StringComparison.OrdinalIgnoreCase)))
                    continue;                       // a game controller that is already in the controller list
                int? pct = int.TryParse(Read("capacity"), out var cap) ? Math.Clamp(cap, 0, 100) : null;
                var status = Read("status");
                result.Add(new ControllerBatteryInfo(name, pct, string.Equals(status, "Charging", StringComparison.OrdinalIgnoreCase)));
            }
        }
        catch { }
        return result;
    }

    private static (int? Percent, bool IsCharging) ReadLaptopBattery()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                if (GetSystemPowerStatus(out var status) && status.BatteryFlag != 128 && status.BatteryLifePercent <= 100)
                {
                    bool charging = status.ACLineStatus == 1 || (status.BatteryFlag & 8) != 0;
                    return (status.BatteryLifePercent, charging);
                }
            }
            else if (OperatingSystem.IsLinux())
            {
                const string powerRoot = "/sys/class/power_supply";
                if (Directory.Exists(powerRoot))
                {
                    // plugged in = any mains adapter reports online (AC, ACAD, ADP1 ... of type Mains / USB-C PD)
                    bool onMains = false;
                    foreach (var d in Directory.GetDirectories(powerRoot))
                    {
                        try
                        {
                            var typeFile = Path.Combine(d, "type");
                            var type = File.Exists(typeFile) ? File.ReadAllText(typeFile).Trim() : string.Empty;
                            var n = Path.GetFileName(d);
                            var isMains = type is "Mains" or "USB_PD" or "USB_DCP" or "USB_C" || n.StartsWith("AC", StringComparison.OrdinalIgnoreCase) || n.StartsWith("ADP", StringComparison.OrdinalIgnoreCase);
                            var onlineFile = Path.Combine(d, "online");
                            if (isMains && type != "Battery" && File.Exists(onlineFile) && File.ReadAllText(onlineFile).Trim() == "1")
                                onMains = true;
                        }
                        catch { }
                    }

                    foreach (var dir in Directory.GetDirectories(powerRoot, "BAT*"))
                    {
                        var capFile = Path.Combine(dir, "capacity");
                        if (!File.Exists(capFile)) continue;
                        if (int.TryParse(File.ReadAllText(capFile).Trim(), out var cap))
                        {
                            var statusFile = Path.Combine(dir, "status");
                            var statusText = File.Exists(statusFile) ? File.ReadAllText(statusFile).Trim() : string.Empty;
                            bool charging = onMains ||
                                            string.Equals(statusText, "Charging", StringComparison.OrdinalIgnoreCase) ||
                                            string.Equals(statusText, "Full", StringComparison.OrdinalIgnoreCase);
                            return (Math.Clamp(cap, 0, 100), charging);
                        }
                    }
                }
            }
            else if (OperatingSystem.IsMacOS())
            {
                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = "pmset",
                    Arguments = "-g batt",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (proc is not null)
                {
                    var output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(500);
                    var m = PmsetPercentRegex().Match(output);
                    if (m.Success && int.TryParse(m.Groups[1].Value, out var pct))
                    {
                        bool charging = output.Contains("AC Power", StringComparison.OrdinalIgnoreCase) &&
                                        !output.Contains("discharging", StringComparison.OrdinalIgnoreCase);
                        return (Math.Clamp(pct, 0, 100), charging);
                    }
                }
            }
        }
        catch
        {
            // Ignore battery read failures on desktops / unsupported hardware.
        }

        return (null, false);
    }

    [GeneratedRegex(@"(\d{1,3})%")]
    private static partial Regex PmsetPercentRegex();

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus lpSystemPowerStatus);
}
