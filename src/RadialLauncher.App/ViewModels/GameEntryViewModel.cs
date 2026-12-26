using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.ViewModels;

/// <summary>Editable row of the Game Library list. Editing a field marks the game as user-edited so scans keep the change.</summary>
public sealed partial class GameEntryViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly string _id;
    private readonly string _source;
    private readonly string? _externalId;
    private bool _userEdited;
    private bool _loading = true;

    public static IReadOnlyList<LaunchType> LaunchTypeOptions { get; } =
    [
        LaunchType.Executable, LaunchType.OpenUrl, LaunchType.ShellCommand, LaunchType.DesktopOrUrl, LaunchType.Flatpak
    ];

    [ObservableProperty] private string _name;
    [ObservableProperty] private LaunchType _launchType;
    [ObservableProperty] private string _command;
    [ObservableProperty] private string? _arguments;
    [ObservableProperty] private string? _workingDirectory;
    [ObservableProperty] private string? _artworkPath;
    [ObservableProperty] private bool _hidden;
    [ObservableProperty] private IImage? _thumbnail;

    private readonly string? _keptIcon;
    private readonly string? _keptLogo;

    public string SourceLabel => GameSources.DisplayName(_source);

    public GameEntryViewModel(GameLibraryEntry entry, Action changed)
    {
        _changed = changed;
        _id = entry.Id;
        _source = entry.Source;
        _externalId = entry.ExternalId;
        _userEdited = entry.UserEdited;
        _name = entry.Name;
        _launchType = entry.LaunchType;
        _command = entry.Command;
        _arguments = entry.Arguments;
        _workingDirectory = entry.WorkingDirectory;
        _artworkPath = entry.ArtworkPath;
        _keptIcon = entry.IconPath;
        _keptLogo = entry.LogoPath;
        _hidden = entry.Hidden;
        _thumbnail = LoadThumbnail(entry.ArtworkPath);
        _loading = false;
    }

    public GameLibraryEntry ToEntry() => new()
    {
        Id = _id,
        Source = _source,
        ExternalId = _externalId,
        Name = Name.Trim(),
        LaunchType = LaunchType,
        Command = Command.Trim(),
        Arguments = string.IsNullOrWhiteSpace(Arguments) ? null : Arguments,
        WorkingDirectory = string.IsNullOrWhiteSpace(WorkingDirectory) ? null : WorkingDirectory.Trim(),
        ArtworkPath = string.IsNullOrWhiteSpace(ArtworkPath) ? null : ArtworkPath.Trim(),
        IconPath = _keptIcon,
        LogoPath = _keptLogo,
        Hidden = Hidden,
        UserEdited = _userEdited
    };

    private void Edited()
    {
        if (_loading)
            return;
        _userEdited = true;
        _changed();
    }

    partial void OnNameChanged(string value) => Edited();
    partial void OnLaunchTypeChanged(LaunchType value) => Edited();
    partial void OnCommandChanged(string value) => Edited();
    partial void OnArgumentsChanged(string? value) => Edited();
    partial void OnWorkingDirectoryChanged(string? value) => Edited();
    partial void OnHiddenChanged(bool value) => Edited();

    partial void OnArtworkPathChanged(string? value)
    {
        Thumbnail = LoadThumbnail(value);
        Edited();
    }

    private static IImage? LoadThumbnail(string? path)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? new Bitmap(path) : null;
        }
        catch
        {
            return null;
        }
    }
}

public sealed record GameSourceButton(string Key, string Label);
