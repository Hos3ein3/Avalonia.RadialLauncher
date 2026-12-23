using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using LibVLCSharp.Avalonia;
using LibVLCSharp.Shared;

namespace RadialLauncher.App.Views;

/// <summary>Borderless full-screen video (startup video). Any key, click or controller button skips it; it closes itself at the end.</summary>
public sealed class SplashVideoWindow : Window
{
    private static LibVLC? _libVlc;
    private static bool _initTried;
    private MediaPlayer? _player;
    private Media? _media;
    private bool _closing;

    public static string? LastError { get; private set; }

    /// <summary>VLC runtime available? (Windows ships with the app; Linux / macOS need VLC installed.)</summary>
    private static bool EnsureLibVlc()
    {
        if (_libVlc is not null)
            return true;
        if (_initTried)
            return false;
        _initTried = true;
        try
        {
            string? vlcDir = null;
            if (OperatingSystem.IsMacOS() && Directory.Exists("/Applications/VLC.app/Contents/MacOS/lib"))
                vlcDir = "/Applications/VLC.app/Contents/MacOS/lib";
            else if (OperatingSystem.IsWindows())
                vlcDir = new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "libvlc", "win-x64"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VideoLAN", "VLC"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "VideoLAN", "VLC")
                }.FirstOrDefault(d => File.Exists(Path.Combine(d, "libvlc.dll")));

            if (vlcDir is not null)
                LibVLCSharp.Shared.Core.Initialize(vlcDir);
            else
                LibVLCSharp.Shared.Core.Initialize();
            _libVlc = new LibVLC("--no-video-title-show", "--quiet");
            return true;
        }
        catch (Exception ex)
        {
            LastError = "Video playback needs VLC (libvlc). " + "Install the free VLC player (videolan.org; Linux: 'sudo apt install vlc' / 'sudo dnf install vlc'). " + ex.Message;
            return false;
        }
    }

    /// <summary>Completes when the last video window has closed (used to hold the menu back at startup).</summary>
    public static Task LastPlayback { get; private set; } = Task.CompletedTask;

    public static bool TryPlay(string? path)
    {
        LastError = null;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            LastError = "Video file not found.";
            return false;
        }

        if (!EnsureLibVlc())
            return false;

        try
        {
            var w = new SplashVideoWindow(path);
            var tcs = new TaskCompletionSource();
            w.Closed += (_, _) => tcs.TrySetResult();
            LastPlayback = tcs.Task;
            w.Show();
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            return false;
        }
    }

    private SplashVideoWindow(string path)
    {
        Title = "RadialLauncher";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        RadialLauncher.App.Services.WindowFocusHelper.PositionFullScreen(this, new RadialLauncher.Core.Models.AppSettings());
        Topmost = true;
        ShowInTaskbar = false;
        Background = Brushes.Black;
        Cursor = new Cursor(StandardCursorType.None);

        _player = new MediaPlayer(_libVlc!);
        _media = new Media(_libVlc!, new Uri(path));
        var view = new VideoView { MediaPlayer = _player };
        Content = view;

        _player.EndReached += (_, _) => Dispatcher.UIThread.Post(CloseOnce);
        _player.EncounteredError += (_, _) => Dispatcher.UIThread.Post(CloseOnce);
        KeyDown += (_, _) => CloseOnce();
        PointerPressed += (_, _) => CloseOnce();
        Opened += (_, _) =>
        {
            // Playing must start after the native surface exists.
            Dispatcher.UIThread.Post(() => _player?.Play(_media!), DispatcherPriority.Background);
            Activate();
        };
        IDisposable? reg = null;
        Opened += (_, _) => reg = RadialLauncher.App.Services.SplashSkipHub.Register(() => Dispatcher.UIThread.Post(CloseOnce));
        Closed += (_, _) => { reg?.Dispose(); Dispose(); };
    }

    private void CloseOnce()
    {
        if (_closing)
            return;
        _closing = true;
        Close();
    }

    private void Dispose()
    {
        var player = _player;
        var media = _media;
        _player = null;
        _media = null;
        // Stopping inside the VLC callback thread deadlocks; do it off the UI thread.
        _ = Task.Run(() =>
        {
            try { player?.Stop(); player?.Dispose(); media?.Dispose(); } catch { }
        });
    }
}
