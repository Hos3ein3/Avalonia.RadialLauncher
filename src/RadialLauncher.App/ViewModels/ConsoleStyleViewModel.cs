using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.ViewModels;

/// <summary>Editable palette of one console style (Settings → Themes → Console styles).</summary>
public sealed partial class ConsoleStyleViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly Action<MenuStyleMode> _useStyle;
    private bool _loading = true;

    public MenuStyleMode Style { get; }
    public string Title => ConsoleStyles.DisplayName(Style);
    public string Description => ConsoleStyles.Description(Style);

    [ObservableProperty] private string _backgroundTop = "#000000";
    [ObservableProperty] private string _backgroundBottom = "#000000";
    [ObservableProperty] private string _accent = "#FFFFFF";
    [ObservableProperty] private string _card = "#333333";
    [ObservableProperty] private string _text = "#FFFFFF";
    [ObservableProperty] private int _cornerRadiusPx;
    [ObservableProperty] private int _tileSizePx;
    [ObservableProperty] private string _startupVideoPath = string.Empty;
    [ObservableProperty] private string _backgroundSoundPath = string.Empty;

    public bool HasBackgroundSound => !string.IsNullOrWhiteSpace(BackgroundSoundPath);
    public string BackgroundSoundLabel => HasBackgroundSound ? System.IO.Path.GetFileName(BackgroundSoundPath) : "No background sound";

    public bool HasStartupVideo => !string.IsNullOrWhiteSpace(StartupVideoPath);
    public string StartupVideoLabel => HasStartupVideo ? System.IO.Path.GetFileName(StartupVideoPath) : "No startup video";

    public IReadOnlyList<ConsoleStyles.ConsolePreset> Presets => ConsoleStyles.Presets(Style);
    public bool HasPresets => Presets.Count > 0;

    private ConsoleStyles.ConsolePreset? _selectedPreset;

    /// <summary>Picking a preset fills in the background colours and accent; they can still be tuned afterwards.</summary>
    public ConsoleStyles.ConsolePreset? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (value is null || Equals(_selectedPreset, value))
                return;
            _selectedPreset = value;
            BackgroundTop = value.BackgroundTop;
            BackgroundBottom = value.BackgroundBottom;
            Accent = value.Accent;
            OnPropertyChanged();
        }
    }

    public bool IsCustomized => !ToSettings().SameAs(ConsoleStyles.Default(Style));
    public string CustomizedLabel => IsCustomized ? "Customised" : "Console default";

    public ConsoleStyleViewModel(MenuStyleMode style, ConsoleStyleSettings values, Action changed, Action<MenuStyleMode> useStyle)
    {
        Style = style;
        _changed = changed;
        _useStyle = useStyle;
        Load(values);
        _loading = false;
    }

    public void Load(ConsoleStyleSettings v)
    {
        var was = _loading;
        _loading = true;
        BackgroundTop = v.BackgroundTop;
        BackgroundBottom = v.BackgroundBottom;
        Accent = v.Accent;
        Card = v.Card;
        Text = v.Text;
        CornerRadiusPx = v.CornerRadiusPx;
        TileSizePx = v.TileSizePx;
        StartupVideoPath = v.StartupVideoPath ?? string.Empty;
        BackgroundSoundPath = v.BackgroundSoundPath ?? string.Empty;
        _loading = was;
        OnPropertyChanged(nameof(IsCustomized));
        OnPropertyChanged(nameof(CustomizedLabel));
    }

    public ConsoleStyleSettings ToSettings() => new()
    {
        BackgroundTop = BackgroundTop?.Trim() ?? string.Empty,
        BackgroundBottom = BackgroundBottom?.Trim() ?? string.Empty,
        Accent = Accent?.Trim() ?? string.Empty,
        Card = Card?.Trim() ?? string.Empty,
        Text = Text?.Trim() ?? string.Empty,
        CornerRadiusPx = CornerRadiusPx,
        TileSizePx = TileSizePx,
        StartupVideoPath = StartupVideoPath ?? string.Empty,
        BackgroundSoundPath = BackgroundSoundPath ?? string.Empty
    };

    private void Edited()
    {
        OnPropertyChanged(nameof(IsCustomized));
        OnPropertyChanged(nameof(CustomizedLabel));
        if (!_loading)
            _changed();
    }

    partial void OnBackgroundTopChanged(string value) => Edited();
    partial void OnBackgroundBottomChanged(string value) => Edited();
    partial void OnAccentChanged(string value) => Edited();
    partial void OnCardChanged(string value) => Edited();
    partial void OnTextChanged(string value) => Edited();
    partial void OnCornerRadiusPxChanged(int value) => Edited();
    partial void OnTileSizePxChanged(int value) => Edited();
    partial void OnStartupVideoPathChanged(string value)
    {
        OnPropertyChanged(nameof(HasStartupVideo));
        OnPropertyChanged(nameof(StartupVideoLabel));
        Edited();
    }

    partial void OnBackgroundSoundPathChanged(string value)
    {
        OnPropertyChanged(nameof(HasBackgroundSound));
        OnPropertyChanged(nameof(BackgroundSoundLabel));
        Edited();
    }

    [RelayCommand]
    private void ClearBackgroundSound() => BackgroundSoundPath = string.Empty;

    [RelayCommand]
    private void ClearStartupVideo() => StartupVideoPath = string.Empty;

    [RelayCommand]
    private void ResetToConsoleDefault()
    {
        var video = StartupVideoPath;
        var defaults = ConsoleStyles.Default(Style);
        var sound = BackgroundSoundPath;
        defaults.StartupVideoPath = video;
        defaults.BackgroundSoundPath = sound;        // a reset restores colours, not the uploaded video
        Load(defaults);
        _changed();
    }

    [RelayCommand]
    private void UseThisStyle() => _useStyle(Style);
}
