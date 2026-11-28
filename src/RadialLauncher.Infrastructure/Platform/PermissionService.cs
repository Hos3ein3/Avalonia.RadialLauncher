using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class PermissionService : IPermissionService
{
    public IReadOnlyList<PermissionItem> CheckAll()
    {
        if (OperatingSystem.IsLinux())
            return CheckLinuxPermissions();
        if (OperatingSystem.IsMacOS())
            return CheckMacPermissions();
        if (OperatingSystem.IsWindows())
            return CheckWindowsPermissions();

        return new[]
        {
            new PermissionItem(
                "os",
                "Operating System",
                PermissionState.Unknown,
                "Unsupported OS for permission checks.",
                "No automatic check available.")
        };
    }

    public void OpenSystemSettings(string? target)
    {
        try
        {
            if (OperatingSystem.IsMacOS() && !string.IsNullOrWhiteSpace(target))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "open",
                    Arguments = target,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            }
        }
        catch
        {
            // Ignore if System Settings could not be opened.
        }
    }

    private static IReadOnlyList<PermissionItem> CheckLinuxPermissions()
    {
        var items = new List<PermissionItem>();

        var eventReadable = CanReadAnyDevice("/dev/input", "event*");
        var jsReadable = CanReadAnyDevice("/dev/input", "js*");
        var inputOk = eventReadable || jsReadable;

        items.Add(new PermissionItem(
            "linux_input",
            "Controller / Input Device Read (/dev/input/event*, js*)",
            inputOk ? PermissionState.Granted : PermissionState.Missing,
            inputOk
                ? "Read access to /dev/input devices is available."
                : "Cannot read /dev/input/event* or /dev/input/js*. Controller listener may not detect devices.",
            "On Bazzite / Fedora Atomic (immutable OS), add your user to the 'input' group (do not run this app with sudo), then log out and log back in (or reboot):\n\nsudo usermod -aG input $USER\n\nNote: Fedora Atomic/Bazzite uses standard /etc/group for local groups, though some handhelds also grant seat ACLs via logind.",
            "sudo usermod -aG input $USER"));

        var uinputPath = "/dev/uinput";
        PermissionState uinputStatus;
        string uinputReason;
        if (!File.Exists(uinputPath))
        {
            uinputStatus = PermissionState.Missing;
            uinputReason = "/dev/uinput does not exist (uinput kernel module may not be loaded).";
        }
        else if (CanOpenWrite(uinputPath))
        {
            uinputStatus = PermissionState.Granted;
            uinputReason = "Write access to /dev/uinput is granted (Gamepad Mouse & On-Screen Keyboard ready).";
        }
        else
        {
            uinputStatus = PermissionState.Missing;
            uinputReason = "No write access to /dev/uinput. Gamepad Mouse Mode and On-Screen Keyboard cannot inject virtual input.";
        }

        const string udevRule = "KERNEL==\"uinput\", GROUP=\"input\", MODE=\"0660\", OPTIONS+=\"static_node=uinput\"";
        items.Add(new PermissionItem(
            "linux_uinput",
            "Virtual Mouse & Keyboard (/dev/uinput)",
            uinputStatus,
            uinputReason,
            "Create a udev rule in /etc/udev/rules.d/99-radiallauncher-uinput.rules (writable on Bazzite / Fedora Atomic) and ensure you are in the 'input' group, then reload udev or reboot:\n\necho 'KERNEL==\"uinput\", GROUP=\"input\", MODE=\"0660\", OPTIONS+=\"static_node=uinput\"' | sudo tee /etc/udev/rules.d/99-radiallauncher-uinput.rules\nsudo udevadm control --reload-rules && sudo udevadm trigger",
            udevRule));

        return items;
    }

    private static IReadOnlyList<PermissionItem> CheckMacPermissions()
    {
        var items = new List<PermissionItem>();

        bool axTrusted = false;
        try { axTrusted = AXIsProcessTrusted(); } catch { }

        items.Add(new PermissionItem(
            "mac_accessibility",
            "Accessibility (Synthetic Mouse & Keyboard)",
            axTrusted ? PermissionState.Granted : PermissionState.Missing,
            axTrusted
                ? "Accessibility permission is granted."
                : "Accessibility permission is required for Gamepad Mouse Mode, On-Screen Keyboard, and cursor snapping.",
            "Open System Settings -> Privacy & Security -> Accessibility and enable RadialLauncher. You may need to restart RadialLauncher after granting permission.",
            null,
            true,
            "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility"));

        PermissionState inputMonState = PermissionState.Unknown;
        string inputMonReason = "Could not query IOHIDCheckAccess status.";
        try
        {
            // kIOHIDRequestTypeListenEvent = 1; returns 0=Granted, 1=Denied, 2=Unknown
            var access = IOHIDCheckAccess(1);
            inputMonState = access switch
            {
                0 => PermissionState.Granted,
                1 => PermissionState.Missing,
                _ => PermissionState.Unknown
            };
            inputMonReason = access switch
            {
                0 => "Input Monitoring permission is granted.",
                1 => "Input Monitoring is missing. Global hotkeys/key capture may be blocked.",
                _ => "Input Monitoring status is Unknown until triggered or configured in System Settings."
            };
        }
        catch
        {
            // Fallback
        }

        items.Add(new PermissionItem(
            "mac_input_monitoring",
            "Input Monitoring (Global Input)",
            inputMonState,
            inputMonReason,
            "Open System Settings -> Privacy & Security -> Input Monitoring and enable RadialLauncher. Restart the app after changing this permission.",
            null,
            true,
            "x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent"));

        return items;
    }

    private static IReadOnlyList<PermissionItem> CheckWindowsPermissions()
    {
        bool isAdmin = false;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                using var identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                isAdmin = principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }
        catch { }

        return new[]
        {
            new PermissionItem(
                "win_uipi",
                "UIPI / Elevated Window Input",
                isAdmin ? PermissionState.Granted : PermissionState.Unknown,
                isAdmin
                    ? "Running elevated (Administrator). Can send input to elevated windows."
                    : "Running as standard user (recommended). Windows UIPI blocks sending synthetic mouse/keyboard input into elevated (Administrator) windows.",
                "Normal apps and games work without Administrator rights. Only if you need Gamepad Mouse / On-Screen Keyboard to control an elevated (Admin) window, run RadialLauncher as Administrator.")
        };
    }

    private static bool CanReadAnyDevice(string dir, string pattern)
    {
        try
        {
            if (!Directory.Exists(dir))
                return false;
            foreach (var file in Directory.EnumerateFiles(dir, pattern))
            {
                try
                {
                    using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    return true;
                }
                catch { }
            }
        }
        catch { }
        return false;
    }

    private static bool CanOpenWrite(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            return true;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    private static extern bool AXIsProcessTrusted();

    [DllImport("/System/Library/Frameworks/IOKit.framework/IOKit")]
    private static extern int IOHIDCheckAccess(int requestType);
}
