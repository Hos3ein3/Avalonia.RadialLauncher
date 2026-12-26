using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LibVLCSharp.Avalonia;
using LibVLCSharp.Shared;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>
/// The built-in sound and video player (not the operating system's): playlist of the folder, play / pause, seek, volume, loop.
/// Full-screen video with a control bar below it. Keyboard, mouse and controller. Needs the VLC engine installed.
/// </summary>
public sealed class MediaPlayerWindow : Window
{
    private readonly IReadOnlyList<string> _files;
    private readonly bool _video;
    private int _index;
    private MediaPlayer? _player;
    private Media? _media;
    private readonly TextBlock _title = new() { Foreground = Brushes.White, FontSize = 20, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1000, MinWidth = 320 };
    private readonly Slider _volume = new() { Minimum = 0, Maximum = 100, Value = 80, Width = 120 };
    private readonly TextBlock _time = new() { Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, MinWidth = 110 };
    private readonly Button _playBtn = new() { Content = "Pause", MinHeight = 44, MinWidth = 90 };
    private readonly ToggleButton _loop = new() { Content = "Loop", MinHeight = 44, MinWidth = 80 };
    private DispatcherTimer? _timer;
    private bool _seeking;
    private bool _closed;

    public static bool Open(IReadOnlyList<string> files, int index, bool video, AppSettings? settings)
    {
        if (!VlcHost.EnsureLibVlc())
        {
            Dispatcher.UIThread.Post(() => ShowMessage(VlcHost.LastError ?? "VLC is not available.", settings));
            return false;
        }

        new MediaPlayerWindow(files, index, video, settings).Show();
        return true;
    }

