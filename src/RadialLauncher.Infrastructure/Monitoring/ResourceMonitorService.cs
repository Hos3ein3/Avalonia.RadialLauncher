using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace RadialLauncher.Infrastructure.Monitoring;

/// <summary>One program (all its processes together) with what it uses right now.</summary>
public sealed record ProgramUsage(string Name, IReadOnlyList<int> Pids, double CpuPercent, long RamBytes, double GpuPercent, double NetBytesPerSecond);

public enum ResourceKind { Cpu, Ram, Gpu, Network }

/// <summary>Top programs per resource. A program appears in exactly one list.</summary>
public sealed record ResourceSnapshot(
    IReadOnlyList<ProgramUsage> Cpu,
    IReadOnlyList<ProgramUsage> Ram,
    IReadOnlyList<ProgramUsage> Gpu,
    IReadOnlyList<ProgramUsage> Network,
    string? GpuNote,
    string? NetworkNote,
    ResourceTotals? Totals = null);

/// <summary>Whole-machine consumption: all programs added together (RAM is the system figure).</summary>
public sealed record ResourceTotals(double CpuPercent, long RamUsedBytes, long RamTotalBytes, double? GpuPercent, double? NetBytesPerSecond);

/// <summary>
/// Built-in mini task manager data. CPU and RAM come from the process list on every OS. GPU: Windows (performance counters),
/// Linux (DRM fdinfo, or nvidia-smi); macOS does not expose it per program. Network: macOS (nettop) and Linux (ss) count real
/// traffic; Windows has no per-program network counter without administrator rights, so it reports disk + network I/O.
/// </summary>
public sealed class ResourceMonitorService : IDisposable
{
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "smss", "csrss", "wininit", "services", "lsass", "winlogon", "dwm", "svchost", "fontdrvhost",
        "launchd", "kernel_task", "WindowServer", "loginwindow", "systemd", "init", "kthreadd", "Xorg", "Xwayland", "gnome-shell",
        "plasmashell", "kwin_x11", "kwin_wayland", "sddm", "gdm"
    };

    private readonly Dictionary<int, (TimeSpan Cpu, DateTime At)> _prevCpu = new();
    private readonly Dictionary<int, (double Bytes, DateTime At)> _prevNet = new();
    private readonly Dictionary<string, (double Ns, DateTime At)> _prevGpuClients = new();
    private readonly int _selfPid = Environment.ProcessId;
    private WindowsGpuSampler? _winGpu;
    private DateTime _lastLinuxGpuUtc = DateTime.MinValue;
    private Dictionary<int, double> _lastLinuxGpu = new();
    private DateTime _lastLinuxNetUtc = DateTime.MinValue;
    private Dictionary<int, double> _lastLinuxNet = new();

    public ResourceSnapshot Sample()
    {
        var now = DateTime.UtcNow;
        var cores = Math.Max(1, Environment.ProcessorCount);

        var procs = new List<(int Pid, string Name, double Cpu, long Ram, double Io)>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                var pid = p.Id;
                if (pid == _selfPid || pid <= 0)
                    continue;

                var name = p.ProcessName;
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                double cpu = 0;
                try
                {
                    var total = p.TotalProcessorTime;
                    if (_prevCpu.TryGetValue(pid, out var prev))
                    {
                        var elapsed = (now - prev.At).TotalSeconds;
                        if (elapsed > 0.2)
                            cpu = Math.Clamp((total - prev.Cpu).TotalSeconds / elapsed / cores * 100.0, 0, 100);
                    }
                    _prevCpu[pid] = (total, now);
                }
                catch
                {
                    // access denied for protected processes
                }

                double io = 0;
                if (OperatingSystem.IsWindows())
                    io = WindowsIoRate(p, pid, now);

                procs.Add((pid, name, cpu, SafeWorkingSet(p), io));
            }
            catch
            {
                // process vanished while being read
            }
            finally
            {
                p.Dispose();
            }
        }

        // forget processes that are gone
        var alive = procs.Select(x => x.Pid).ToHashSet();
        foreach (var gone in _prevCpu.Keys.Where(k => !alive.Contains(k)).ToList())
            _prevCpu.Remove(gone);
        foreach (var gone in _prevNet.Keys.Where(k => !alive.Contains(k) && k >= 0).ToList())
            _prevNet.Remove(gone);

        // GPU / network by pid
        string? gpuNote = null, netNote = null;
        Dictionary<int, double>? gpu = null, net = null;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                _winGpu ??= new WindowsGpuSampler();
                gpu = _winGpu.Sample();
                gpuNote = gpu is null ? "GPU counters are not available on this PC." : null;
                net = procs.Where(x => x.Io > 0).ToDictionary(x => x.Pid, x => x.Io);
                netNote = "Windows does not report network use per program without administrator rights, so this ranks disk + network I/O.";
            }
            else if (OperatingSystem.IsLinux())
            {
                gpu = LinuxGpu(now);
                gpuNote = gpu is null ? "No per-program GPU data (needs a recent AMD / Intel driver, or NVIDIA's nvidia-smi)." : null;
                net = LinuxNet(now);
                netNote = net is null ? "Install iproute2 (the ss command) to see network use per program." : null;
            }
            else if (OperatingSystem.IsMacOS())
            {
                gpuNote = "macOS does not report GPU use per program.";
                net = MacNet(now);
                netNote = net is null ? "Network use per program is not available." : null;
            }
        }
        catch
        {
            // each metric is optional
        }

        // Group processes of one program (Chrome has dozens) under its name.
        var groups = procs
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ProgramUsage(
                g.Key,
                g.Select(x => x.Pid).ToList(),
                g.Sum(x => x.Cpu),
                g.Sum(x => x.Ram),
                gpu is null ? 0 : g.Sum(x => gpu.GetValueOrDefault(x.Pid)),
                net is null ? 0 : g.Sum(x => net.GetValueOrDefault(x.Pid))))
            .Where(g => !Protected.Contains(g.Name))
            .ToList();

        // Each program is listed once. Scarcer resources are filled first, so a game that tops the GPU and RAM charts shows under GPU
        // and the RAM list continues with the next program.
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        List<ProgramUsage> Pick(Func<ProgramUsage, double> metric, double minimum)
        {
            var list = groups
                .Where(g => !used.Contains(g.Name) && metric(g) > minimum)
                .OrderByDescending(metric)
                .Take(3)
                .ToList();
            foreach (var g in list)
                used.Add(g.Name);
            return list;
        }

        var topGpu = gpu is null ? new List<ProgramUsage>() : Pick(g => g.GpuPercent, 0.5);
        var topNet = net is null ? new List<ProgramUsage>() : Pick(g => g.NetBytesPerSecond, 1024);
        var topCpu = Pick(g => g.CpuPercent, 0.4);
        var topRam = Pick(g => g.RamBytes, 0);

        var mem = SystemMemory();
        var totals = new ResourceTotals(
            Math.Clamp(procs.Sum(x => x.Cpu), 0, 100),
            mem.Used > 0 ? mem.Used : procs.Sum(x => x.Ram),
            mem.Total,
            gpu is null ? null : Math.Clamp(gpu.Values.Sum(), 0, 100),
            net is null ? null : net.Values.Sum());
        return new ResourceSnapshot(topCpu, topRam, topGpu, topNet, gpuNote, netNote, totals);
    }

    /// <summary>Physical memory in use / installed, in bytes (0 when the system does not say).</summary>
    public static (long Used, long Total) SystemMemory()
    {
        try
        {
            if (OperatingSystem.IsLinux() && File.Exists("/proc/meminfo"))
            {
                long total = 0, avail = 0;
                foreach (var line in File.ReadLines("/proc/meminfo"))
                {
                    if (line.StartsWith("MemTotal:")) total = KbValue(line);
                    else if (line.StartsWith("MemAvailable:")) avail = KbValue(line);
                }

                return (Math.Max(0, total - avail), total);
            }

            if (OperatingSystem.IsWindows())
            {
                var s = new MemoryStatusEx { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemoryStatusEx>() };
                if (GlobalMemoryStatusEx(ref s))
                    return ((long)(s.ullTotalPhys - s.ullAvailPhys), (long)s.ullTotalPhys);
            }

            if (OperatingSystem.IsMacOS())
            {
                var total = long.TryParse(Run("sysctl", "-n", "hw.memsize"), out var t) ? t : 0;
                var vm = Run("vm_stat") ?? string.Empty;
                long Pages(string key)
                {
                    var l = vm.Split('\n').FirstOrDefault(x => x.StartsWith(key));
                    var digits = new string((l ?? string.Empty).Where(char.IsDigit).ToArray());
                    return long.TryParse(digits, out var n) ? n : 0;
                }

                var used = (Pages("Pages active") + Pages("Pages wired down") + Pages("Pages occupied by compressor")) * 16384L;
                return (used, total);
            }
        }
        catch { }

        return (0, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);
    }

    private static long KbValue(string line)
    {
        var digits = new string(line.Where(char.IsDigit).ToArray());
        return long.TryParse(digits, out var kb) ? kb * 1024 : 0;
    }

    private static string? Run(string file, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            var text = p?.StandardOutput.ReadToEnd();
            p?.WaitForExit(1500);
            return text?.Trim();
        }
        catch { return null; }
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    /// <summary>Ends every process of a program. Returns a short message for the UI.</summary>
    public string EndTask(string name, IReadOnlyList<int> pids)
    {
        if (Protected.Contains(name))
            return $"{name} is a system program and is not ended from here.";

        var ended = 0;
        string? error = null;
        foreach (var pid in pids)
        {
            if (pid == _selfPid)
                continue;
            try
            {
                using var p = Process.GetProcessById(pid);
                p.Kill(entireProcessTree: true);
                ended++;
            }
            catch (ArgumentException)
            {
                // already gone
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        return ended > 0 ? $"Ended {name}." : (error is null ? $"{name} was already closed." : $"Could not end {name}: {error}");
    }

    public void Dispose() => _winGpu?.Dispose();

    private static long SafeWorkingSet(Process p)
    {
        try { return p.WorkingSet64; }
        catch { return 0; }
    }

    // ── Windows ──────────────────────────────────────────────────────────────

    [SupportedOSPlatform("windows")]
    private double WindowsIoRate(Process p, int pid, DateTime now)
    {
        try
        {
            if (!GetProcessIoCounters(p.Handle, out var c))
                return 0;

            var total = (double)c.ReadTransferCount + c.WriteTransferCount + c.OtherTransferCount;
            double rate = 0;
            if (_prevNet.TryGetValue(pid, out var prev))
            {
                var elapsed = (now - prev.At).TotalSeconds;
                if (elapsed > 0.2)
                    rate = Math.Max(0, (total - prev.Bytes) / elapsed);
            }
            _prevNet[pid] = (total, now);
            return rate;
        }
        catch
        {
            return 0;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr hProcess, out IoCounters counters);

    /// <summary>"\GPU Engine(*)\Utilization Percentage" through the Windows performance counter API (PDH).</summary>
    [SupportedOSPlatform("windows")]
    private sealed class WindowsGpuSampler : IDisposable
    {
        private static readonly Regex PidRegex = new(@"pid_(\d+)_", RegexOptions.Compiled);
        private readonly IntPtr _query;
        private readonly IntPtr _counter;
        private readonly bool _ok;

        public WindowsGpuSampler()
        {
            try
            {
                if (PdhOpenQueryW(null, IntPtr.Zero, out _query) == 0 &&
                    PdhAddEnglishCounterW(_query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out _counter) == 0)
                {
                    PdhCollectQueryData(_query); // first collection only primes the rate counters
                    _ok = true;
                }
            }
            catch
            {
                _ok = false;
            }
        }

        public Dictionary<int, double>? Sample()
        {
            if (!_ok || PdhCollectQueryData(_query) != 0)
                return null;

            uint size = 0, count = 0;
            const uint PDH_FMT_DOUBLE = 0x00000200;
            const uint PDH_MORE_DATA = 0x800007D2;
            if (PdhGetFormattedCounterArrayW(_counter, PDH_FMT_DOUBLE, ref size, ref count, IntPtr.Zero) != PDH_MORE_DATA || size == 0)
                return null;

            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArrayW(_counter, PDH_FMT_DOUBLE, ref size, ref count, buffer) != 0)
                    return null;

                var result = new Dictionary<int, double>();
                const int itemSize = 24; // PDH_FMT_COUNTERVALUE_ITEM_W: name pointer, status, double value
                for (var i = 0; i < count; i++)
                {
                    var itemPtr = buffer + (i * itemSize);
                    var namePtr = Marshal.ReadIntPtr(itemPtr);
                    var value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(itemPtr, 16));
                    var name = Marshal.PtrToStringUni(namePtr);
                    var m = name is null ? null : PidRegex.Match(name);
                    if (m is { Success: true } && int.TryParse(m.Groups[1].Value, out var pid) && value > 0)
                        result[pid] = result.GetValueOrDefault(pid) + value;
                }

                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        public void Dispose()
        {
            if (_ok)
                PdhCloseQuery(_query);
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQueryW(string? dataSource, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(IntPtr query, string counterPath, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, ref uint itemCount, IntPtr buffer);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr query);
    }

    // ── Linux ────────────────────────────────────────────────────────────────

    /// <summary>GPU time per program from the kernel's DRM fdinfo (amdgpu, i915, xe ...), refreshed every 4 s; nvidia-smi as a fallback.</summary>
    private Dictionary<int, double>? LinuxGpu(DateTime now)
    {
        if ((now - _lastLinuxGpuUtc).TotalSeconds < 4)
            return _lastLinuxGpu.Count > 0 ? _lastLinuxGpu : null;

        var elapsedAll = _lastLinuxGpuUtc == DateTime.MinValue ? 0 : (now - _lastLinuxGpuUtc).TotalSeconds;
        _lastLinuxGpuUtc = now;
        var result = new Dictionary<int, double>();

        if (Directory.Exists("/dev/dri"))
        {
            var seenClients = new HashSet<string>();
            foreach (var procDir in Directory.EnumerateDirectories("/proc"))
            {
                if (!int.TryParse(Path.GetFileName(procDir), out var pid))
                    continue;

                try
                {
                    foreach (var fd in Directory.EnumerateFiles(Path.Combine(procDir, "fd")))
                    {
                        string? target;
                        try { target = File.ResolveLinkTarget(fd, false)?.FullName; }
                        catch { continue; }
                        if (target is null || !target.StartsWith("/dev/dri/", StringComparison.Ordinal))
                            continue;

                        var info = File.ReadAllText(Path.Combine(procDir, "fdinfo", Path.GetFileName(fd)));
                        var client = Regex.Match(info, @"drm-client-id:\s*(\d+)");
                        var key = $"{pid}:{(client.Success ? client.Groups[1].Value : Path.GetFileName(fd))}";
                        if (!seenClients.Add(key))
                            continue;

                        double ns = 0;
                        foreach (Match m in Regex.Matches(info, @"drm-engine-(?:gfx|render|compute|video|copy)[\w-]*:\s*(\d+)\s*ns"))
                            ns += double.Parse(m.Groups[1].Value);

                        if (_prevGpuClients.TryGetValue(key, out var prev) && elapsedAll > 0)
                        {
                            var pct = Math.Clamp((ns - prev.Ns) / ((now - prev.At).TotalSeconds * 1e9) * 100.0, 0, 100);
                            if (pct > 0)
                                result[pid] = result.GetValueOrDefault(pid) + pct;
                        }
                        _prevGpuClients[key] = (ns, now);
                    }
                }
                catch
                {
                    // not our process or it ended
                }
            }
        }

        if (result.Count == 0 && (File.Exists("/usr/bin/nvidia-smi") || File.Exists("/usr/local/bin/nvidia-smi")))
        {
            // "# gpu pid type sm mem enc dec command" per process; "-" when idle.
            var output = RunTool("nvidia-smi", "pmon -c 1 -s u");
            if (output is not null)
            {
                foreach (var line in output.Split('\n'))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 4 && !line.StartsWith('#') && int.TryParse(parts[1], out var pid) &&
                        double.TryParse(parts[3], out var sm))
                        result[pid] = result.GetValueOrDefault(pid) + sm;
                }
            }
        }

        _lastLinuxGpu = result;
        return result.Count > 0 ? result : null;
    }

    /// <summary>Traffic per program from "ss -tinp": bytes sent + received by its open TCP sockets, as a rate between two samples.</summary>
    private Dictionary<int, double>? LinuxNet(DateTime now)
    {
        if ((now - _lastLinuxNetUtc).TotalSeconds < 1.5)
            return _lastLinuxNet;

        var output = RunTool("ss", "-tinpH");
        if (output is null)
            return null;

        var totals = new Dictionary<int, double>();
        var pidsOfSocket = new List<int>();
        foreach (var line in output.Split('\n'))
        {
            if (line.Length == 0)
                continue;

            if (!char.IsWhiteSpace(line[0]))
            {
                pidsOfSocket = Regex.Matches(line, @"pid=(\d+)").Select(m => int.Parse(m.Groups[1].Value)).Distinct().ToList();
                continue;
            }

            var sent = Regex.Match(line, @"bytes_sent:(\d+)");
            var received = Regex.Match(line, @"bytes_received:(\d+)");
            var bytes = (sent.Success ? double.Parse(sent.Groups[1].Value) : 0) + (received.Success ? double.Parse(received.Groups[1].Value) : 0);
            foreach (var pid in pidsOfSocket)
                totals[pid] = totals.GetValueOrDefault(pid) + bytes;
        }

        var rates = new Dictionary<int, double>();
        foreach (var (pid, total) in totals)
        {
            if (_prevNet.TryGetValue(pid, out var prev))
            {
                var elapsed = (now - prev.At).TotalSeconds;
                if (elapsed > 0.2)
                    rates[pid] = Math.Max(0, (total - prev.Bytes) / elapsed);
            }
            _prevNet[pid] = (total, now);
        }

        _lastLinuxNetUtc = now;
        _lastLinuxNet = rates;
        return rates;
    }

    // ── macOS ────────────────────────────────────────────────────────────────

    /// <summary>"nettop -P -L 1": cumulative bytes in/out per program; the rate is the difference between two samples.</summary>
    private Dictionary<int, double>? MacNet(DateTime now)
    {
        var output = RunTool("/usr/bin/nettop", "-P -L 1 -n -x -J bytes_in,bytes_out");
        if (output is null)
            return null;

        var rates = new Dictionary<int, double>();
        foreach (var line in output.Split('\n'))
        {
            // "Safari.1234,1000,2000,"
            var parts = line.Split(',');
            if (parts.Length < 3)
                continue;

            var dot = parts[0].LastIndexOf('.');
            if (dot < 0 || !int.TryParse(parts[0][(dot + 1)..], out var pid))
                continue;
            if (!double.TryParse(parts[1], out var bytesIn) || !double.TryParse(parts[2], out var bytesOut))
                continue;

            var total = bytesIn + bytesOut;
            if (_prevNet.TryGetValue(pid, out var prev))
            {
                var elapsed = (now - prev.At).TotalSeconds;
                if (elapsed > 0.2)
                    rates[pid] = Math.Max(0, (total - prev.Bytes) / elapsed);
            }
            _prevNet[pid] = (total, now);
        }

        return rates;
    }

    private static string? RunTool(string file, string args)
    {
        try
        {
            var psi = new ProcessStartInfo(file, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc is null)
                return null;

            var text = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(3000))
            {
                try { proc.Kill(); } catch { /* ignore */ }
                return null;
            }

            return proc.ExitCode == 0 ? text : null;
        }
        catch
        {
            return null;
        }
    }
}
