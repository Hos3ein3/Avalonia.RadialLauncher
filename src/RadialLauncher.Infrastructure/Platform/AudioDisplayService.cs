using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class AudioDisplayService : IAudioDisplayService
{
    private readonly IPlatformService _platform;
    private readonly ICommandAvailabilityChecker _commandChecker;

    public AudioDisplayService(IPlatformService platform, ICommandAvailabilityChecker commandChecker)
    {
        _platform = platform;
        _commandChecker = commandChecker;
    }

    public async Task<MenuNode> CreateDevicesCategoryAsync(
        IReadOnlyList<string> displayNames,
        CancellationToken cancellationToken = default)
    {
        var category = new MenuNode
        {
            Id = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0007"),
            Name = "Devices",
            IconPath = "builtin:speaker",
            Type = MenuNodeType.Category,
            IsEnabled = true
        };

        category.Children.Add(new MenuNode
        {
            Id = Guid.Parse("eeeeeeee-ffff-0000-1111-000000000040"),
            Name = "Toggle Mic Mute",
            IconPath = "builtin:mic_off",
            Type = MenuNodeType.App,
            IsEnabled = true,
            AppDetails = new AppItemDetails
            {
                LaunchType = LaunchType.AudioDeviceAction,
                Command = "mic:toggle"
            }
        });

        var audioOutputs = await GetAudioOutputDevicesAsync(cancellationToken).ConfigureAwait(false);
        var idx = 1;
        foreach (var (id, label) in audioOutputs.Take(6))
        {
            category.Children.Add(new MenuNode
            {
                Id = Guid.Parse($"eeeeeeee-ffff-0000-1111-0000000001{idx++:00}"),
                Name = $"Audio: {label}",
                IconPath = "builtin:headphones",
                Type = MenuNodeType.App,
                IsEnabled = true,
                AppDetails = new AppItemDetails
                {
                    LaunchType = LaunchType.AudioDeviceAction,
                    Command = $"sink:{id}"
                }
            });
        }

        if (audioOutputs.Count == 0)
        {
            category.Children.Add(new MenuNode
            {
                Id = Guid.Parse("eeeeeeee-ffff-0000-1111-000000000041"),
                Name = "Sound Settings",
                IconPath = "builtin:speaker",
                Type = MenuNodeType.App,
                IsEnabled = true,
                AppDetails = new AppItemDetails
                {
                    LaunchType = LaunchType.AudioDeviceAction,
                    Command = "os_sound_settings"
                }
            });
        }

        var dispIdx = 1;
        foreach (var disp in displayNames.Where(d => !string.IsNullOrWhiteSpace(d)).Distinct(StringComparer.OrdinalIgnoreCase).Take(4))
        {
            category.Children.Add(new MenuNode
            {
                Id = Guid.Parse($"eeeeeeee-ffff-0000-1111-0000000002{dispIdx++:00}"),
                Name = $"Screen: {disp}",
                IconPath = "builtin:tv",
                Type = MenuNodeType.App,
                IsEnabled = true,
                AppDetails = new AppItemDetails
                {
                    LaunchType = LaunchType.DisplayAction,
                    Command = $"screen:{disp}"
                }
            });
        }

        category.Children.Add(new MenuNode
        {
            Id = Guid.Parse("eeeeeeee-ffff-0000-1111-000000000042"),
            Name = "Display Settings",
            IconPath = "builtin:desktop",
            Type = MenuNodeType.App,
            IsEnabled = true,
            AppDetails = new AppItemDetails
            {
                LaunchType = LaunchType.DisplayAction,
                Command = "os_display_settings"
            }
        });

        return category;
    }

    public async Task<LaunchResult> ExecuteAudioActionAsync(string action, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(action))
            return LaunchResult.Fail("Audio action is empty.");

        try
        {
            if (action.Equals("mic:toggle", StringComparison.OrdinalIgnoreCase))
                return await ToggleMicAsync(cancellationToken).ConfigureAwait(false);

            if (action.Equals("os_sound_settings", StringComparison.OrdinalIgnoreCase))
                return OpenSoundSettings();

            if (action.StartsWith("sink:", StringComparison.OrdinalIgnoreCase))
            {
                var target = action["sink:".Length..].Trim();
                return await SelectAudioOutputAsync(target, cancellationToken).ConfigureAwait(false);
            }

            return LaunchResult.Fail($"Unknown audio action: {action}");
        }
        catch (Exception ex)
        {
            return LaunchResult.Fail($"Audio action failed: {ex.Message}");
        }
    }

    public Task<LaunchResult> ExecuteDisplayActionAsync(string action, CancellationToken cancellationToken = default)
    {
        if (action.Equals("os_display_settings", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(OpenDisplaySettings());

        return Task.FromResult(LaunchResult.Ok());
    }

    private async Task<List<(string Id, string Label)>> GetAudioOutputDevicesAsync(CancellationToken ct)
    {
        var list = new List<(string Id, string Label)>();
        if (_platform.IsLinux)
        {
            if (_commandChecker.IsCommandAvailable("pactl"))
            {
                var output = await RunAndReadAsync("pactl", new[] { "list", "short", "sinks" }, ct).ConfigureAwait(false);
                foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = line.Split('\t', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2)
                        list.Add((parts[1].Trim(), ShortenAudioName(parts[1].Trim())));
                }
            }
            return list;
        }

        if (_platform.IsMacOS)
        {
            if (_commandChecker.IsCommandAvailable("SwitchAudioSource"))
            {
                var output = await RunAndReadAsync("SwitchAudioSource", new[] { "-a", "-t", "output" }, ct).ConfigureAwait(false);
                foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    list.Add((line, line));
                return list;
            }

            var json = await RunAndReadAsync("/usr/sbin/system_profiler", new[] { "SPAudioDataType", "-json" }, ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(json))
            {
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("SPAudioDataType", out var arr))
                    {
                        foreach (var group in arr.EnumerateArray())
                        {
                            if (!group.TryGetProperty("_items", out var items))
                                continue;
                            foreach (var item in items.EnumerateArray())
                            {
                                if (item.TryGetProperty("coreaudio_output_source", out _) &&
                                    item.TryGetProperty("_name", out var nameProp) &&
                                    nameProp.GetString() is { } name &&
                                    !string.IsNullOrWhiteSpace(name))
                                {
                                    list.Add((name, name));
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Ignore malformed profiler output.
                }
            }
            return list;
        }

        if (_platform.IsWindows)
        {
            var output = await RunAndReadAsync("powershell", new[]
            {
                "-NoProfile", "-Command",
                "Get-CimInstance Win32_SoundDevice | Where-Object { $_.Status -eq 'OK' } | Select-Object -ExpandProperty Name"
            }, ct).ConfigureAwait(false);
            foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                list.Add((line, line));
        }

        return list;
    }

    private async Task<LaunchResult> SelectAudioOutputAsync(string target, CancellationToken ct)
    {
        if (_platform.IsLinux && _commandChecker.IsCommandAvailable("pactl"))
        {
            await RunAndReadAsync("pactl", new[] { "set-default-sink", target }, ct).ConfigureAwait(false);
            return LaunchResult.Ok();
        }

        if (_platform.IsMacOS && _commandChecker.IsCommandAvailable("SwitchAudioSource"))
        {
            await RunAndReadAsync("SwitchAudioSource", new[] { "-s", target }, ct).ConfigureAwait(false);
            return LaunchResult.Ok();
        }

        return OpenSoundSettings();
    }

    private async Task<LaunchResult> ToggleMicAsync(CancellationToken ct)
    {
        if (_platform.IsLinux)
        {
            if (_commandChecker.IsCommandAvailable("wpctl"))
            {
                await RunAndReadAsync("wpctl", new[] { "set-mute", "@DEFAULT_AUDIO_SOURCE@", "toggle" }, ct).ConfigureAwait(false);
                return LaunchResult.Ok();
            }
            if (_commandChecker.IsCommandAvailable("pactl"))
            {
                await RunAndReadAsync("pactl", new[] { "set-source-mute", "@DEFAULT_SOURCE@", "toggle" }, ct).ConfigureAwait(false);
                return LaunchResult.Ok();
            }
        }
        else if (_platform.IsMacOS)
        {
            await RunAndReadAsync("/usr/bin/osascript", new[]
            {
                "-e",
                "set curVol to input volume of (get volume settings)\nif curVol > 0 then\nset volume input volume 0\nelse\nset volume input volume 80\nend if"
            }, ct).ConfigureAwait(false);
            return LaunchResult.Ok();
        }

        return OpenSoundSettings();
    }

    private LaunchResult OpenSoundSettings()
    {
        if (_platform.IsWindows)
            return StartUri("ms-settings:sound");
        if (_platform.IsMacOS)
            return StartUri("x-apple.systempreferences:com.apple.Sound-Settings.extension");
        if (_commandChecker.IsCommandAvailable("gnome-control-center"))
            return StartDetached("gnome-control-center", "sound");
        if (_commandChecker.IsCommandAvailable("pavucontrol"))
            return StartDetached("pavucontrol", string.Empty);
        return LaunchResult.Fail("Could not open OS sound settings.");
    }

    private LaunchResult OpenDisplaySettings()
    {
        if (_platform.IsWindows)
            return StartUri("ms-settings:display");
        if (_platform.IsMacOS)
            return StartUri("x-apple.systempreferences:com.apple.Displays-Settings.extension");
        if (_commandChecker.IsCommandAvailable("gnome-control-center"))
            return StartDetached("gnome-control-center", "display");
        if (_commandChecker.IsCommandAvailable("systemsettings"))
            return StartDetached("systemsettings", "kcm_kscreen");
        return LaunchResult.Fail("Could not open OS display settings.");
    }

    private static LaunchResult StartUri(string uri)
    {
        Process.Start(new ProcessStartInfo { FileName = uri, UseShellExecute = true });
        return LaunchResult.Ok();
    }

    private static LaunchResult StartDetached(string bin, string arg)
    {
        var psi = new ProcessStartInfo { FileName = bin, UseShellExecute = false };
        if (!string.IsNullOrEmpty(arg))
            psi.ArgumentList.Add(arg);
        Process.Start(psi);
        return LaunchResult.Ok();
    }

    private static string ShortenAudioName(string raw)
    {
        var clean = Regex.Replace(raw, @"^(alsa_output|bluez_output)\.", "", RegexOptions.IgnoreCase);
        return clean.Length > 22 ? clean[..22] : clean;
    }

    private static async Task<string> RunAndReadAsync(string fileName, string[] args, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);

            using var proc = Process.Start(psi);
            if (proc is null)
                return string.Empty;

            var output = await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false);
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return output;
        }
        catch
        {
            return string.Empty;
        }
    }
}