    private static void ShowMessage(string text, AppSettings? settings)
    {
        var ok = new Button { Content = "OK", MinWidth = 100, MinHeight = 44 };
        Window dialog = null!;
        ok.Click += (_, _) => dialog.Close();
        var card = new Border
        {
            Width = 460,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(20),
            Background = DialogOverlay.CardSurfaceBrush(settings ?? new AppSettings()),
            Child = new StackPanel { Spacing = 14, Children = { new TextBlock { Text = "Player engine missing", FontSize = 18, FontWeight = FontWeight.SemiBold }, new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 }, ok } }
        };
        dialog = DialogOverlay.Create("Player", card, settings ?? new AppSettings(), null);
        dialog.Show();
    }

    private MediaPlayerWindow(IReadOnlyList<string> files, int index, bool video, AppSettings? settings)
    {
        _files = files;
        _video = video;
        _index = Math.Clamp(index, 0, Math.Max(0, files.Count - 1));
        Title = "Gallery player";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = Brushes.Black;
        WindowFocusHelper.PositionFullScreen(this, settings ?? new AppSettings());
        WindowFocusHelper.ApplyHideShell(this, settings ?? new AppSettings());
        DialogOverlay.Register(this, always: true, Controller);

        _player = new MediaPlayer(VlcHost.Instance!) { Volume = 80 };
        _player.EndReached += (_, _) => Dispatcher.UIThread.Post(OnEnded);

        Control stage;
        if (_video)
            stage = new VideoView { MediaPlayer = _player };
        else
            stage = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 18,
                Children =
                {
                    new PathIcon { Data = BuiltInIcons.GetGeometry("builtin:music"), Width = 160, Height = 160, Foreground = Brushes.White, Opacity = 0.9, HorizontalAlignment = HorizontalAlignment.Center },
                    _title
                }
            };

        void Wire(Button b, Action a) => b.Click += (_, _) => a();
        var prev = new Button { Content = "◀◀", MinHeight = 44, MinWidth = 60 }; Wire(prev, () => Play(_index - 1));
        var next = new Button { Content = "▶▶", MinHeight = 44, MinWidth = 60 }; Wire(next, () => Play(_index + 1));
        var back10 = new Button { Content = "−10 s", MinHeight = 44, MinWidth = 70 }; Wire(back10, () => Skip(-10000));
        var fwd10 = new Button { Content = "+10 s", MinHeight = 44, MinWidth = 70 }; Wire(fwd10, () => Skip(10000));
        var close = new Button { Content = "Close", MinHeight = 44, MinWidth = 90 }; Wire(close, Close);
        Wire(_playBtn, TogglePause);
        _seek.PointerPressed += (_, _) => _seeking = true;
        _seek.PointerReleased += (_, _) => { _seeking = false; if (_player is not null) _player.Position = (float)(_seek.Value / 1000.0); };
        _volume.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty && _player is not null) _player.Volume = (int)_volume.Value; };

        var bar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(235, 18, 18, 22)),
            Padding = new Thickness(20, 12),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    _video ? _title : new Border { Height = 0 },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, Children = { _time, _seek } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center, Children = { prev, back10, _playBtn, fwd10, next, _loop, new TextBlock { Text = "Volume", Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center }, _volume, close } }
                }
            }
        };
        var dock = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(bar, Dock.Bottom);
        dock.Children.Add(bar);
        dock.Children.Add(stage);
        Content = dock;

        KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Space: TogglePause(); break;
                case Key.Left: Skip(-10000); break;
                case Key.Right: Skip(10000); break;
                case Key.Up: _volume.Value = Math.Min(100, _volume.Value + 10); break;
                case Key.Down: _volume.Value = Math.Max(0, _volume.Value - 10); break;
                case Key.PageUp: Play(_index - 1); break;
                case Key.PageDown: Play(_index + 1); break;
                case Key.Escape: case Key.Back: Close(); break;
            }
        };
        Opened += (_, _) =>
        {
            Activate();
            Dispatcher.UIThread.Post(() => Play(_index), DispatcherPriority.Background);
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (_, _) => Tick();
            _timer.Start();
        };
        Closed += (_, _) => Dispose();
    }

    private void Play(int index)
    {
        if (_player is null || _closed)
            return;
        _index = (index + _files.Count) % _files.Count;
        var path = _files[_index];
        var old = _media;
        _media = new Media(VlcHost.Instance!, new Uri(path));
        _player.Play(_media);
        old?.Dispose();
        _title.Text = Path.GetFileNameWithoutExtension(path) + (_files.Count > 1 ? $"   ({_index + 1} / {_files.Count})" : string.Empty);
        _playBtn.Content = "Pause";
    }

    private void OnEnded()
    {
        if (_closed || _player is null)
            return;
        if (_loop.IsChecked == true && _files.Count == 1)
            Play(_index);                 // loop the single file
        else if (_loop.IsChecked == true || _index < _files.Count - 1)
            Play(_index + 1);             // next; with loop on, the playlist wraps round
        else
            _playBtn.Content = "Play";
    }

    private void TogglePause()
    {
        if (_player is null)
            return;
        if (_player.IsPlaying)
        {
            _player.Pause();
            _playBtn.Content = "Play";
        }
        else
        {
            if (_player.State == VLCState.Ended || _player.State == VLCState.Stopped)
                Play(_index);
            else
                _player.Play();
            _playBtn.Content = "Pause";
        }
    }

    private void Skip(long ms)
    {
        if (_player is null)
            return;
        _player.Time = Math.Max(0, _player.Time + ms);
    }

    private void Tick()
    {
        if (_player is null || _closed)
            return;
        if (!_seeking)
            _seek.Value = Math.Clamp(_player.Position * 1000.0, 0, 1000);
        static string F(long ms) => TimeSpan.FromMilliseconds(Math.Max(0, ms)).ToString(ms >= 3600000 ? @"h\:mm\:ss" : @"m\:ss");
        _time.Text = $"{F(_player.Time)} / {F(_player.Length)}";
    }

    /// <summary>Controller: A play / pause, left / right seek 10 s, up / down volume, bumpers previous / next, Y loop, B closes.</summary>
    private bool Controller(string button)
    {
        switch (button)
        {
            case "FaceBottom": TogglePause(); return true;
            case "DpadLeft": Skip(-10000); return true;
            case "DpadRight": Skip(10000); return true;
            case "DpadUp": _volume.Value = Math.Min(100, _volume.Value + 10); return true;
            case "DpadDown": _volume.Value = Math.Max(0, _volume.Value - 10); return true;
            case "LB": Play(_index - 1); return true;
            case "RB": Play(_index + 1); return true;
            case "FaceTop": _loop.IsChecked = _loop.IsChecked != true; return true;
            case "FaceRight" or "Back" or "Start": Close(); return true;
        }

        return true;
    }

    private void Dispose()
    {
        _closed = true;
        _timer?.Stop();
        var player = _player;
        var media = _media;
        _player = null;
        _media = null;
        _ = Task.Run(() => { try { player?.Stop(); player?.Dispose(); media?.Dispose(); } catch { } });
    }
}
