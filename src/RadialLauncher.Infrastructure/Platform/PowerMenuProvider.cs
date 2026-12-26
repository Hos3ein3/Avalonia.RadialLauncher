using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class PowerMenuProvider : IPowerMenuProvider
{
    private static readonly Guid PowerCategoryId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0001");

    private readonly IPlatformService _platform;

    public PowerMenuProvider(IPlatformService platform)
    {
        _platform = platform;
    }

    public MenuNode CreatePowerCategory()
    {
        var category = new MenuNode
        {
            Id = PowerCategoryId,
            Name = "Power",
            IconPath = "builtin:power",
            Type = MenuNodeType.Category,
            IsEnabled = true
        };

        if (_platform.IsWindows)
        {
            category.Children.AddRange(new[]
            {
                MakePowerApp("Shutdown", "builtin:shutdown", "shutdown.exe", "/s /f /t 0", confirm: true),
                MakePowerApp("Restart", "builtin:restart", "shutdown.exe", "/r /f /t 0", confirm: true),
                MakePowerApp("Sleep", "builtin:sleep", "rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0"),
                MakePowerApp("Hibernate", "builtin:hibernate", "shutdown.exe", "/h", confirm: true),
                MakePowerApp("Lock", "builtin:lock", "rundll32.exe", "user32.dll,LockWorkStation")
            });
        }
        else if (_platform.IsMacOS)
        {
            category.Children.AddRange(new[]
            {
                MakePowerApp("Sleep", "builtin:sleep", "/usr/bin/pmset", "sleepnow"),
                MakePowerApp("Lock Screen", "builtin:lock", "/usr/bin/pmset", "displaysleepnow"),
                MakePowerApp("Restart", "builtin:restart", "/usr/bin/osascript", "-e \"tell app \\\"System Events\\\" to restart\"", confirm: true),
                MakePowerApp("Shut Down", "builtin:shutdown", "/usr/bin/osascript", "-e \"tell app \\\"System Events\\\" to shut down\"", confirm: true)
            });
        }
        else
        {
            category.Children.AddRange(new[]
            {
                MakePowerApp("Shutdown", "builtin:shutdown", "systemctl", "poweroff -i", confirm: true),
                MakePowerApp("Restart", "builtin:restart", "systemctl", "reboot -i", confirm: true),
                MakePowerApp("Sleep", "builtin:sleep", "systemctl", "suspend"),
                MakePowerApp("Hibernate", "builtin:hibernate", "systemctl", "hibernate", confirm: true),
                MakePowerApp("Log Out", "builtin:lock", "loginctl", "terminate-session self", confirm: true)
            });
        }

        if (BuildOsSwitchCategory() is { } osSwitch)
            category.Children.Add(osSwitch);

        return category;
    }

    // ── Restart into another operating system (dual boot) ────────────────────

    public sealed record BootEntry(string Id, string Name);

    private static readonly Regex LinuxLike = new("fedora|bazzite|linux|ubuntu|grub|shim|arch|debian|steamos|nobara|pop|mint|opensuse|suse|manjaro|endeavour|cachy", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static List<BootEntry>? _bootCache;
    private static DateTime _bootCacheAt = DateTime.MinValue;

    /// <summary>"Boot0003* Windows Boot Manager" lines of efibootmgr → entries, skipping the one running now.</summary>
    public static List<BootEntry> ParseEfiBootMgr(string output)
    {
        var current = Regex.Match(output, @"BootCurrent:\s*([0-9A-Fa-f]{4})").Groups[1].Value;
        var list = new List<BootEntry>();
        foreach (Match m in Regex.Matches(output, @"^Boot([0-9A-Fa-f]{4})\*?\s+(.+?)\s*(?:\t|HD\(|PciRoot|BBS\(|VenHw|$)", RegexOptions.Multiline))
        {
            var id = m.Groups[1].Value.ToUpperInvariant();
            var name = m.Groups[2].Value.Trim();
            if (name.Length == 0 || string.Equals(id, current, StringComparison.OrdinalIgnoreCase))
                continue;
            if (Regex.IsMatch(name, @"^(UEFI:|EFI (Network|USB|DVD|Floppy)|PXE)", RegexOptions.IgnoreCase))
                continue;
            list.Add(new BootEntry(id, name));
        }

        return list;
    }

    /// <summary>Firmware entries of "bcdedit /enum firmware" (identifier + description).</summary>
    public static List<BootEntry> ParseBcdFirmware(string output)
    {
        var list = new List<BootEntry>();
        foreach (var block in Regex.Split(output, @"(?:\r?\n){2,}"))
        {
            var id = Regex.Match(block, @"identifier\s+(\{[0-9a-fA-F\-]+\})").Groups[1].Value;
            var desc = Regex.Match(block, @"description\s+(.+)").Groups[1].Value.Trim();
            if (id.Length > 0 && desc.Length > 0 && !id.Equals("{fwbootmgr}", StringComparison.OrdinalIgnoreCase))
                list.Add(new BootEntry(id, desc));
        }

        return list;
    }

    private static string? Capture(string file, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return null;
            var text = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(2500)) { try { p.Kill(); } catch { } return null; }
            return p.ExitCode == 0 ? text : null;
        }
        catch { return null; }
    }

    private List<BootEntry> BootEntries()
    {
        if (_bootCache is not null && (DateTime.UtcNow - _bootCacheAt).TotalSeconds < 90)
            return _bootCache;
        List<BootEntry> list;
        if (_platform.IsWindows)
            list = Capture("bcdedit", "/enum", "firmware") is { } bcd ? ParseBcdFirmware(bcd) : new List<BootEntry>();   // needs administrator rights
        else if (_platform.IsLinux)
            list = Capture("efibootmgr") is { } efi ? ParseEfiBootMgr(efi) : new List<BootEntry>();
        else
            list = new List<BootEntry>();
        _bootCache = list;
        _bootCacheAt = DateTime.UtcNow;
        return list;
    }

    private static MenuNode ConfirmedShell(string name, string icon, string command) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        IconPath = icon,
        Type = MenuNodeType.App,
        IsEnabled = true,
        AppDetails = new AppItemDetails { LaunchType = LaunchType.ShellCommand, Command = command, RequireConfirmation = true }
    };

    private static MenuNode Confirmed(string name, string icon, string command, string arguments) =>
        MakePowerApp(name, icon, command, arguments, confirm: true);

    /// <summary>
    /// Windows → Linux/Bazzite or Linux/Bazzite → Windows: sets the firmware's one-time next boot entry, then restarts.
    /// (The OS you pick starts once; the next restart returns to the normal order.) Every item asks for confirmation.
    /// </summary>
    private MenuNode? BuildOsSwitchCategory()
    {
        if (_platform.IsMacOS)
            return BuildMacOsSwitchCategory();
        if (!_platform.IsWindows && !_platform.IsLinux)
            return null;

        var node = new MenuNode
        {
            Id = Guid.NewGuid(),
            Name = "Restart into another OS",
            IconPath = "builtin:restart",
            Type = MenuNodeType.Category,
            IsEnabled = true
        };

        var entries = BootEntries();
        if (_platform.IsLinux)
        {
            foreach (var e in entries)
                node.Children.Add(ConfirmedShell($"Restart into {e.Name}", e.Name.Contains("windows", StringComparison.OrdinalIgnoreCase) ? "builtin:os_windows" : "builtin:restart",
                    $"@sudo efibootmgr -n {e.Id} && systemctl reboot -i"));
            node.Children.Add(Confirmed("Restart to firmware (UEFI) settings", "builtin:settings", "systemctl", "reboot --firmware-setup -i"));
            if (entries.Count == 0)
                node.Children.Insert(0, ConfirmedShell("Restart into Windows", "builtin:os_windows",
                    "@sudo n=$(efibootmgr | grep -i windows | head -1 | sed -E 's/^Boot([0-9A-Fa-f]{4}).*/\\1/') && [ -n \"$n\" ] && efibootmgr -n \"$n\" && systemctl reboot -i"));
        }
        else
        {
            if (entries.Count > 0)
            {
                foreach (var e in entries)
                    node.Children.Add(Confirmed($"Restart into {e.Name}", LinuxLike.IsMatch(e.Name) ? "builtin:os_linux" : "builtin:restart", "powershell",
                        ElevatedPowershell($"bcdedit /set '{{fwbootmgr}}' bootsequence '{e.Id}'; shutdown /r /f /t 0")));
            }
            else
            {
                // Listing firmware entries needs administrator rights: this item asks for them, finds the Linux entry itself and restarts into it.
                const string script =
                    "$b=(bcdedit /enum firmware | Out-String) -split '(\\r?\\n){2,}'; " +
                    "foreach($x in $b){ if($x -match 'identifier\\s+(\\{[^}]+\\})'){ $id=$Matches[1]; if($x -match 'description\\s+(.+)'){ $d=$Matches[1]; " +
                    "if($d -match 'fedora|bazzite|linux|ubuntu|grub|shim|arch|debian|steamos|nobara|opensuse|manjaro|endeavour|cachy'){ bcdedit /set '{fwbootmgr}' bootsequence $id; shutdown /r /f /t 0; break } } } }";
                node.Children.Add(Confirmed("Restart into Linux / Bazzite", "builtin:os_linux", "powershell", ElevatedPowershell(script)));
            }

            node.Children.Add(Confirmed("Restart to firmware (UEFI) settings", "builtin:settings", "shutdown.exe", "/r /fw /f /t 0"));
        }

        return node;
    }

    /// <summary>
    /// macOS: another operating system is only offered when one is installed (a Boot Camp / Windows or Linux partition on an Intel Mac).
    /// Apple Silicon Macs cannot start another OS from here, so no folder appears.
    /// </summary>
    private MenuNode? BuildMacOsSwitchCategory()
    {
        var otherOs = Directory.Exists("/Volumes/BOOTCAMP") || HasOtherOsPartition(Capture("diskutil", "list"));
        if (!otherOs)
            return null;

        var node = new MenuNode { Id = Guid.NewGuid(), Name = "Restart into another OS", IconPath = "builtin:restart", Type = MenuNodeType.Category, IsEnabled = true };
        if (Directory.Exists("/Volumes/BOOTCAMP"))
            node.Children.Add(Confirmed("Restart into Windows (Boot Camp)", "builtin:os_windows", "/usr/bin/osascript",
                "-e \"do shell script \\\"bless --mount /Volumes/BOOTCAMP --setBoot --nextonly; shutdown -r now\\\" with administrator privileges\""));
        node.Children.Add(MakePowerApp("Startup Disk settings…", "builtin:settings", "/usr/bin/open", "-b com.apple.systempreferences /System/Library/PreferencePanes/StartupDisk.prefPane"));
        return node;
    }

    /// <summary>True when "diskutil list" shows a Windows, Boot Camp or Linux partition.</summary>
    public static bool HasOtherOsPartition(string? diskutil) =>
        !string.IsNullOrWhiteSpace(diskutil) && Regex.IsMatch(diskutil, @"Microsoft Basic Data|Windows_NTFS|BOOTCAMP|Linux Filesystem|Linux_LVM|Microsoft Reserved", RegexOptions.IgnoreCase);

    /// <summary>powershell arguments that run a script as administrator (UAC prompt), passed encoded so quotes never break.</summary>
    private static string ElevatedPowershell(string script)
    {
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
        return $"-NoProfile -Command \"Start-Process powershell -Verb RunAs -WindowStyle Hidden -ArgumentList '-NoProfile','-EncodedCommand','{encoded}'\"";
    }

    private static MenuNode MakePowerApp(string name, string iconKey, string command, string arguments, bool confirm = false)
    {
        return new MenuNode
        {
            Id = Guid.NewGuid(),
            Name = name,
            IconPath = iconKey,
            Type = MenuNodeType.App,
            IsEnabled = true,
            AppDetails = new AppItemDetails
            {
                LaunchType = LaunchType.Executable,
                Command = command,
                Arguments = arguments,
                RequireConfirmation = confirm
            }
        };
    }
}
