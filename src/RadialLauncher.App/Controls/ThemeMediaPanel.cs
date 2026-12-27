using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>
/// Settings → Themes → "Startup, loading &amp; sounds": pick a theme, then choose its startup splash (video, picture or built-in animation),
/// startup sound, loading screen and background sound. Anything left on "Use general" follows Features &amp; System.
/// All controls are plain focusable ones so the controller can drive them.
/// </summary>
public sealed class ThemeMediaPanel : UserControl
{
    private const string Own = "";
    private Dictionary<string, ThemeMediaSettings> _store = new();
    private IPlatformService? _platform;
    private Func<AppSettings>? _settings;
    private bool _loading;
    public event Action? Changed;

    public ComboBox ThemeBox { get; } = new() { MinWidth = 280, MinHeight = 40 };
    public ComboBox StartupBox { get; } = new() { MinWidth = 280, MinHeight = 40, ItemsSource = new[] { "Default (Features & System)", "Nothing", "Video", "Picture", "Built-in animation" } };
    public ComboBox AnimationBox { get; } = new() { MinWidth = 320, MinHeight = 40 };
    public ComboBox SoundBox { get; } = new() { MinWidth = 280, MinHeight = 40, ItemsSource = new[] { "Default (Features & System)", "No sound", "A random sound from my media", "Choose a sound file (theme related)", "The general sound (Features & System)" } };
    public ComboBox LoadingBox { get; } = new() { MinWidth = 280, MinHeight = 40, ItemsSource = new[] { "Default (Features & System)", "No loading screen", "Show a loading screen" } };
    public ComboBox LoadingAnimationBox { get; } = new() { MinWidth = 320, MinHeight = 40 };
    public NumericUpDown LoadingSeconds { get; } = new() { Minimum = 0, Maximum = 120, Increment = 1, Value = 0, Width = 140, FormatString = "0" };
    public ComboBox BackgroundBox { get; } = new() { MinWidth = 280, MinHeight = 40, ItemsSource = new[] { "Default (Features & System)", "No background sound", "Choose a sound file (theme related)", "The general music (Features & System)", "A random sound from my media" } };
    public ComboBox NavSoundBox { get; } = new() { MinWidth = 280, MinHeight = 40 };
    public Button NavPreviewButton { get; } = new() { Content = "Preview", MinHeight = 40, MinWidth = 110, Margin = new Thickness(8, 0, 0, 0) };
    public Button PreviewButton { get; } = new() { Content = "Preview this theme's startup", MinHeight = 42, Margin = new Thickness(0, 0, 8, 6) };
    public Button ResetButton { get; } = new() { Content = "Reset this theme to the general settings", MinHeight = 42, Margin = new Thickness(0, 0, 8, 6) };

