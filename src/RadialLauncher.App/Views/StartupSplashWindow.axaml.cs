using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace RadialLauncher.App.Views;

public partial class StartupSplashWindow : Window
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".bmp"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".m4a", ".mp3", ".wav", ".ogg", ".aac", ".flac"
    };

    public StartupSplashWindow()
    {
        InitializeComponent();
    }

    public static void ShowIfAvailable()
    {
        var bitmap = TryLoadRandomAvailableBitmap();
        if (bitmap is null)
            return;

        var window = new StartupSplashWindow();
        var pxW = Math.Max(1, bitmap.PixelSize.Width);
        var pxH = Math.Max(1, bitmap.PixelSize.Height);
        var scale = Math.Min(1.0, Math.Min(560.0 / pxW, 560.0 / pxH));
        window.Width = Math.Round(pxW * scale);
        window.Height = Math.Round(pxH * scale);
        window.SplashImage.Source = bitmap;
        window.Closed += (_, _) => bitmap.Dispose();
        window.Show();
        PlayRandomSplashSound();
        _ = window.RunFadeSequenceAsync();
    }

    private async Task RunFadeSequenceAsync()
    {
        const int steps = 22;
        const int stepMs = 20; // ~440ms fade in/out

        for (var i = 1; i <= steps; i++)
        {
            CardBorder.Opacity = i / (double)steps;
            await Task.Delay(stepMs);
        }

        await Task.Delay(2400);

        for (var i = steps - 1; i >= 0; i--)
        {
            CardBorder.Opacity = i / (double)steps;
            await Task.Delay(stepMs);
        }

        await Dispatcher.UIThread.InvokeAsync(Close);
    }

    private static Bitmap? TryLoadRandomAvailableBitmap()
    {
        var (availableUris, availableFiles) = CollectAssets(
            ImageExtensions,
            fileName => !string.Equals(Path.GetFileNameWithoutExtension(fileName), "tray-icon", StringComparison.OrdinalIgnoreCase));

        try
        {
            if (availableUris.Count > 0)
            {
                var picked = availableUris[Random.Shared.Next(availableUris.Count)];
                using var stream = AssetLoader.Open(picked);
                return new Bitmap(stream);
            }

            if (availableFiles.Count > 0)
            {
                var picked = availableFiles[Random.Shared.Next(availableFiles.Count)];
                return new Bitmap(picked);
            }
        }
        catch
        {
            // Ignore corrupt/unreadable splash assets.
        }

        return null;
    }

    private static void PlayRandomSplashSound()
    {
        var (availableUris, availableFiles) = CollectAssets(AudioExtensions);
        if (availableUris.Count == 0 && availableFiles.Count == 0)
            return;

        _ = Task.Run(() =>
        {
            try
            {
                string? fileToPlay = null;
                if (availableUris.Count > 0)
                {
                    var picked = availableUris[Random.Shared.Next(availableUris.Count)];
                    var ext = Path.GetExtension(Uri.UnescapeDataString(picked.AbsolutePath));
                    if (string.IsNullOrEmpty(ext))
                        ext = ".m4a";

                    var tempDir = Path.Combine(Path.GetTempPath(), "RadialLauncher");
                    Directory.CreateDirectory(tempDir);
                    fileToPlay = Path.Combine(tempDir, $"splash-sound{ext}");

                    using var src = AssetLoader.Open(picked);
                    using var dst = File.Create(fileToPlay);
                    src.CopyTo(dst);
                }
                else if (availableFiles.Count > 0)
                {
                    fileToPlay = availableFiles[Random.Shared.Next(availableFiles.Count)];
                }

                if (string.IsNullOrEmpty(fileToPlay) || !File.Exists(fileToPlay))
                    return;

                PlayAudioFile(fileToPlay);
            }
            catch
            {
                // Splash sound is strictly best-effort.
            }
        });
    }

    private static void PlayAudioFile(string filePath)
    {
        if (OperatingSystem.IsMacOS())
        {
            StartAudioProcess("/usr/bin/afplay", new[] { filePath });
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            mciSendString("close splash", null, 0, IntPtr.Zero);
            mciSendString($"open \"{filePath}\" alias splash", null, 0, IntPtr.Zero);
            mciSendString("play splash", null, 0, IntPtr.Zero);
            return;
        }

        if (OperatingSystem.IsLinux())
        {
            (string Binary, string[] Args)[] candidates =
            [
                ("ffplay", new[] { "-nodisp", "-autoexit", "-loglevel", "quiet", filePath }),
                ("mpv", new[] { "--no-video", "--really-quiet", filePath }),
                ("cvlc", new[] { "--play-and-exit", "--intf", "dummy", filePath }),
                ("pw-play", new[] { filePath }),
                ("paplay", new[] { filePath }),
                ("aplay", new[] { filePath })
            ];

            foreach (var (binary, args) in candidates)
            {
                if (StartAudioProcess(binary, args))
                    break;
            }
        }
    }

    private static bool StartAudioProcess(string binary, string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = binary,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);

            return Process.Start(psi) is not null;
        }
        catch
        {
            return false;
        }
    }

    private static (List<Uri> Uris, List<string> Files) CollectAssets(
        HashSet<string> extensions,
        Func<string, bool>? includeFile = null)
    {
        var uris = new List<Uri>();
        var files = new List<string>();

        try
        {
            foreach (var uri in AssetLoader.GetAssets(new Uri("avares://RadialLauncher.App/Assets"), null))
            {
                var fileName = Path.GetFileName(Uri.UnescapeDataString(uri.AbsolutePath));
                var ext = Path.GetExtension(fileName);
                if (extensions.Contains(ext) && (includeFile is null || includeFile(fileName)))
                    uris.Add(uri);
            }
        }
        catch
        {
            // Fall back to scanning Assets directory on disk.
        }

        if (uris.Count == 0)
        {
            var assetsDir = Path.Combine(AppContext.BaseDirectory, "Assets");
            if (Directory.Exists(assetsDir))
            {
                foreach (var file in Directory.EnumerateFiles(assetsDir))
                {
                    var fileName = Path.GetFileName(file);
                    var ext = Path.GetExtension(fileName);
                    if (extensions.Contains(ext) && (includeFile is null || includeFile(fileName)))
                        files.Add(file);
                }
            }
        }

        return (uris, files);
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, System.Text.StringBuilder? buffer, int bufferSize, IntPtr hwndCallback);
}
