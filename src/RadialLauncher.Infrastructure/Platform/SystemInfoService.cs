using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class SystemInfoService : ISystemInfoService
{
    private readonly IPlatformService _platform;
    private readonly ICommandAvailabilityChecker _commands;
    private readonly IBatteryStatusService? _battery;
    private readonly IGamepadInputService? _gamepad;

    public SystemInfoService(
        IPlatformService platform,
        ICommandAvailabilityChecker commands,
        IBatteryStatusService? battery = null,
        IGamepadInputService? gamepad = null)
    {
        _platform = platform;
        _commands = commands;
        _battery = battery;
        _gamepad = gamepad;
    }

    public async Task<IReadOnlyList<SystemInfoEntry>> GetInfoAsync(CancellationToken cancellationToken = default)
    {
        var list = new List<SystemInfoEntry>();
        void Add(string group, string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                list.Add(new SystemInfoEntry(group, label, value.Trim()));
        }

        const string os = "Operating system";
        const string hw = "Hardware";
        const string session = "Session & locale";
        const string app = "RadialLauncher";

        // ── Operating system ──
        var osName = _platform.IsMacOS ? "macOS" : _platform.IsWindows ? "Windows" : "Linux";
        Add(os, "Family", osName);
        Add(os, "Description", RuntimeInformation.OSDescription);
        Add(os, "Architecture", $"{RuntimeInformation.OSArchitecture} (app runs as {RuntimeInformation.ProcessArchitecture})");

        try
        {
            if (_platform.IsMacOS)
            {
                var name = await RunAsync("/usr/bin/sw_vers", ["-productName"], cancellationToken).ConfigureAwait(false);
                var ver = await RunAsync("/usr/bin/sw_vers", ["-productVersion"], cancellationToken).ConfigureAwait(false);
                var build = await RunAsync("/usr/bin/sw_vers", ["-buildVersion"], cancellationToken).ConfigureAwait(false);
                Add(os, "Release", $"{name.Trim()} {ver.Trim()} (build {build.Trim()})");
                Add(os, "Kernel", (await RunAsync("/usr/bin/uname", ["-r"], cancellationToken).ConfigureAwait(false)).Trim());
            }
            else if (_platform.IsLinux)
            {
                if (File.Exists("/etc/os-release"))
                {
                    var text = await File.ReadAllTextAsync("/etc/os-release", cancellationToken).ConfigureAwait(false);
                    Add(os, "Distribution", Regex.Match(text, "^PRETTY_NAME=\"?(.*?)\"?$", RegexOptions.Multiline).Groups[1].Value);
                    Add(os, "Variant", Regex.Match(text, "^VARIANT=\"?(.*?)\"?$", RegexOptions.Multiline).Groups[1].Value);
                }
                Add(os, "Kernel", (await RunAsync("uname", ["-r"], cancellationToken).ConfigureAwait(false)).Trim());
            }
            else if (_platform.IsWindows)
            {
                var caption = await PowerShellAsync("(Get-CimInstance Win32_OperatingSystem | ForEach-Object { $_.Caption + ' (build ' + $_.BuildNumber + ')' })", cancellationToken).ConfigureAwait(false);
                Add(os, "Release", caption);
                Add(os, "Version", Environment.OSVersion.VersionString);
            }
        }
        catch
        {
            // Extra OS details are best-effort.
        }

        // ── Hardware ──
        Add(hw, "Computer name", Environment.MachineName);
        Add(hw, "CPU cores (logical)", Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture));
        try
        {
            if (_platform.IsMacOS)
            {
                Add(hw, "CPU", (await RunAsync("/usr/sbin/sysctl", ["-n", "machdep.cpu.brand_string"], cancellationToken).ConfigureAwait(false)).Trim());
                var model = await RunAsync("/usr/sbin/sysctl", ["-n", "hw.model"], cancellationToken).ConfigureAwait(false);
                Add(hw, "Model", model.Trim());
                var display = await RunAsync("/usr/sbin/system_profiler", ["SPDisplaysDataType"], cancellationToken).ConfigureAwait(false);
                Add(hw, "Graphics", Regex.Match(display, @"Chipset Model:\s*(.+)").Groups[1].Value);
            }
            else if (_platform.IsLinux)
            {
                if (File.Exists("/proc/cpuinfo"))
                {
                    var cpu = await File.ReadAllTextAsync("/proc/cpuinfo", cancellationToken).ConfigureAwait(false);
                    Add(hw, "CPU", Regex.Match(cpu, @"model name\s*:\s*(.+)").Groups[1].Value);
                }
                if (_commands.IsCommandAvailable("lspci"))
                {
                    var pci = await RunAsync("lspci", [], cancellationToken).ConfigureAwait(false);
                    var gpu = pci.Split('\n').FirstOrDefault(l => l.Contains("VGA", StringComparison.OrdinalIgnoreCase) || l.Contains("3D controller", StringComparison.OrdinalIgnoreCase));
                    Add(hw, "Graphics", gpu is null ? null : gpu[(gpu.IndexOf(": ", StringComparison.Ordinal) + 2)..]);
                }
            }
            else if (_platform.IsWindows)
            {
                Add(hw, "CPU", await PowerShellAsync("(Get-CimInstance Win32_Processor | Select-Object -First 1).Name", cancellationToken).ConfigureAwait(false));
                Add(hw, "Graphics", await PowerShellAsync("(Get-CimInstance Win32_VideoController | Select-Object -ExpandProperty Name) -join ', '", cancellationToken).ConfigureAwait(false));
            }
        }
        catch
        {
            // Extra hardware details are best-effort.
        }

        var totalBytes = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        if (totalBytes > 0)
            Add(hw, "Memory (RAM)", $"{totalBytes / 1024.0 / 1024.0 / 1024.0:0.#} GB");

        try
        {
            var root = DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady && (d.Name == "/" || d.Name.Equals(Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase)))
                       ?? DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady);
            if (root is not null)
                Add(hw, "System disk", $"{root.AvailableFreeSpace / 1024.0 / 1024 / 1024:0.#} GB free of {root.TotalSize / 1024.0 / 1024 / 1024:0.#} GB ({root.DriveFormat})");
        }
        catch
        {
            // Disk info is optional.
        }

        try
        {
            var snap = _battery?.GetStatus();
            if (snap?.LaptopBatteryPercent is { } pct)
                Add(hw, "Battery", $"{pct}%{(snap.LaptopIsCharging ? " (charging)" : string.Empty)}");
        }
        catch
        {
            // Battery info is optional.
        }

        // ── Session & locale ──
        Add(session, "User", Environment.UserName);
        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        Add(session, "Uptime", up.TotalDays >= 1 ? $"{(int)up.TotalDays}d {up.Hours}h {up.Minutes}m" : $"{up.Hours}h {up.Minutes}m");
        Add(session, "Language", $"{CultureInfo.CurrentCulture.Name} (UI: {CultureInfo.CurrentUICulture.Name})");
        Add(session, "Time zone", $"{TimeZoneInfo.Local.DisplayName}");
        if (_platform.IsLinux)
        {
            Add(session, "Session type", Environment.GetEnvironmentVariable("XDG_SESSION_TYPE") ??
                                         (Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is not null ? "wayland" : Environment.GetEnvironmentVariable("DISPLAY") is not null ? "x11" : null));
            Add(session, "Desktop environment", Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP"));
            Add(session, "Sandbox", _platform.IsRunningInFlatpak ? "Flatpak" : "None");
        }

        // ── RadialLauncher ──
        var asm = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        Add(app, "Version", asm.GetName().Version?.ToString());
        Add(app, ".NET runtime", RuntimeInformation.FrameworkDescription);
        Add(app, "Gamepad backend", _gamepad?.ActiveBackendName);
        Add(app, "Data folder", _platform.GetAppDataDirectory());
        Add(app, "Config file", _platform.GetConfigFilePath());
        Add(app, "Logs folder", _platform.GetLogsDirectory());
        return list;
    }

    private static Task<string> PowerShellAsync(string command, CancellationToken ct) =>
        RunAsync("powershell", ["-NoProfile", "-Command", command], ct);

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
