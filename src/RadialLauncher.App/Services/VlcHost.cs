using LibVLCSharp.Shared;

namespace RadialLauncher.App.Services;

/// <summary>The one shared LibVLC instance (startup video, gallery player). Needs the free VLC player installed (Windows can also bundle it).</summary>
public static class VlcHost
{
    private static LibVLC? _libVlc;
    private static bool _initTried;
    public static string? LastError { get; private set; }

    public static LibVLC? Instance => EnsureLibVlc() ? _libVlc : null;

    public static bool EnsureLibVlc()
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
            LastError = "Playing sound and video needs the free VLC player (videolan.org; Linux: 'sudo apt install vlc' / 'sudo dnf install vlc'). " + ex.Message;
            return false;
        }
    }
}
