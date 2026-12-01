using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class MediaControlService : IMediaControlService
{
    private static readonly Guid MediaCategoryId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0002");

    private readonly IPlatformService _platform;
    private readonly ICommandAvailabilityChecker _commandChecker;
    private readonly ILogger<MediaControlService> _logger;

    public MediaControlService(
        IPlatformService platform,
        ICommandAvailabilityChecker commandChecker,
        ILogger<MediaControlService> logger)
    {
        _platform = platform;
        _commandChecker = commandChecker;
        _logger = logger;
    }

    public MenuNode CreateMediaCategory()
    {
        return new MenuNode
        {
            Id = MediaCategoryId,
            Name = "Media",
            IconPath = "builtin:music",
            Type = MenuNodeType.Category,
            IsEnabled = true,
            Children = new List<MenuNode>
            {
                MakeMediaNode("Play / Pause", "builtin:media_playpause", MediaAction.PlayPause),
                MakeMediaNode("Next Track", "builtin:media_next", MediaAction.NextTrack),
                MakeMediaNode("Previous Track", "builtin:media_prev", MediaAction.PreviousTrack),
                MakeMediaNode("Volume Up", "builtin:media_vol_up", MediaAction.VolumeUp),
                MakeMediaNode("Volume Down", "builtin:media_vol_down", MediaAction.VolumeDown),
                MakeMediaNode("Mute", "builtin:media_mute", MediaAction.Mute)
            }
        };
    }

    private static MenuNode MakeMediaNode(string name, string iconKey, MediaAction action) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        IconPath = iconKey,
        Type = MenuNodeType.App,
        IsEnabled = true,
        AppDetails = new AppItemDetails
        {
            LaunchType = LaunchType.MediaAction,
            Command = action.ToString()
        }
    };

    public Task<LaunchResult> ExecuteAsync(MediaAction action, CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            try
            {
                if (_platform.IsWindows)
                {
                    ExecuteWindowsMediaKey(action);
                    return LaunchResult.Ok();
                }

                if (_platform.IsMacOS)
                {
                    ExecuteMacMedia(action);
                    return LaunchResult.Ok();
                }

                return ExecuteLinuxMedia(action);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Media action {Action} failed.", action);
                return LaunchResult.Fail($"Media control failed: {ex.Message}");
            }
        }, cancellationToken);
    }

    private static void ExecuteWindowsMediaKey(MediaAction action)
    {
        // No media key exists for seeking: J / L jump 10 seconds in YouTube and most web players.
        if (action is MediaAction.SeekBack10 or MediaAction.SeekForward10)
        {
            var seekVk = (byte)(action == MediaAction.SeekBack10 ? 0x4A : 0x4C);
            keybd_event(seekVk, 0, 0, UIntPtr.Zero);
            keybd_event(seekVk, 0, 2, UIntPtr.Zero);
            return;
        }

        byte vk = action switch
        {
            MediaAction.PlayPause => 0xB3,     // VK_MEDIA_PLAY_PAUSE
            MediaAction.NextTrack => 0xB0,     // VK_MEDIA_NEXT_TRACK
            MediaAction.PreviousTrack => 0xB1, // VK_MEDIA_PREV_TRACK
            MediaAction.VolumeUp => 0xAF,      // VK_VOLUME_UP
            MediaAction.VolumeDown => 0xAE,    // VK_VOLUME_DOWN
            MediaAction.Mute => 0xAD,          // VK_VOLUME_MUTE
            _ => 0xB3
        };

        keybd_event(vk, 0, 0, UIntPtr.Zero);
        keybd_event(vk, 0, 2, UIntPtr.Zero); // KEYEVENTF_KEYUP
    }

    private static void ExecuteMacMedia(MediaAction action)
    {
        var script = action switch
        {
            // J / L (key codes 38 / 37) jump 10 seconds in YouTube and most web players.
            MediaAction.SeekBack10 => "tell application \"System Events\" to key code 38",
            MediaAction.SeekForward10 => "tell application \"System Events\" to key code 37",
            MediaAction.VolumeUp => "set volume output volume ((output volume of (get volume settings)) + 6)",
            MediaAction.VolumeDown => "set volume output volume ((output volume of (get volume settings)) - 6)",
            MediaAction.Mute => "set volume output muted (not (output muted of (get volume settings)))",
            MediaAction.PlayPause => "tell application \"Music\" to playpause",
            MediaAction.NextTrack => "tell application \"Music\" to next track",
            MediaAction.PreviousTrack => "tell application \"Music\" to previous track",
            _ => "set volume output muted (not (output muted of (get volume settings)))"
        };

        var psi = new ProcessStartInfo
        {
            FileName = "/usr/bin/osascript",
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-e");
        psi.ArgumentList.Add(script);
        using var proc = Process.Start(psi);
        proc?.WaitForExit(1500);
    }

    private LaunchResult ExecuteLinuxMedia(MediaAction action)
    {
        if (action is MediaAction.SeekBack10 or MediaAction.SeekForward10)
        {
            if (!_commandChecker.IsCommandAvailable("playerctl"))
                return LaunchResult.Fail("playerctl is not installed. Install playerctl to seek in the playing media.");

            RunSimple("playerctl", "position", action == MediaAction.SeekBack10 ? "10-" : "10+");
            return LaunchResult.Ok();
        }

        if (action is MediaAction.PlayPause or MediaAction.NextTrack or MediaAction.PreviousTrack)
        {
            var verb = action switch
            {
                MediaAction.PlayPause => "play-pause",
                MediaAction.NextTrack => "next",
                _ => "previous"
            };

            if (_commandChecker.IsCommandAvailable("playerctl"))
            {
                RunSimple("playerctl", verb);
                return LaunchResult.Ok();
            }

            return LaunchResult.Fail("playerctl is not installed. Install playerctl for MPRIS media control.");
        }

        if (_commandChecker.IsCommandAvailable("wpctl"))
        {
            var args = action switch
            {
                MediaAction.VolumeUp => new[] { "set-volume", "@DEFAULT_AUDIO_SINK@", "5%+" },
                MediaAction.VolumeDown => new[] { "set-volume", "@DEFAULT_AUDIO_SINK@", "5%-" },
                _ => new[] { "set-mute", "@DEFAULT_AUDIO_SINK@", "toggle" }
            };
            RunSimple("wpctl", args);
            return LaunchResult.Ok();
        }

        if (_commandChecker.IsCommandAvailable("pactl"))
        {
            var args = action switch
            {
                MediaAction.VolumeUp => new[] { "set-sink-volume", "@DEFAULT_SINK@", "+5%" },
                MediaAction.VolumeDown => new[] { "set-sink-volume", "@DEFAULT_SINK@", "-5%" },
                _ => new[] { "set-sink-mute", "@DEFAULT_SINK@", "toggle" }
            };
            RunSimple("pactl", args);
            return LaunchResult.Ok();
        }

        return LaunchResult.Fail("Neither wpctl nor pactl was found for volume control.");
    }

    private static void RunSimple(string binary, params string[] args)
    {
        var psi = new ProcessStartInfo
        {
            FileName = binary,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        using var proc = Process.Start(psi);
        proc?.WaitForExit(1500);
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
