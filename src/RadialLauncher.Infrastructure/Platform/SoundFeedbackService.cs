using System.Diagnostics;
using System.Runtime.InteropServices;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Infrastructure.Platform;

public sealed class SoundFeedbackService : ISoundFeedbackService
{
    private readonly IPlatformService _platform;
    private readonly ICommandAvailabilityChecker _commandChecker;
    private readonly byte[] _alarmWav;
    private string? _alarmPath;
    private readonly Dictionary<string, string> _paths = new();
    private readonly Dictionary<string, byte[]?> _cache = new();
    private volatile string _profile = "soft";
    private string? _linuxPlayer;
    private DateTime _lastHoverUtc = DateTime.MinValue;

    public SoundFeedbackService(IPlatformService platform, ICommandAvailabilityChecker commandChecker)
    {
        _platform = platform;
        _commandChecker = commandChecker;
        _alarmWav = GenerateChimeWav();
    }

    public void PlayHover()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastHoverUtc).TotalMilliseconds < 45)
            return;
        _lastHoverUtc = now;

        PlayProfile(_profile, click: false);
    }

    public void PlayClick() => PlayProfile(_profile, click: true);

    public void PlayAlarm() => PlayInternal(_alarmWav, "alarm.wav", ref _alarmPath);

    public string Profile
    {
        get => _profile;
        set => _profile = NavigationSounds.IsKnown(value) ? NavigationSounds.Find(value).Id : "soft";
    }

    public void Preview(string profileId)
    {
        var id = NavigationSounds.IsKnown(profileId) ? NavigationSounds.Find(profileId).Id : "soft";
        PlayProfile(id, click: false);
        _ = Task.Delay(320).ContinueWith(_ => PlayProfile(id, click: true));
    }

    private void PlayProfile(string id, bool click)
    {
        byte[]? wav;
        lock (_cache)
        {
            var key = id + (click ? ":click" : ":hover");
            if (!_cache.TryGetValue(key, out wav))
                _cache[key] = wav = NavigationSoundSynth.Wav(id, click);
        }

        if (wav is null)
            return;       // the silent profile
        var name = $"{id}-{(click ? "click" : "hover")}.wav";
        string? cached;
        lock (_paths) _paths.TryGetValue(name, out cached);
        PlayInternal(wav, name, ref cached);
    }

    private void PlayInternal(byte[] wavBytes, string fileName, ref string? cachedPath)
    {
        var pathSnapshot = cachedPath;
        _ = Task.Run(() =>
        {
            try
            {
                if (_platform.IsWindows)
                {
                    // SND_ASYNC returns at once and keeps reading the buffer while it plays, so the sound must live in memory that
                    // never moves or is freed. (A managed byte[] is only pinned for the call, which made this silent before.)
                    PlaySoundMemory(NativeWav(wavBytes), IntPtr.Zero, SND_MEMORY | SND_ASYNC | SND_NODEFAULT);
                    return;
                }

                var filePath = EnsureWavFile(wavBytes, fileName, pathSnapshot);
                if (filePath is null)
                    return;

                if (_platform.IsMacOS)
                {
                    StartDetached("/usr/bin/afplay", filePath);
                    return;
                }

                if (_platform.IsLinux)
                {
                    _linuxPlayer ??= new[] { "pw-play", "paplay", "aplay" }
                        .FirstOrDefault(p => _commandChecker.IsCommandAvailable(p)) ?? string.Empty;

                    if (!string.IsNullOrEmpty(_linuxPlayer))
                        StartDetached(_linuxPlayer, filePath);
                }
            }
            catch
            {
                // Sound feedback is strictly best-effort.
            }
        });
    }

    private const uint SND_ASYNC = 0x0001, SND_NODEFAULT = 0x0002, SND_MEMORY = 0x0004;
    private readonly Dictionary<byte[], IntPtr> _nativeWavs = new();

    private IntPtr NativeWav(byte[] wav)
    {
        lock (_nativeWavs)
        {
            if (!_nativeWavs.TryGetValue(wav, out var ptr))
            {
                ptr = Marshal.AllocHGlobal(wav.Length);
                Marshal.Copy(wav, 0, ptr, wav.Length);
                _nativeWavs[wav] = ptr; // kept for the life of the app (three tiny sounds)
            }

            return ptr;
        }
    }

    private string? EnsureWavFile(byte[] wavBytes, string fileName, string? cached)
    {
        if (!string.IsNullOrEmpty(cached) && File.Exists(cached))
            return cached;

        var dir = Path.Combine(_platform.GetAppDataDirectory(), "sounds");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, fileName);
        if (!File.Exists(path))
            File.WriteAllBytes(path, wavBytes);

        if (fileName == "alarm.wav") _alarmPath = path;
        else lock (_paths) _paths[fileName] = path;
        return path;
    }

    private static void StartDetached(string binary, string arg)
    {
        var psi = new ProcessStartInfo
        {
            FileName = binary,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add(arg);
        using var _ = Process.Start(psi);
    }

    private static byte[] GenerateToneWav(double frequencyHz, int durationMs, double amplitude)
    {
        const int sampleRate = 22050;
        var sampleCount = (sampleRate * durationMs) / 1000;
        var dataSize = sampleCount * 2;
        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);

        bw.Write("RIFF"u8);
        bw.Write(36 + dataSize);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)1); // Mono
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataSize);

        for (var i = 0; i < sampleCount; i++)
        {
            var t = i / (double)sampleRate;
            var envelope = 1.0 - (i / (double)sampleCount); // Quick decay
            var sample = Math.Sin(2.0 * Math.PI * frequencyHz * t) * amplitude * envelope;
            bw.Write((short)(sample * short.MaxValue));
        }

        return ms.ToArray();
    }

    private static byte[] GenerateChimeWav()
    {
        const int sampleRate = 22050;
        const int noteSamples = (sampleRate * 220) / 1000;
        double[] freqs = [659.25, 880.0, 1046.5];
        var totalSamples = noteSamples * freqs.Length;
        var dataSize = totalSamples * 2;
        using var ms = new MemoryStream(44 + dataSize);
        using var bw = new BinaryWriter(ms);

        bw.Write("RIFF"u8);
        bw.Write(36 + dataSize);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataSize);

        for (var n = 0; n < freqs.Length; n++)
        {
            var freq = freqs[n];
            for (var i = 0; i < noteSamples; i++)
            {
                var t = i / (double)sampleRate;
                var env = 1.0 - (i / (double)noteSamples);
                var sample = Math.Sin(2.0 * Math.PI * freq * t) * 0.45 * env;
                bw.Write((short)(sample * short.MaxValue));
            }
        }

        return ms.ToArray();
    }

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", CharSet = CharSet.Unicode)]
    private static extern bool PlaySoundMemory(IntPtr pszSound, IntPtr hmod, uint fdwSound);
}
