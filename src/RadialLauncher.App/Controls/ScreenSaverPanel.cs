using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>Settings → Screen saver. Every control is a plain focusable one, so the controller (D-pad, A, LB/RB) can drive all of it.</summary>
public sealed class ScreenSaverPanel : UserControl
{
    private ScreenSaverSettings _s = new();
    private ScreenSaverService? _service;
    private bool _loading;
    public event Action? Changed;
    public Func<string>? FolderProvider { get; set; }
    private readonly TextBlock _where = new() { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
    public Button AddPictures { get; } = new() { Content = "Add pictures…", MinHeight = 42, Margin = new Thickness(0, 0, 8, 6) };
    public Button OpenFolder { get; } = new() { Content = "Open the screen saver folder", MinHeight = 42, Margin = new Thickness(0, 0, 8, 6) };

    public CheckBox EnabledBox { get; } = new() { Content = "Turn the screen saver on" };
    public NumericUpDown Minutes { get; } = new() { Minimum = 1, Maximum = 240, Increment = 1, Value = 10, Width = 140, FormatString = "0" };
    public ComboBox ModeBox { get; } = new() { MinWidth = 220, ItemsSource = new[] { "Built-in animation", "Picture slideshow" } };
    public ComboBox AnimationBox { get; } = new() { MinWidth = 260, ItemsSource = ScreenSaverAnimations.All.Select(a => a.Name).ToList() };
    public TextBox Folder { get; } = new() { MinWidth = 320, Watermark = "Empty = the screen saver folder" };
    public NumericUpDown Seconds { get; } = new() { Minimum = 2, Maximum = 120, Increment = 1, Value = 8, Width = 140, FormatString = "0" };
    public CheckBox Shuffle { get; } = new() { Content = "Shuffle the pictures" };
    public CheckBox KenBurns { get; } = new() { Content = "Slow zoom on every picture" };
    public CheckBox Clock { get; } = new() { Content = "Show a clock (it moves a little every minute)" };
    public CheckBox NotInGame { get; } = new() { Content = "Never start while a game is running" };
    public Slider Dim { get; } = new() { Minimum = 0, Maximum = 80, Width = 260 };
    public Button Preview { get; } = new() { Content = "Preview now", MinHeight = 42, MinWidth = 150 };
    private readonly TextBlock _animText = new() { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };

    public ScreenSaverPanel()
    {
        Row Make(string label, Control c) => new(label, c);
        var card = new Border { Padding = new Thickness(16) };
        card.Classes.Add("card");
        card.Child = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Screen saver", FontSize = 17, FontWeight = FontWeight.SemiBold },
                new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                    Text = "Starts when the mouse, keyboard and controller have all been idle. Any key, click, mouse move or controller button ends it. " +
                           "Choose a built-in animation or a slideshow of your own pictures (add them below)."
                },
                EnabledBox,
                Make("Start after (minutes)", Minutes),
                Make("What to show", ModeBox),
                Make("Animation", new StackPanel { Spacing = 4, Children = { AnimationBox, _animText } }),
                Make("Picture folder", Folder),
                _where,
                new WrapPanel { Children = { AddPictures, OpenFolder } },
                Make("Seconds per picture", Seconds),
                Shuffle, KenBurns, Clock, NotInGame,
                Make("Darken (%)", Dim),
                Preview
            }
        };
        Content = new ScrollViewer
        {
            Content = new StackPanel { Margin = new Thickness(0, 10, 0, 0), Children = { card } },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 14, 40)
        };

        EnabledBox.IsCheckedChanged += (_, _) => Push(() => _s.Enabled = EnabledBox.IsChecked == true);
        Minutes.ValueChanged += (_, _) => Push(() => _s.IdleMinutes = (int)(Minutes.Value ?? 10));
        ModeBox.SelectionChanged += (_, _) => Push(() => _s.Mode = ModeBox.SelectedIndex == 1 ? ScreenSaverMode.Slideshow : ScreenSaverMode.Animation);
        AnimationBox.SelectionChanged += (_, _) => Push(() =>
        {
            var a = ScreenSaverAnimations.All.ElementAtOrDefault(AnimationBox.SelectedIndex);
            if (a is not null) { _s.AnimationId = a.Id; _animText.Text = a.Description; }
        });
        Folder.TextChanged += (_, _) => Push(() => _s.SlideshowFolder = Folder.Text?.Trim() ?? string.Empty);
        Seconds.ValueChanged += (_, _) => Push(() => _s.SlideSeconds = (int)(Seconds.Value ?? 8));
        Shuffle.IsCheckedChanged += (_, _) => Push(() => _s.Shuffle = Shuffle.IsChecked == true);
        KenBurns.IsCheckedChanged += (_, _) => Push(() => _s.KenBurns = KenBurns.IsChecked == true);
        Clock.IsCheckedChanged += (_, _) => Push(() => _s.ShowClock = Clock.IsChecked == true);
        NotInGame.IsCheckedChanged += (_, _) => Push(() => _s.NotWhileGameRunning = NotInGame.IsChecked == true);
        Dim.ValueChanged += (_, _) => Push(() => _s.DimPercent = (int)Dim.Value);
        Preview.Click += (_, _) => _service?.Preview();
        OpenFolder.Click += (_, _) =>
        {
            try
            {
                var dir = FolderProvider?.Invoke();
                if (string.IsNullOrEmpty(dir)) return;
                Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch { }
        };
        AddPictures.Click += async (_, _) =>
        {
            var dir = FolderProvider?.Invoke();
            if (string.IsNullOrEmpty(dir) || TopLevel.GetTopLevel(this) is not { } top) return;
            var files = await top.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = "Add pictures to the screen saver", AllowMultiple = true,
                FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType("Pictures") { Patterns = SplashAssetsService.ImageFilePatterns } }
            });
            Directory.CreateDirectory(dir);
            foreach (var f in files)
            {
                try { File.Copy(f.Path.LocalPath, Path.Combine(dir, Path.GetFileName(f.Path.LocalPath)), overwrite: false); } catch { }
            }
            ShowWhere();
        };
    }

    private sealed class Row : StackPanel
    {
        public Row(string label, Control c)
        {
            Spacing = 4;
            Children.Add(new TextBlock { Text = label, FontSize = 12, Opacity = 0.8 });
            Children.Add(c);
        }
    }

    private void Push(Action apply)
    {
        if (_loading)
            return;
        apply();
        Changed?.Invoke();
    }

    public void Load(ScreenSaverSettings settings, ScreenSaverService? service)
    {
        _s = settings;
        _service = service;
        _loading = true;
        EnabledBox.IsChecked = _s.Enabled;
        Minutes.Value = _s.IdleMinutes;
        ModeBox.SelectedIndex = _s.Mode == ScreenSaverMode.Slideshow ? 1 : 0;
        var idx = ScreenSaverAnimations.All.ToList().FindIndex(a => string.Equals(a.Id, _s.AnimationId, StringComparison.OrdinalIgnoreCase));
        AnimationBox.SelectedIndex = Math.Max(0, idx);
        _animText.Text = ScreenSaverAnimations.Find(_s.AnimationId).Description;
        Folder.Text = _s.SlideshowFolder;
        Seconds.Value = _s.SlideSeconds;
        Shuffle.IsChecked = _s.Shuffle;
        KenBurns.IsChecked = _s.KenBurns;
        Clock.IsChecked = _s.ShowClock;
        NotInGame.IsChecked = _s.NotWhileGameRunning;
        Dim.Value = _s.DimPercent;
        _loading = false;
        ShowWhere();
    }

    private void ShowWhere()
    {
        var dir = FolderProvider?.Invoke();
        if (string.IsNullOrEmpty(dir)) { _where.Text = string.Empty; return; }
        var n = Directory.Exists(dir) ? Directory.EnumerateFiles(dir).Count(f => SplashAssetsService.ImageExtensions.Contains(Path.GetExtension(f))) : 0;
        _where.Text = $"Used when the picture folder is empty: {dir}  ({n} pictures)";
    }
}
