using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.ViewModels;

public partial class MenuNodeViewModel : ObservableObject
{
    public Guid Id { get; }
    /// <summary>A stand-in for a built-in category (Media, Timer ...): it can be moved, but its content is generated.</summary>
    public bool IsSystemPlaceholder { get; }
    public MenuNodeType Type { get; }

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string? _iconPath;

    [ObservableProperty]
    private string? _shortcutKey;

    [ObservableProperty]
    private string? _customColorHex;

    [ObservableProperty]
    private string? _coverArtPath;

    /// <summary>The transparent logo of an item (SteamGridDB); kept when the Manage window saves, so it is not lost.</summary>
    [ObservableProperty]
    private string? _logoPath;

    public bool HasCoverArt => !string.IsNullOrWhiteSpace(CoverArtPath);
    public string CoverArtLabel => HasCoverArt ? System.IO.Path.GetFileName(CoverArtPath!) : "No cover art";
    partial void OnCoverArtPathChanged(string? value) { OnPropertyChanged(nameof(HasCoverArt)); OnPropertyChanged(nameof(CoverArtLabel)); }

    [ObservableProperty]
    private TileSize _tileSize = TileSize.Auto;

    [ObservableProperty]
    private int? _maxSlicesPerRing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShortcut))]
    [NotifyPropertyChangedFor(nameof(IsRegularApp))]
    [NotifyPropertyChangedFor(nameof(TypeBadge))]
    private LaunchType _launchType = LaunchType.Executable;

    [ObservableProperty]
    private string _command = string.Empty;

    [ObservableProperty]
    private string? _arguments;

    [ObservableProperty]
    private string? _workingDirectory;

    [ObservableProperty]
    private bool _runInTerminal;

    [ObservableProperty]
    private bool _requireConfirmation;

    [ObservableProperty]
    private bool _isEnabled = true;

    [ObservableProperty]
    private bool _isExpanded = true;

    [ObservableProperty]
    private bool _hasValidationError;

    public bool IsApp => Type == MenuNodeType.App;
    public bool IsCategory => Type == MenuNodeType.Category;
    public bool IsShortcut => IsApp && LaunchType == LaunchType.KeyboardShortcut;
    public bool IsRegularApp => IsApp && !IsShortcut;
    public string TypeBadge => IsSystemPlaceholder ? "SYS" : (IsCategory ? "CAT" : (IsShortcut ? "KEY" : "APP"));
    public bool IsEditableNode => !IsSystemPlaceholder;

    public ObservableCollection<MenuNodeViewModel> Children { get; } = new();

    public MenuNodeViewModel(MenuNode model)
    {
        Id = model.Id;
        IsSystemPlaceholder = model.IsSystemPlaceholder;
        Type = model.Type;
        _name = model.Name;
        _iconPath = model.IconPath;
        _shortcutKey = model.ShortcutKey;
        _customColorHex = model.CustomColorHex;
        _coverArtPath = model.CoverArtPath;
        _logoPath = model.LogoPath;
        _tileSize = model.TileSize;
        _maxSlicesPerRing = model.MaxSlicesPerRing;
        _isEnabled = model.IsEnabled;

        if (model.AppDetails is not null)
        {
            _launchType = model.AppDetails.LaunchType;
            _command = model.AppDetails.Command;
            _arguments = model.AppDetails.Arguments;
            _workingDirectory = model.AppDetails.WorkingDirectory;
            _runInTerminal = model.AppDetails.RunInTerminal;
            _requireConfirmation = model.AppDetails.RequireConfirmation;
        }

        foreach (var child in model.Children)
        {
            Children.Add(new MenuNodeViewModel(child));
        }
    }

    public MenuNode ToModel()
    {
        return new MenuNode
        {
            Id = Id,
            Name = Name.Trim(),
            IconPath = string.IsNullOrWhiteSpace(IconPath) ? null : IconPath.Trim(),
            ShortcutKey = string.IsNullOrWhiteSpace(ShortcutKey) ? null : ShortcutKey.Trim().ToUpperInvariant(),
            CustomColorHex = string.IsNullOrWhiteSpace(CustomColorHex) ? null : CustomColorHex.Trim(),
            CoverArtPath = string.IsNullOrWhiteSpace(CoverArtPath) ? null : CoverArtPath.Trim(),
            LogoPath = string.IsNullOrWhiteSpace(LogoPath) ? null : LogoPath.Trim(),
            Type = Type,
            TileSize = TileSize,
            MaxSlicesPerRing = MaxSlicesPerRing,
            IsEnabled = IsEnabled,
            IsSystemPlaceholder = IsSystemPlaceholder,
            AppDetails = Type == MenuNodeType.App
                ? new AppItemDetails
                {
                    LaunchType = LaunchType,
                    Command = Command.Trim(),
                    Arguments = string.IsNullOrWhiteSpace(Arguments) ? null : Arguments,
                    WorkingDirectory = string.IsNullOrWhiteSpace(WorkingDirectory) ? null : WorkingDirectory.Trim(),
                    RunInTerminal = RunInTerminal,
                    RequireConfirmation = RequireConfirmation
                }
                : null,
            Children = Children.Select(c => c.ToModel()).ToList()
        };
    }
}
