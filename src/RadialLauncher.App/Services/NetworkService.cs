using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using RadialLauncher.App.Services;

namespace RadialLauncher.App.Services;

public sealed record NetworkAdapterInfo(string Name, string Kind, bool IsUp, string? Address, long SpeedMbps);

public sealed record WifiNetwork(string Name, int? SignalPercent, string? Security, bool Connected);

/// <summary>
/// What the quick settings of a theme need to show and manage the network, whichever theme asks: the adapters and their state, a
/// connection test, the Wi-Fi networks around (best effort: it asks the operating system's own tool) with connecting to a saved network,
/// and a shortcut to the system's network settings. Everything that can fail returns a short message instead of throwing.
/// </summary>
public sealed class NetworkService
{
    public IReadOnlyList<NetworkAdapterInfo> Adapters()
    {
        var list = new List<NetworkAdapterInfo>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;
                var kind = nic.NetworkInterfaceType switch
                {
                    NetworkInterfaceType.Wireless80211 => "Wi-Fi",
                    NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT => "Ethernet",
                    _ => nic.NetworkInterfaceType.ToString()
                };
                string? address = null;
                try
                {
                    address = nic.GetIPProperties().UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
                }
                catch { }

                var up = nic.OperationalStatus == OperationalStatus.Up;
                long speed = 0;
                try { speed = up ? nic.Speed / 1_000_000 : 0; } catch { }
                // virtual adapters of VPNs, containers and VMs are noise on a couch screen
                if (!up && address is null && kind is not ("Wi-Fi" or "Ethernet"))
                    continue;
                list.Add(new NetworkAdapterInfo(nic.Name, kind, up, address, speed));
            }
        }
        catch
        {
            // the system would not tell
        }

        return list.OrderByDescending(a => a.IsUp).ThenBy(a => a.Kind).ToList();
    }

    public static string Describe(NetworkAdapterInfo a) =>
        a.IsUp
            ? $"{a.Name} · {a.Kind} · connected{(a.Address is { Length: > 0 } ip ? " · " + ip : string.Empty)}{(a.SpeedMbps > 0 ? $" · {a.SpeedMbps} Mbps" : string.Empty)}"
            : $"{a.Name} · {a.Kind} · not connected";

    /// <summary>Asks a tiny public connectivity page whether the internet answers.</summary>
    public async Task<string> TestAsync(CancellationToken ct = default)
    {
        try
        {
            var http = RadialLauncher.Infrastructure.Http.HttpFactory.Create(null, TimeSpan.FromSeconds(6));
            var watch = Stopwatch.StartNew();
            using var response = await http.GetAsync("http://connectivitycheck.gstatic.com/generate_204", ct).ConfigureAwait(false);
            watch.Stop();
            return response.IsSuccessStatusCode
                ? $"Online · answered in {watch.ElapsedMilliseconds} ms"
                : $"A network answered, but the internet did not ({(int)response.StatusCode})";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return "Offline · the internet did not answer";
        }
    }

    // ── Wi-Fi ───────────────────────────────────────────────────────────────

    /// <summary>The Wi-Fi networks around, strongest first. Windows (netsh), Linux (nmcli) and macOS (saved networks only).</summary>
    public async Task<IReadOnlyList<WifiNetwork>> ScanWifiAsync(CancellationToken ct = default)
    {
        string output;
        if (OperatingSystem.IsWindows())
            return ParseNetsh(await RunAsync("netsh", "wlan show networks mode=bssid", ct).ConfigureAwait(false));
        if (OperatingSystem.IsLinux())
        {
            output = await RunAsync("nmcli", "-t -f IN-USE,SSID,SIGNAL,SECURITY dev wifi list --rescan auto", ct).ConfigureAwait(false);
            return ParseNmcli(output);
        }

        if (OperatingSystem.IsMacOS() && await MacWifiDeviceAsync(ct).ConfigureAwait(false) is { } device)
        {
            output = await RunAsync("networksetup", $"-listpreferredwirelessnetworksatindex {device}", ct).ConfigureAwait(false);
            return output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(l => !l.StartsWith("Preferred networks", StringComparison.OrdinalIgnoreCase) && !l.StartsWith("Error", StringComparison.OrdinalIgnoreCase))
                .Select(l => new WifiNetwork(l, null, "saved", false)).ToList();
        }

        return Array.Empty<WifiNetwork>();
    }

    /// <summary>Connects to a network the computer already knows (its password is saved). A new one needs the system's own network settings.</summary>
    public async Task<string> ConnectWifiAsync(string name, CancellationToken ct = default)
    {
        string result;
        if (OperatingSystem.IsWindows())
            result = await RunAsync("netsh", $"wlan connect name=\"{name}\"", ct).ConfigureAwait(false);
        else if (OperatingSystem.IsLinux())
            result = await RunAsync("nmcli", $"dev wifi connect \"{name}\"", ct).ConfigureAwait(false);
        else if (OperatingSystem.IsMacOS() && await MacWifiDeviceAsync(ct).ConfigureAwait(false) is { } device)
            result = await RunAsync("networksetup", $"-setairportnetwork {device} \"{name}\"", ct).ConfigureAwait(false);
        else
            return "Connecting is not available here. Use the system's network settings.";

        var first = result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return string.IsNullOrWhiteSpace(first)
            ? $"Asked the system to connect to {name}."
            : first.Contains("successfully", StringComparison.OrdinalIgnoreCase) || first.Contains("activated", StringComparison.OrdinalIgnoreCase)
                ? $"Connected to {name}."
                : first;
    }

    /// <summary>Whether the Wi-Fi radio is on (Linux, macOS); null when the system cannot say (Windows) or there is no Wi-Fi.</summary>
    public async Task<bool?> GetWifiPowerAsync(CancellationToken ct = default)
    {
        if (OperatingSystem.IsLinux())
        {
            var text = (await RunAsync("nmcli", "radio wifi", ct).ConfigureAwait(false)).Trim();
            return text.Equals("enabled", StringComparison.OrdinalIgnoreCase) ? true : text.Equals("disabled", StringComparison.OrdinalIgnoreCase) ? false : null;
        }

        if (OperatingSystem.IsMacOS() && await MacWifiDeviceAsync(ct).ConfigureAwait(false) is { } device)
        {
            var text = await RunAsync("networksetup", $"-getairportpower {device}", ct).ConfigureAwait(false);
            return text.Contains(": On", StringComparison.OrdinalIgnoreCase) ? true : text.Contains(": Off", StringComparison.OrdinalIgnoreCase) ? false : null;
        }

        return null;
    }

    /// <summary>Wi-Fi on or off (Linux and macOS; Windows has no such command, so the system's settings open instead).</summary>
    public async Task<string> SetWifiPowerAsync(bool on, CancellationToken ct = default)
    {
        if (OperatingSystem.IsLinux())
        {
            await RunAsync("nmcli", $"radio wifi {(on ? "on" : "off")}", ct).ConfigureAwait(false);
            return on ? "Wi-Fi is on." : "Wi-Fi is off.";
        }

        if (OperatingSystem.IsMacOS() && await MacWifiDeviceAsync(ct).ConfigureAwait(false) is { } device)
        {
            await RunAsync("networksetup", $"-setairportpower {device} {(on ? "on" : "off")}", ct).ConfigureAwait(false);
            return on ? "Wi-Fi is on." : "Wi-Fi is off.";
        }

        OpenSystemSettings();
        return "Windows changes Wi-Fi in its own settings: they opened.";
    }

    public void OpenSystemSettings()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo("ms-settings:network") { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS())
                Process.Start(new ProcessStartInfo("open", "x-apple.systempreferences:com.apple.Network-Settings.extension") { UseShellExecute = false });
            else if (!TryStart("nm-connection-editor") && !TryStart("gnome-control-center", "network") && !TryStart("systemsettings", "kcm_networkmanagement"))
                TryStart("xdg-open", "https://localhost");
        }
        catch
        {
            // nothing to open
        }
    }

    private static bool TryStart(string file, string args = "")
    {
        try
        {
            Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true });
            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task<string?> MacWifiDeviceAsync(CancellationToken ct)
    {
        var ports = await RunAsync("networksetup", "-listallhardwareports", ct).ConfigureAwait(false);
        var lines = ports.Split('\n');
        for (var i = 0; i < lines.Length - 1; i++)
            if (lines[i].Contains("Wi-Fi", StringComparison.OrdinalIgnoreCase) && lines[i + 1].StartsWith("Device:", StringComparison.OrdinalIgnoreCase))
                return lines[i + 1]["Device:".Length..].Trim();
        return null;
    }

    private static async Task<string> RunAsync(string file, string args, CancellationToken ct)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(file, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true });
            if (p is null)
                return string.Empty;
            var read = p.StandardOutput.ReadToEndAsync(ct);
            var err = p.StandardError.ReadToEndAsync(ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            try { await p.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { try { p.Kill(); } catch { } }
            var text = await read.ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? await err.ConfigureAwait(false) : text;
        }
        catch
        {
            return string.Empty;
        }
    }

    // ── parsing (the tools print for people; kept apart so it can be tested) ──

    /// <summary>"netsh wlan show networks mode=bssid": SSID n : name … Authentication : … Signal : 78%.</summary>
    public static IReadOnlyList<WifiNetwork> ParseNetsh(string text)
    {
        var result = new List<WifiNetwork>();
        string? name = null, security = null;
        int? signal = null;
        void Flush()
        {
            if (!string.IsNullOrWhiteSpace(name) && result.All(n => n.Name != name))
                result.Add(new WifiNetwork(name!, signal, security, false));
            name = security = null;
            signal = null;
        }

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var colon = line.IndexOf(':');
            if (colon < 0)
                continue;
            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            if (key.StartsWith("SSID ", StringComparison.OrdinalIgnoreCase) && !key.StartsWith("SSID name", StringComparison.OrdinalIgnoreCase))
            {
                Flush();
                name = value;
            }
            else if (key.Equals("Authentication", StringComparison.OrdinalIgnoreCase))
                security = value;
            else if (key.Equals("Signal", StringComparison.OrdinalIgnoreCase) && int.TryParse(value.TrimEnd('%'), out var s))
                signal = Math.Max(signal ?? 0, s);
        }

        Flush();
        return result.OrderByDescending(n => n.SignalPercent ?? 0).ToList();
    }

    /// <summary>"nmcli -t -f IN-USE,SSID,SIGNAL,SECURITY dev wifi list": *:name:80:WPA2 (a colon inside a name is escaped as \:).</summary>
    public static IReadOnlyList<WifiNetwork> ParseNmcli(string text)
    {
        var result = new List<WifiNetwork>();
        foreach (var raw in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = new List<string>();
            var cur = new System.Text.StringBuilder();
            for (var i = 0; i < raw.Length; i++)
            {
                if (raw[i] == '\\' && i + 1 < raw.Length && raw[i + 1] == ':')
                {
                    cur.Append(':');
                    i++;
                }
                else if (raw[i] == ':')
                {
                    parts.Add(cur.ToString());
                    cur.Clear();
                }
                else
                    cur.Append(raw[i]);
            }

            parts.Add(cur.ToString());
            if (parts.Count < 4 || string.IsNullOrWhiteSpace(parts[1]))
                continue;
            var name = parts[1];
            if (result.Any(n => n.Name == name))
                continue;
            result.Add(new WifiNetwork(name, int.TryParse(parts[2], out var sig) ? sig : null, string.IsNullOrWhiteSpace(parts[3]) ? "open" : parts[3], parts[0].Trim() == "*"));
        }

        return result.OrderByDescending(n => n.Connected).ThenByDescending(n => n.SignalPercent ?? 0).ToList();
    }
}
