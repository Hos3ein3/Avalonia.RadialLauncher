using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace RadialLauncher.App.Services;

/// <summary>Plays one sound file in a loop (menu background sound) with the OS' own audio tools; Stop() ends it at once.</summary>
public sealed class BackgroundSoundService
{
    private CancellationTokenSource? _cts;
    private Process? _process;
    private string? _current;
    private Timer? _winLoop;

    public bool IsPlaying => _cts is not null;
    public string? CurrentPath => _current;

    public void Start(string path)
    {
        if (!File.Exists(path))
            return;
        if (IsPlaying && string.Equals(_current, path, StringComparison.Ordinal))
            return;

        Stop();
        _current = path;
        var cts = _cts = new CancellationTokenSource();

        if (OperatingSystem.IsWindows())
        {
            mci("close radialbgm");
            mci($"open \"{path}\" alias radialbgm");
            mci("play radialbgm repeat");
            // Not every format honours "repeat": when the sound reports it has stopped, start it again.
            _winLoop = new Timer(_ =>
            {
                if (cts.IsCancellationRequested)
                    return;
                var buf = new StringBuilder(64);
                if (mciSendString("status radialbgm mode", buf, buf.Capacity, IntPtr.Zero) == 0 && buf.ToString().Equals("stopped", StringComparison.OrdinalIgnoreCase))
                    mci("play radialbgm from 0");
            }, null, 800, 800);
            return;
        }

        _ = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                var started = DateTime.UtcNow;
                try
                {
                    var p = StartPlayer(path);
                    if (p is null)
                        return;
                    _process = p;
                    if (cts.IsCancellationRequested)
                    {
                        try { p.Kill(entireProcessTree: true); } catch { }
                        return;
                    }

                    await p.WaitForExitAsync(cts.Token);
                }
                catch (OperationCanceledException) { return; }
                catch { return; }

                if ((DateTime.UtcNow - started).TotalSeconds < 1)
                    return;     // the player failed straight away; do not spin
            }
        });
    }

    public void Stop()
    {
        var cts = _cts;
        _cts = null;
        _current = null;
        cts?.Cancel();
        _winLoop?.Dispose();
        _winLoop = null;
        if (OperatingSystem.IsWindows())
        {
            mci("stop radialbgm");
            mci("close radialbgm");
        }

        try
        {
            if (_process is { HasExited: false } p)
                p.Kill(entireProcessTree: true);
        }
        catch { }
        _process = null;
    }

    private static Process? StartPlayer(string file)
    {
        (string Binary, string[] Args)[] candidates = OperatingSystem.IsMacOS()
            ? new[] { ("/usr/bin/afplay", new[] { file }) }
            : new[]
            {
                ("ffplay", new[] { "-nodisp", "-autoexit", "-loglevel", "quiet", file }),
                ("mpv", new[] { "--no-video", "--really-quiet", file }),
                ("cvlc", new[] { "--play-and-exit", "--intf", "dummy", file }),
                ("pw-play", new[] { file }),
                ("paplay", new[] { file }),
                ("aplay", new[] { file })
            };

        foreach (var (binary, args) in candidates)
        {
            try
            {
                var psi = new ProcessStartInfo { FileName = binary, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var a in args)
                    psi.ArgumentList.Add(a);
                if (Process.Start(psi) is { } p)
                    return p;
            }
            catch { }
        }

        return null;
    }

    private static void mci(string command) => mciSendString(command, null, 0, IntPtr.Zero);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, StringBuilder? buffer, int bufferSize, IntPtr hwndCallback);
}