    private readonly FileRow _video = new("Video file", "Choose a video…", false);
    private readonly FileRow _picture = new("Picture (empty = a random splash picture)", "Choose a picture…", true);
    private readonly FileRow _sound = new("Startup sound file", "Choose a sound…", false);
    private readonly FileRow _bgSound = new("Background sound file", "Choose a sound…", false);
    private readonly Control _navRow;
    private readonly Control _themeRow, _animRow, _loadingAnimRow, _loadingSecRow;
    private readonly TextBlock _summary = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Opacity = 0.9 };
    private readonly TextBlock _title;
    private string _styleKeys = string.Empty;

    /// <summary>Comma separated menu style names this section customizes (one = a fixed theme, several = a theme picker). Empty = all themes.</summary>
    public string StyleKeys { get => _styleKeys; set => _styleKeys = value ?? string.Empty; }
    private IReadOnlyList<MenuStyleMode> _styles = Array.Empty<MenuStyleMode>();

    private sealed class FileRow : StackPanel
    {
        public Button Choose { get; }
        public Button Clear { get; } = new() { Content = "Clear", MinHeight = 40, Margin = new Thickness(8, 0, 0, 0) };
        public TextBlock Name { get; } = new() { Opacity = 0.75, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        public bool Image { get; }

        public FileRow(string label, string button, bool image)
        {
            Image = image;
            Spacing = 4;
            Choose = new Button { Content = button, MinHeight = 40 };
            Children.Add(new TextBlock { Text = label, FontSize = 12, Opacity = 0.8 });
            Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { Choose, Clear, Name } });
        }

        public void Show(string path) => Name.Text = string.IsNullOrWhiteSpace(path) ? "(none)" : System.IO.Path.GetFileName(path);
    }

    public ThemeMediaPanel()
    {
        AnimationBox.ItemsSource = new[] { "This theme's own animation" }.Concat(SplashAnimations.All.Select(a => a.Name)).ToList();
        LoadingAnimationBox.ItemsSource = new[] { "Default (Features & System)" }.Concat(SplashAnimations.LoadingChoices.Select(a => a.Name)).ToList();

        _themeRow = Row("Theme", ThemeBox);
        _navRow = Row("Navigation sound", new StackPanel { Orientation = Orientation.Horizontal, Children = { NavSoundBox, NavPreviewButton } });
        _animRow = Row("Animation", AnimationBox);
        _loadingAnimRow = Row("Loading animation", LoadingAnimationBox);
        _loadingSecRow = Row("Longest wait (seconds, 0 = the general time)", LoadingSeconds);

        var card = new Border { Padding = new Thickness(16) };
        card.Classes.Add("card");
        card.Child = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "Startup, loading & sounds", FontSize = 17, FontWeight = FontWeight.SemiBold },
                new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                    Text = "Customize what this theme shows when RadialLauncher starts, while an app is loading, and what it plays while its menu is open. " +
                           "Turn the features on and set the defaults in Settings → Features & System; a console or launcher theme defaults to its own animation, every other theme to the RadialLauncher one. " +
                           "Choosing something here applies to this theme only."
                },
                _summary,
                _themeRow,
                new TextBlock { Text = "Startup", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) },
                Row("What to show", StartupBox), _video, _picture, _animRow,
                Row("Startup sound (played together with the above)", SoundBox), _sound,
                new TextBlock { Text = "Loading screen after launching an app", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) },
                Row("Loading screen", LoadingBox), _loadingAnimRow, _loadingSecRow,
                new TextBlock { Text = "Sound when moving between icons", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) },
                new TextBlock { Text = "Switch it on or off in Settings → Features & System. Pick which sound this theme uses here.", FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap },
                _navRow,
                new TextBlock { Text = "While this theme's menu is open", FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) },
                Row("Background sound (loops, stops when the menu closes)", BackgroundBox), _bgSound,
                new WrapPanel { Children = { PreviewButton, ResetButton } }
            }
        };
        _title = (TextBlock)((StackPanel)card.Child!).Children[0];
        Content = card;

        ThemeBox.SelectionChanged += (_, _) => { if (!_loading) ShowTheme(); };
        StartupBox.SelectionChanged += (_, _) => Edit(t => t.Startup = (ThemeStartupKind)Math.Max(0, StartupBox.SelectedIndex));
        AnimationBox.SelectionChanged += (_, _) => Edit(t => t.StartupAnimationId = AnimationBox.SelectedIndex <= 0 ? Own : SplashAnimations.All[AnimationBox.SelectedIndex - 1].Id);
        SoundBox.SelectionChanged += (_, _) => Edit(t => t.StartupSound = (ThemeSoundKind)Math.Max(0, SoundBox.SelectedIndex));
        LoadingBox.SelectionChanged += (_, _) => Edit(t => t.Loading = (ThemeToggle)Math.Max(0, LoadingBox.SelectedIndex));
        LoadingAnimationBox.SelectionChanged += (_, _) => Edit(t => t.LoadingAnimationId = LoadingAnimationBox.SelectedIndex <= 0 ? Own : SplashAnimations.LoadingChoices[LoadingAnimationBox.SelectedIndex - 1].Id);
        LoadingSeconds.ValueChanged += (_, _) => Edit(t => t.LoadingSeconds = (int)(LoadingSeconds.Value ?? 0));
        NavSoundBox.SelectionChanged += (_, _) => Edit(t => t.NavigationSound = NavSoundBox.SelectedIndex <= 0 ? Own : NavigationSounds.All[NavSoundBox.SelectedIndex - 1].Id);
        NavPreviewButton.Click += (_, _) => SoundPreviewHost.Current?.Preview(
            NavSoundBox.SelectedIndex <= 0 ? NavigationSounds.DefaultFor(Current) : NavigationSounds.All[NavSoundBox.SelectedIndex - 1].Id);
        BackgroundBox.SelectionChanged += (_, _) => Edit(t => t.BackgroundSound = BackgroundBox.SelectedIndex switch { 1 => ThemeSoundKind.None, 2 => ThemeSoundKind.File, 3 => ThemeSoundKind.General, 4 => ThemeSoundKind.Random, _ => ThemeSoundKind.UseGeneral });

        Wire(_video, (t, p) => t.StartupVideoPath = p, t => t.StartupVideoPath, VideoPatterns());
        Wire(_picture, (t, p) => t.StartupImagePath = p, t => t.StartupImagePath, SplashAssetsService.ImageFilePatterns);
        Wire(_sound, (t, p) => t.StartupSoundPath = p, t => t.StartupSoundPath, SplashAssetsService.AudioFilePatterns);
        Wire(_bgSound, (t, p) => t.BackgroundSoundPath = p, t => t.BackgroundSoundPath, SplashAssetsService.AudioFilePatterns);

        ResetButton.Click += (_, _) =>
        {
            _store.Remove(ThemeMediaResolver.Key(Current));
            Changed?.Invoke();
            ShowTheme();
        };
        PreviewButton.Click += (_, _) =>
        {
            if (_settings is { } get)
                _ = StartupSplashWindow.ShowIfAvailable(get(), _platform, Current);
        };
    }

    private static string[] VideoPatterns() => SplashAssetsService.VideoFilePatterns;

    private static Control Row(string label, Control c) => new StackPanel { Spacing = 4, Children = { new TextBlock { Text = label, FontSize = 12, Opacity = 0.8 }, c } };

    private MenuStyleMode Current => _styles.Count == 0 ? MenuStyleMode.Radial : _styles[Math.Clamp(ThemeBox.SelectedIndex, 0, _styles.Count - 1)];

    private ThemeMediaSettings Entry(bool create)
    {
        var key = ThemeMediaResolver.Key(Current);
        if (_store.TryGetValue(key, out var t))
            return t;
        t = new ThemeMediaSettings();
        if (create)
            _store[key] = t;
        return t;
    }

    private void Edit(Action<ThemeMediaSettings> apply)
    {
        if (_loading)
            return;
        apply(Entry(create: true));
        Refresh();
        Changed?.Invoke();
    }

    private void Wire(FileRow row, Action<ThemeMediaSettings, string> set, Func<ThemeMediaSettings, string> get, string[] patterns)
    {
        row.Choose.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is not { } top)
                return;
            var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a file for " + PrettyName(Current), AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("Media") { Patterns = patterns }, FilePickerFileTypes.All }
            });
            if (picked.Count == 0)
                return;
            var dir = SplashAssetsService.MediaFolders.Themes(_platform);
            Directory.CreateDirectory(dir);
            var path = MediaFoldersPanel.Import(picked[0].Path.LocalPath, dir);     // kept in the theme-media folder, never overwritten
            Edit(t => set(t, path));
            row.Show(path);
        };
        row.Clear.Click += (_, _) => { Edit(t => set(t, string.Empty)); row.Show(string.Empty); };
    }

    public static string PrettyName(MenuStyleMode s) => ConsoleStyles.IsConsole(s) ? ConsoleStyles.DisplayName(s) : Regex.Replace(s.ToString(), "(?<=[a-z0-9])(?=[A-Z])", " ");

    public void Load(Dictionary<string, ThemeMediaSettings> store, IPlatformService? platform, Func<AppSettings> settings, MenuStyleMode selected)
    {
        _store = store;
        _platform = platform;
        _settings = settings;
        _loading = true;
        var wanted = _styleKeys.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(k => Enum.TryParse<MenuStyleMode>(k, out var m) ? (MenuStyleMode?)m : null).Where(m => m is not null).Select(m => m!.Value).ToList();
        _styles = wanted.Count > 0 ? wanted : Enum.GetValues<MenuStyleMode>().Where(s => s != MenuStyleMode.Auto).ToList();
        _themeRow.IsVisible = _styles.Count > 1;
        ThemeBox.ItemsSource = _styles.Select(PrettyName).ToList();
        var idx = _styles.ToList().IndexOf(selected);
        ThemeBox.SelectedIndex = idx < 0 ? 0 : idx;
        _loading = false;
        ShowTheme();
    }

    private void ShowTheme()
    {
        var t = Entry(create: false);
        _loading = true;
        StartupBox.SelectedIndex = (int)t.Startup;
        var anim = SplashAnimations.All.ToList().FindIndex(a => string.Equals(a.Id, t.StartupAnimationId, StringComparison.OrdinalIgnoreCase));
        AnimationBox.SelectedIndex = anim < 0 ? 0 : anim + 1;
        SoundBox.SelectedIndex = (int)t.StartupSound;
        LoadingBox.SelectedIndex = (int)t.Loading;
        var la = SplashAnimations.LoadingChoices.ToList().FindIndex(a => string.Equals(a.Id, t.LoadingAnimationId, StringComparison.OrdinalIgnoreCase));
        LoadingAnimationBox.SelectedIndex = string.IsNullOrEmpty(t.LoadingAnimationId) || la < 0 ? 0 : la + 1;
        LoadingSeconds.Value = t.LoadingSeconds;
        BackgroundBox.SelectedIndex = t.BackgroundSound switch { ThemeSoundKind.None => 1, ThemeSoundKind.File => 2, ThemeSoundKind.General => 3, ThemeSoundKind.Random => 4, _ => 0 };
        var defaultSound = NavigationSounds.Find(NavigationSounds.DefaultFor(Current)).Name;
        NavSoundBox.ItemsSource = new[] { $"Default ({defaultSound})" }.Concat(NavigationSounds.All.Select(p => p.Name)).ToList();
        var navIdx = NavigationSounds.All.ToList().FindIndex(p => string.Equals(p.Id, t.NavigationSound, StringComparison.OrdinalIgnoreCase));
        NavSoundBox.SelectedIndex = navIdx < 0 ? 0 : navIdx + 1;
        _video.Show(t.StartupVideoPath);
        _picture.Show(t.StartupImagePath);
        _sound.Show(t.StartupSoundPath);
        _bgSound.Show(t.BackgroundSoundPath);
        _loading = false;
        Refresh();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_styles.Count > 0)
            Refresh();           // the general settings may have changed since this tab was last shown
    }

    /// <summary>What this theme will do right now, after mixing its own choices with the general settings.</summary>
    private string Describe()
    {
        if (_settings is null)
            return string.Empty;
        var style = Current;
        var fx = ThemeMediaResolver.Resolve(_settings(), style);
        string Name(string path) => string.IsNullOrWhiteSpace(path) ? "a random one" : System.IO.Path.GetFileName(path);
        var startup = fx.Startup switch
        {
            EffectiveStartupKind.Video => "video (" + Name(fx.VideoPath) + ")",
            EffectiveStartupKind.Image => "picture (" + Name(fx.ImagePath) + ")",
            EffectiveStartupKind.Animation => "animation (" + SplashAnimations.Find(fx.AnimationId).Name + ")",
            _ => "nothing"
        };
        var sound = fx.StartupSound switch { EffectiveSoundKind.Random => "a random sound", EffectiveSoundKind.File => Name(fx.StartupSoundPath), _ => "no sound" };
        var loading = fx.LoadingEnabled
            ? "on (" + SplashAnimations.FindLoading(ThemeMediaResolver.ConcreteAnimation(fx.LoadingAnimationId, style)).Name + ", up to " + fx.LoadingSeconds + " s)"
            : "off";
        var bg = fx.BackgroundRandom ? "a random sound" : string.IsNullOrEmpty(fx.BackgroundSoundPath) ? "none" : System.IO.Path.GetFileName(fx.BackgroundSoundPath);
        var nav = _settings().EnableSoundFeedback ? NavigationSounds.Find(fx.NavigationSoundId).Name : "off in Features & System";
        return $"Right now {PrettyName(style)} uses:  startup: {startup}  ·  startup sound: {sound}  ·  loading screen: {loading}  ·  navigation sound: {nav}  ·  background sound: {bg}.";
    }

    /// <summary>Only the rows that matter for the current choice are shown.</summary>
    private void Refresh()
    {
        var t = Entry(create: false);
        _video.IsVisible = t.Startup == ThemeStartupKind.Video;
        _picture.IsVisible = t.Startup == ThemeStartupKind.Image;
        _animRow.IsVisible = t.Startup == ThemeStartupKind.Animation;
        _sound.IsVisible = t.StartupSound == ThemeSoundKind.File;
        _loadingAnimRow.IsVisible = _loadingSecRow.IsVisible = t.Loading != ThemeToggle.Off;
        _bgSound.IsVisible = t.BackgroundSound == ThemeSoundKind.File;
        _summary.Text = Describe();
        _title.Text = _styles.Count == 1 ? "Startup, loading & sounds for " + PrettyName(_styles[0]) : "Startup, loading & sounds";
    }
}
