using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class DeviceInventoryService : IDeviceInventoryService
{
    private readonly IPlatformService _platform;
    private readonly ICommandAvailabilityChecker _commands;
    private readonly IGamepadInputService? _gamepad;
    private readonly IAudioDisplayService? _audio;

    public DeviceInventoryService(
        IPlatformService platform,
        ICommandAvailabilityChecker commands,
        IGamepadInputService? gamepad = null,
        IAudioDisplayService? audio = null)
    {
        _platform = platform;
        _commands = commands;
        _gamepad = gamepad;
        _audio = audio;
    }

    public bool SupportsVolumeControl =>
        _platform.IsMacOS || (_platform.IsLinux && _commands.IsCommandAvailable("pactl"));

    public async Task<IReadOnlyList<DeviceInfo>> GetDevicesAsync(CancellationToken cancellationToken = default)
    {
        var devices = new List<DeviceInfo>();
        try
        {
            if (_platform.IsLinux)
                await AddLinuxAsync(devices, cancellationToken).ConfigureAwait(false);
            else if (_platform.IsMacOS)
                await AddMacAsync(devices, cancellationToken).ConfigureAwait(false);
            else if (_platform.IsWindows)
                await AddWindowsAsync(devices, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Enumeration is best-effort; whatever was found so far is still shown.
        }

        try
        {
            foreach (var pad in _gamepad?.GetConnectedControllers() ?? Array.Empty<ControllerBatteryInfo>())
            {
                if (devices.Any(d => d.Kind == DeviceKind.Controller && d.Name.Equals(pad.Name, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var battery = pad.BatteryPercent is { } b ? $"Battery {b}%{(pad.IsCharging ? " (charging)" : string.Empty)}" : "Battery unknown";
                devices.Add(new DeviceInfo(DeviceKind.Controller, pad.Name, pad.Name, $"{battery} • input backend: {_gamepad?.ActiveBackendName}"));
            }
        }
        catch
        {
            // Controller polling failures should not hide the other devices.
        }

        return devices;
    }

    // ───────────────────────────── Linux ─────────────────────────────

    private async Task AddLinuxAsync(List<DeviceInfo> devices, CancellationToken ct)
    {
        if (_commands.IsCommandAvailable("pactl"))
        {
            var defaultSink = (await RunAsync("pactl", ["get-default-sink"], ct).ConfigureAwait(false)).Trim();
            var defaultSource = (await RunAsync("pactl", ["get-default-source"], ct).ConfigureAwait(false)).Trim();
            AddPulseDevices(devices, await RunAsync("pactl", ["list", "sinks"], ct).ConfigureAwait(false), DeviceKind.AudioOutput, defaultSink);
            AddPulseDevices(devices, await RunAsync("pactl", ["list", "sources"], ct).ConfigureAwait(false), DeviceKind.AudioInput, defaultSource);
        }

        try
        {
            const string path = "/proc/bus/input/devices";
            if (!File.Exists(path))
                return;

            foreach (var block in (await File.ReadAllTextAsync(path, ct).ConfigureAwait(false)).Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
            {
                var name = Regex.Match(block, "^N: Name=\"(.*)\"", RegexOptions.Multiline).Groups[1].Value;
                var handlers = Regex.Match(block, "^H: Handlers=(.*)$", RegexOptions.Multiline).Groups[1].Value;
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                var bus = Regex.Match(block, "Bus=([0-9a-fA-F]+)").Groups[1].Value;
                var connection = bus switch { "0003" => "USB", "0005" => "Bluetooth", "0011" => "Built-in (PS/2)", "0019" => "Built-in", _ => "Input" };

                if (handlers.Contains("js", StringComparison.Ordinal))
                    devices.Add(new DeviceInfo(DeviceKind.Controller, name, name, connection));
                else if (handlers.Contains("mouse", StringComparison.Ordinal))
                    devices.Add(new DeviceInfo(DeviceKind.Mouse, name, name, connection));
                else if (handlers.Contains("kbd", StringComparison.Ordinal) &&
                         !Regex.IsMatch(name, "Power Button|Sleep Button|Lid Switch|Video Bus|Consumer Control|System Control|Speaker|HDA|Mouse", RegexOptions.IgnoreCase))
                    devices.Add(new DeviceInfo(DeviceKind.Keyboard, name, name, connection));
            }
        }
        catch
        {
            // /proc may be restricted in sandboxes.
        }
    }

    private static void AddPulseDevices(List<DeviceInfo> devices, string text, DeviceKind kind, string defaultName)
    {
        string? name = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("Name:", StringComparison.Ordinal))
                name = line["Name:".Length..].Trim();
            else if (line.StartsWith("Description:", StringComparison.Ordinal) && name is not null)
            {
                if (!name.EndsWith(".monitor", StringComparison.Ordinal))
                    devices.Add(new DeviceInfo(kind, name, line["Description:".Length..].Trim(), name, name == defaultName));
                name = null;
            }
        }
    }

    // ───────────────────────────── macOS ─────────────────────────────

    private async Task AddMacAsync(List<DeviceInfo> devices, CancellationToken ct)
    {
        var json = await RunAsync("/usr/sbin/system_profiler", ["SPAudioDataType", "-json"], ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("SPAudioDataType", out var groups))
                {
                    foreach (var group in groups.EnumerateArray())
                    {
                        if (!group.TryGetProperty("_items", out var items))
                            continue;

                        foreach (var item in items.EnumerateArray())
                        {
                            var name = item.TryGetProperty("_name", out var n) ? n.GetString() : null;
                            if (string.IsNullOrWhiteSpace(name))
                                continue;

                            var transport = item.TryGetProperty("coreaudio_device_transport", out var t) ? Pretty(t.GetString()) : string.Empty;
                            if (item.TryGetProperty("coreaudio_output_source", out _) || item.TryGetProperty("coreaudio_device_output", out _))
                                devices.Add(new DeviceInfo(DeviceKind.AudioOutput, name, name, transport, Flag(item, "coreaudio_default_audio_output_device")));
                            if (item.TryGetProperty("coreaudio_input_source", out _) || item.TryGetProperty("coreaudio_device_input", out _))
                                devices.Add(new DeviceInfo(DeviceKind.AudioInput, name, name, transport, Flag(item, "coreaudio_default_audio_input_device")));
                        }
                    }
                }
            }
            catch
            {
                // Ignore malformed profiler output.
            }
        }

        // hidutil prints: VendorID ProductID LocationID UsagePage Usage RegistryID Transport Class Product UserClass Built-In
        var hid = await RunAsync("/usr/bin/hidutil", ["list"], ct).ConfigureAwait(false);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in hid.Split('\n'))
        {
            var tokens = raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 11 || !int.TryParse(tokens[3], out var page) || !int.TryParse(tokens[4], out var usage) || page != 1)
                continue;

            var product = string.Join(' ', tokens[8..^2]);
            if (string.IsNullOrWhiteSpace(product) || product == "(null)")
                continue;

            var detail = $"{tokens[6]}{(tokens[^1] == "1" ? " • built-in" : string.Empty)}";
            var kind = usage switch { 2 => DeviceKind.Mouse, 6 => DeviceKind.Keyboard, 4 or 5 => DeviceKind.Controller, _ => (DeviceKind?)null };
            if (kind is { } k && seen.Add($"{k}:{product}"))
                devices.Add(new DeviceInfo(k, product, product, detail));
        }
    }

    private static bool Flag(JsonElement item, string key) =>
        item.TryGetProperty(key, out var v) && string.Equals(v.GetString(), "spaudio_yes", StringComparison.OrdinalIgnoreCase);

    private static string Pretty(string? raw) =>
        string.IsNullOrWhiteSpace(raw) ? string.Empty : raw.Replace("coreaudio_device_type_", string.Empty).Replace("coreaudio_device_transport_", string.Empty).Replace('_', ' ');

    // ───────────────────────────── Windows ─────────────────────────────

    private async Task AddWindowsAsync(List<DeviceInfo> devices, CancellationToken ct)
    {
        await AddPnpAsync(devices, "AudioEndpoint", ct).ConfigureAwait(false);
        await AddPnpAsync(devices, "Mouse", ct).ConfigureAwait(false);
        await AddPnpAsync(devices, "Keyboard", ct).ConfigureAwait(false);
        await AddPnpAsync(devices, "HIDClass", ct).ConfigureAwait(false);
    }

    private async Task AddPnpAsync(List<DeviceInfo> devices, string pnpClass, CancellationToken ct)
    {
        var json = await RunAsync("powershell",
        [
            "-NoProfile", "-Command",
            $"Get-PnpDevice -Class {pnpClass} -PresentOnly | Select-Object FriendlyName,Status,InstanceId | ConvertTo-Json -Compress"
        ], ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(json))
            return;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var items = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : [doc.RootElement];
            foreach (var item in items)
            {
                var name = item.TryGetProperty("FriendlyName", out var n) ? n.GetString() : null;
                var id = item.TryGetProperty("InstanceId", out var i) ? i.GetString() ?? string.Empty : string.Empty;
                var status = item.TryGetProperty("Status", out var st) ? st.GetString() ?? string.Empty : string.Empty;
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                switch (pnpClass)
                {
                    case "AudioEndpoint":
                        var isInput = id.Contains("{0.0.1.", StringComparison.Ordinal);
                        devices.Add(new DeviceInfo(isInput ? DeviceKind.AudioInput : DeviceKind.AudioOutput, id, name, status));
                        break;
                    case "Mouse":
                        devices.Add(new DeviceInfo(DeviceKind.Mouse, id, name, status));
                        break;
                    case "Keyboard":
                        devices.Add(new DeviceInfo(DeviceKind.Keyboard, id, name, status));
                        break;
                    default:
                        if (Regex.IsMatch(name, "game|controller|gamepad|joystick|xbox|dualsense|dualshock|wireless controller", RegexOptions.IgnoreCase))
                            devices.Add(new DeviceInfo(DeviceKind.Controller, id, name, status));
                        break;
                }
            }
        }
        catch
        {
            // Ignore malformed PowerShell output.
        }
    }

    // ───────────────────────────── Changes ─────────────────────────────

    public async Task<LaunchResult> SetDefaultAudioDeviceAsync(DeviceKind kind, string id, CancellationToken cancellationToken = default)
    {
        if (kind is not (DeviceKind.AudioOutput or DeviceKind.AudioInput))
            return LaunchResult.Fail("Not an audio device.");

        var output = kind == DeviceKind.AudioOutput;
        if (_platform.IsLinux && _commands.IsCommandAvailable("pactl"))
        {
            await RunAsync("pactl", [output ? "set-default-sink" : "set-default-source", id], cancellationToken).ConfigureAwait(false);
            return LaunchResult.Ok();
        }

        if (_platform.IsMacOS && _commands.IsCommandAvailable("SwitchAudioSource"))
        {
            await RunAsync("SwitchAudioSource", ["-t", output ? "output" : "input", "-s", id], cancellationToken).ConfigureAwait(false);
            return LaunchResult.Ok();
        }

        var opened = OpenOsSettings(kind);
        return opened.Success
            ? LaunchResult.Fail("This OS has no built-in way to switch the default device from here; opened the sound settings instead" +
                                (_platform.IsMacOS ? " (install 'switchaudio-osx' to switch directly)." : "."))
            : opened;
    }

    public async Task<int?> GetOutputVolumeAsync(CancellationToken cancellationToken = default)
    {
        if (_platform.IsMacOS)
        {
            var text = await RunAsync("/usr/bin/osascript", ["-e", "output volume of (get volume settings)"], cancellationToken).ConfigureAwait(false);
            return int.TryParse(text.Trim(), out var v) ? v : null;
        }

        if (_platform.IsLinux && _commands.IsCommandAvailable("pactl"))
        {
            var text = await RunAsync("pactl", ["get-sink-volume", "@DEFAULT_SINK@"], cancellationToken).ConfigureAwait(false);
            var m = Regex.Match(text, @"(\d+)%");
            return m.Success ? int.Parse(m.Groups[1].Value) : null;
        }

        return null;
    }

    public async Task<LaunchResult> SetOutputVolumeAsync(int percent, CancellationToken cancellationToken = default)
    {
        percent = Math.Clamp(percent, 0, 100);
        if (_platform.IsMacOS)
        {
            await RunAsync("/usr/bin/osascript", ["-e", $"set volume output volume {percent}"], cancellationToken).ConfigureAwait(false);
            return LaunchResult.Ok();
        }

        if (_platform.IsLinux && _commands.IsCommandAvailable("pactl"))
        {
            await RunAsync("pactl", ["set-sink-volume", "@DEFAULT_SINK@", $"{percent}%"], cancellationToken).ConfigureAwait(false);
            return LaunchResult.Ok();
        }

        return LaunchResult.Fail("Volume control is not available on this OS.");
    }

    public Task<LaunchResult> ToggleMicMuteAsync(CancellationToken cancellationToken = default) =>
        _audio is null
            ? Task.FromResult(LaunchResult.Fail("Audio service unavailable."))
            : _audio.ExecuteAudioActionAsync("mic:toggle", cancellationToken);

    public LaunchResult OpenOsSettings(DeviceKind kind)
    {
        try
        {
            if (_platform.IsWindows)
            {
                var uri = kind switch
                {
                    DeviceKind.AudioOutput or DeviceKind.AudioInput => "ms-settings:sound",
                    DeviceKind.Display => "ms-settings:display",
                    DeviceKind.Mouse => "ms-settings:mousetouchpad",
                    DeviceKind.Keyboard => "ms-settings:typing",
                    _ => "ms-settings:bluetooth"
                };
                Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
                return LaunchResult.Ok();
            }

            if (_platform.IsMacOS)
            {
                var uri = kind switch
                {
                    DeviceKind.AudioOutput or DeviceKind.AudioInput => "x-apple.systempreferences:com.apple.Sound-Settings.extension",
                    DeviceKind.Display => "x-apple.systempreferences:com.apple.Displays-Settings.extension",
                    DeviceKind.Mouse => "x-apple.systempreferences:com.apple.Mouse-Settings.extension",
                    DeviceKind.Keyboard => "x-apple.systempreferences:com.apple.Keyboard-Settings.extension",
                    _ => "x-apple.systempreferences:com.apple.Bluetooth-Settings.extension"
                };
                Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
                return LaunchResult.Ok();
            }

            var gnomePanel = kind switch
            {
                DeviceKind.AudioOutput or DeviceKind.AudioInput => "sound",
                DeviceKind.Display => "display",
                DeviceKind.Mouse => "mouse",
                DeviceKind.Keyboard => "keyboard",
                _ => "bluetooth"
            };
            var kcm = kind switch
            {
                DeviceKind.AudioOutput or DeviceKind.AudioInput => "kcm_pulseaudio",
                DeviceKind.Display => "kcm_kscreen",
                DeviceKind.Mouse => "kcm_mouse",
                DeviceKind.Keyboard => "kcm_keyboard",
                _ => "kcm_bluetooth"
            };

            if (_commands.IsCommandAvailable("systemsettings"))
                return Start("systemsettings", kcm);
            if (_commands.IsCommandAvailable("gnome-control-center"))
                return Start("gnome-control-center", gnomePanel);
            return LaunchResult.Fail("No system settings application found.");
        }
        catch (Exception ex)
        {
            return LaunchResult.Fail($"Could not open settings: {ex.Message}");
        }
    }

    private static LaunchResult Start(string bin, string arg)
    {
        var psi = new ProcessStartInfo { FileName = bin, UseShellExecute = false };
        psi.ArgumentList.Add(arg);
        Process.Start(psi);
        return LaunchResult.Ok();
    }

    private static async Task<string> RunAsync(string file, string[] args, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = file,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var a in args)
                psi.ArgumentList.Add(a);

            using var proc = Process.Start(psi);
            if (proc is null)
                return string.Empty;

            var text = await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false);
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return text;
        }
        catch
        {
            return string.Empty;
        }
    }
}
