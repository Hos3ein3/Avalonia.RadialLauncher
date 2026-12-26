using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.GameLibrary;
using RadialLauncher.Infrastructure.Storage;

namespace RadialLauncher.App.ViewModels;

// Features & System: Floating control and Game Library.
public partial class ManageViewModel
{
    private GameLibraryService? _gameLibraryService;

    // ── Floating control ──
    [ObservableProperty] private bool _enableFloatingControl;
    [ObservableProperty] private ScreenCorner _floatingControlCorner = ScreenCorner.BottomRight;
    [ObservableProperty] private int _floatingControlScalePercent = 100;
    [ObservableProperty] private int _floatingControlBackgroundOpacityPercent;
    [ObservableProperty] private string _floatingControlChord = "LB+RB";
    [ObservableProperty] private string _floatingChordButton1 = ControllerButtonLabels.NoneLabel;
    [ObservableProperty] private string _floatingChordButton2 = ControllerButtonLabels.NoneLabel;
    private bool _syncingFloatingChord;

    public IReadOnlyList<ScreenCorner> FloatingControlCornerOptions { get; } = Enum.GetValues<ScreenCorner>();

    partial void OnEnableFloatingControlChanged(bool value) => MarkDirty();
    partial void OnFloatingControlCornerChanged(ScreenCorner value) => MarkDirty();
    partial void OnFloatingControlScalePercentChanged(int value) => MarkDirty();
    partial void OnFloatingControlBackgroundOpacityPercentChanged(int value) => MarkDirty();
    partial void OnFloatingControlChordChanged(string value)
    {
        MarkDirty();
        if (!_syncingFloatingChord)
            RefreshFloatingChordPickers();
    }
    partial void OnFloatingChordButton1Changed(string value) => ApplyFloatingChordPickers();
    partial void OnFloatingChordButton2Changed(string value) => ApplyFloatingChordPickers();

    private void ApplyFloatingChordPickers()
    {
        if (_syncingFloatingChord)
            return;
        _syncingFloatingChord = true;
        try
        {
            FloatingControlChord = ControllerButtonLabels.JoinChord(
                ControllerButtonLabels.KeyFor(FloatingChordButton1, ActiveControllerProfileKey),
                ControllerButtonLabels.KeyFor(FloatingChordButton2, ActiveControllerProfileKey));
        }
        finally
        {
            _syncingFloatingChord = false;
        }
    }

    private void RefreshFloatingChordPickers()
    {
        _syncingFloatingChord = true;
        try
        {
            var (first, second) = ControllerButtonLabels.SplitChord(FloatingControlChord);
            FloatingChordButton1 = ControllerButtonLabels.LabelOfKey(first, ActiveControllerProfileKey);
            FloatingChordButton2 = ControllerButtonLabels.LabelOfKey(second, ActiveControllerProfileKey);
        }
        finally
        {
            _syncingFloatingChord = false;
        }
    }

    // ── Context-aware profile options ──
    [ObservableProperty] private bool _contextProfilesChangeMenu = true;
    [ObservableProperty] private bool _contextProfilesChangeTheme = true;
    partial void OnContextProfilesChangeMenuChanged(bool value) => MarkDirty();
    partial void OnContextProfilesChangeThemeChanged(bool value) => MarkDirty();

    // ── User profiles ──
    private UserProfileService? _userProfileService;
    public ObservableCollection<UserProfileItemViewModel> UserProfiles { get; } = new();
    [ObservableProperty] private string _userProfilesStatus = string.Empty;
    [ObservableProperty] private bool _isBusyWithUsers;
    public bool HasMultipleUsers => UserProfiles.Count > 1;

    private void InitUserProfiles(UserProfileService? service)
    {
        _userProfileService = service;
        if (service is not null)
            _ = LoadUserProfilesAsync();
    }

    private async Task LoadUserProfilesAsync()
    {
        if (_userProfileService is null)
            return;

        await _userProfileService.LoadAsync();
        Avalonia.Threading.Dispatcher.UIThread.Post(RebuildUserProfiles);
    }

    private void RebuildUserProfiles()
    {
        UserProfiles.Clear();
        if (_userProfileService is null)
            return;

        foreach (var u in _userProfileService.Users)
        {
            var item = new UserProfileItemViewModel(u.Id, u.Name, u.Id == _userProfileService.ActiveId, u.ImagePath);
            item.LoadScope(u, _userProfileService.Users);
            item.ScopeChanged = CommitUserScopeAsync;
            UserProfiles.Add(item);
        }
        OnPropertyChanged(nameof(HasMultipleUsers));
    }

    [RelayCommand]
    private async Task AddUserFromCurrentAsync()
    {
        if (_userProfileService is null || IsBusyWithUsers)
            return;

        IsBusyWithUsers = true;
        try
        {
            var info = await _userProfileService.AddAsync("New user", BuildCurrentConfig());
            RebuildUserProfiles();
            UserProfilesStatus = $"Created “{info.Name}” as a copy of the current setup. Rename it, then press Switch to use it.";
        }
        catch (Exception ex)
        {
            UserProfilesStatus = $"Could not create the user: {ex.Message}";
        }
        finally
        {
            IsBusyWithUsers = false;
        }
    }

    [RelayCommand]
    private async Task AddEmptyUserAsync()
    {
        if (_userProfileService is null || IsBusyWithUsers)
            return;

        IsBusyWithUsers = true;
        try
        {
            var info = await _userProfileService.AddAsync("New user", null);
            RebuildUserProfiles();
            UserProfilesStatus = $"Created “{info.Name}” with an empty Classic menu. Rename it, then press Switch to use it.";
        }
        catch (Exception ex)
        {
            UserProfilesStatus = $"Could not create the user: {ex.Message}";
        }
        finally
        {
            IsBusyWithUsers = false;
        }
    }

    [RelayCommand]
    private async Task DuplicateUserAsync(UserProfileItemViewModel? user)
    {
        if (_userProfileService is null || user is null || IsBusyWithUsers)
            return;

        IsBusyWithUsers = true;
        try
        {
            var info = await _userProfileService.DuplicateAsync(user.Id, BuildCurrentConfig());
            RebuildUserProfiles();
            UserProfilesStatus = info is null ? "Nothing was copied." : $"Created “{info.Name}”.";
        }
        catch (Exception ex)
        {
            UserProfilesStatus = $"Could not copy the user: {ex.Message}";
        }
        finally
        {
            IsBusyWithUsers = false;
        }
    }

    [RelayCommand]
    private async Task DeleteUserAsync(UserProfileItemViewModel? user)
    {
        if (_userProfileService is null || user is null || IsBusyWithUsers)
            return;

        IsBusyWithUsers = true;
        try
        {
            var removed = await _userProfileService.DeleteAsync(user.Id);
            RebuildUserProfiles();
            UserProfilesStatus = removed ? $"Deleted “{user.Name}”." : "The user in use cannot be deleted. Switch to another user first.";
        }
        finally
        {
            IsBusyWithUsers = false;
        }
    }

    /// <summary>Uses a picture chosen in the file picker as this user's picture.</summary>
    public async Task SetUserPictureAsync(UserProfileItemViewModel user, string file)
    {
        if (_userProfileService is null)
            return;
        var path = await _userProfileService.SetImageAsync(user.Id, file);
        UserProfilesStatus = path is null ? "Could not use that picture." : $"New picture for “{user.Name}”.";
        RebuildUserProfiles();
    }

    [RelayCommand]
    private async Task ClearUserPictureAsync(UserProfileItemViewModel? user)
    {
        if (_userProfileService is null || user is null)
            return;
        await _userProfileService.ClearImageAsync(user.Id);
        RebuildUserProfiles();
    }

    /// <summary>Saves what changes when switching to this user (everything, only the look, or the parts ticked).</summary>
    public async Task CommitUserScopeAsync(UserProfileItemViewModel user)
    {
        if (_userProfileService is null)
            return;
        await _userProfileService.SetScopeAsync(user.Id, user.Scope, user.OwnParts, user.SelectedBase?.Id);
        UserProfilesStatus = $"“{user.Name}”: " + user.Scope switch
        {
            UserSwitchScope.Everything => "everything changes when you switch to this user.",
            UserSwitchScope.LookOnly => "only the look changes; the menu and the other settings stay.",
            _ => "only the parts you ticked change; the rest is shared."
        };
        // the other users' choices of who to share with depend on who has a whole setup
        RebuildUserProfiles();
    }

    /// <summary>Called when the name box loses focus.</summary>
    public async Task CommitUserNameAsync(UserProfileItemViewModel user)
    {
        if (_userProfileService is null)
            return;

        await _userProfileService.RenameAsync(user.Id, user.Name);
        RebuildUserProfiles();
    }

    /// <summary>Saves what is open, stores it under the current user, then loads the other user's whole setup.</summary>
    [RelayCommand]
    private async Task SwitchUserAsync(UserProfileItemViewModel? user)
    {
        if (_userProfileService is null || user is null || user.IsActive || IsBusyWithUsers)
            return;

        IsBusyWithUsers = true;
        try
        {
            if (HasUnsavedChanges && !await SaveAsync())
            {
                UserProfilesStatus = "Fix the problems shown in the Menu editor (or discard them) before switching user.";
                return;
            }

            var config = await _userProfileService.SwitchAsync(user.Id, _loadedConfig);
            if (config is null)
                return;

            _loadedConfig = config;
            LoadFromConfig(config);
            HasUnsavedChanges = false;
            ConfigSaved?.Invoke(config);
            RebuildUserProfiles();
            UserProfilesStatus = $"Now using “{user.Name}”: its menus, theme, game and controller profiles and context-aware profiles are active.";
        }
        catch (Exception ex)
        {
            UserProfilesStatus = $"Switching failed: {ex.Message}";
        }
        finally
        {
            IsBusyWithUsers = false;
        }
    }

    // ── Game controller profiles ──
    public ObservableCollection<GameProfileViewModel> GameProfiles { get; } = new();
    public bool HasGameProfiles => GameProfiles.Count > 0;

    private string GameButtonLabel(string key) =>
        ControllerButtonLabels.LabelFor(key, ControllerButtonLabels.FamilyOf(ActiveControllerProfileKey));

    private GameProfileViewModel NewGameProfileVm(GameControllerProfile model) => new(model, GameButtonLabel, OnGameProfileEdited);

    private void OnGameProfileEdited() => MarkDirty();

    [RelayCommand]
    private void AddGameProfile()
    {
        var vm = NewGameProfileVm(new GameControllerProfile { Name = "New game profile" });
        GameProfiles.Add(vm);
        OnPropertyChanged(nameof(HasGameProfiles));
        MarkDirty();
    }

    [RelayCommand]
    private void RemoveGameProfile(GameProfileViewModel? profile)
    {
        if (profile is null)
            return;
        GameProfiles.Remove(profile);
        OnPropertyChanged(nameof(HasGameProfiles));
        MarkDirty();
    }

    // ── Game library ──
    [ObservableProperty] private bool _showGameLibrary;
    [ObservableProperty] private bool _gameLibraryFolderPerLauncher;
    partial void OnGameLibraryFolderPerLauncherChanged(bool value) { MarkDirty(); RefreshValidationAndPreview(); }
    [ObservableProperty] private string _steamGridDbApiKey = string.Empty;
    [ObservableProperty] private string _gameLibraryStatus = string.Empty;
    [ObservableProperty] private bool _isScanningGames;

    public ObservableCollection<GameEntryViewModel> GameLibraryEntries { get; } = new();
    public ObservableCollection<GameSourceButton> GameSourceButtons { get; } = new();
    public bool HasGameEntries => GameLibraryEntries.Count > 0;

    partial void OnShowGameLibraryChanged(bool value)
    {
        MarkDirty();
        SyncSystemPlaceholder("games", value);
        RefreshValidationAndPreview();
    }

    partial void OnSteamGridDbApiKeyChanged(string value) => MarkDirty();

    private void InitGameLibrary(GameLibraryService? service)
    {
        _gameLibraryService = service;
        GameSourceButtons.Clear();
        foreach (var s in service?.SourcesForThisPlatform() ?? [])
            GameSourceButtons.Add(new GameSourceButton(s.Key, s.DisplayName));
    }

    private void LoadExtrasFromConfig(MenuConfig config)
    {
        var s = config.Settings;
        LoadConsoleFromSettings(s);
        _enableFloatingControl = s.EnableFloatingControl;
        _floatingControlCorner = s.FloatingControlCorner;
        _floatingControlScalePercent = s.FloatingControlScalePercent;
        _floatingControlBackgroundOpacityPercent = s.FloatingControlBackgroundOpacityPercent;
        _floatingControlChord = s.FloatingControlChord;
        _contextProfilesChangeMenu = s.ContextProfilesChangeMenu;
        _contextProfilesChangeTheme = s.ContextProfilesChangeTheme;
        _showGameLibrary = s.ShowGameLibrary;
        _gameLibraryFolderPerLauncher = s.GameLibraryFolderPerLauncher;
        _steamGridDbApiKey = s.SteamGridDbApiKey;

        GameProfiles.Clear();
        foreach (var g in s.GameControllerProfiles)
            GameProfiles.Add(NewGameProfileVm(g));
        OnPropertyChanged(nameof(HasGameProfiles));

        GameLibraryEntries.Clear();
        foreach (var g in config.GameLibrary)
            GameLibraryEntries.Add(new GameEntryViewModel(g, OnGameEdited));
        OnPropertyChanged(nameof(HasGameEntries));
    }

    private void NotifyExtrasLoaded()
    {
        NotifyConsoleLoaded();
        OnPropertyChanged(nameof(EnableFloatingControl));
        OnPropertyChanged(nameof(FloatingControlCorner));
        OnPropertyChanged(nameof(FloatingControlScalePercent));
        OnPropertyChanged(nameof(FloatingControlBackgroundOpacityPercent));
        OnPropertyChanged(nameof(FloatingControlChord));
        OnPropertyChanged(nameof(ContextProfilesChangeMenu));
        OnPropertyChanged(nameof(ContextProfilesChangeTheme));
        OnPropertyChanged(nameof(ShowGameLibrary));
        OnPropertyChanged(nameof(GameLibraryFolderPerLauncher));
        OnPropertyChanged(nameof(SteamGridDbApiKey));
        RefreshFloatingChordPickers();
    }

    private void ApplyExtrasToSettings(AppSettings settings)
    {
        ApplyConsoleToSettings(settings);
        settings.EnableFloatingControl = EnableFloatingControl;
        settings.FloatingControlCorner = FloatingControlCorner;
        settings.FloatingControlScalePercent = FloatingControlScalePercent;
        settings.FloatingControlBackgroundOpacityPercent = FloatingControlBackgroundOpacityPercent;
        settings.FloatingControlChord = FloatingControlChord ?? string.Empty;
        settings.GameControllerProfiles = GameProfiles.Select(g => g.ToModel()).ToList();
        settings.ContextProfilesChangeMenu = ContextProfilesChangeMenu;
        settings.ContextProfilesChangeTheme = ContextProfilesChangeTheme;
        settings.ShowGameLibrary = ShowGameLibrary;
        settings.GameLibraryFolderPerLauncher = GameLibraryFolderPerLauncher;
        settings.SteamGridDbApiKey = SteamGridDbApiKey ?? string.Empty;
    }

    private List<GameLibraryEntry> GameLibrarySnapshot() => GameLibraryEntries.Select(g => g.ToEntry()).ToList();

    private void OnGameEdited()
    {
        MarkDirty();
        RefreshValidationAndPreview();
    }

    private void ReplaceGameLibrary(IEnumerable<GameLibraryEntry> entries)
    {
        GameLibraryEntries.Clear();
        foreach (var g in entries.OrderBy(g => GameSources.DisplayName(g.Source), StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase))
            GameLibraryEntries.Add(new GameEntryViewModel(g, OnGameEdited));
        OnPropertyChanged(nameof(HasGameEntries));
        MarkDirty();
        RefreshValidationAndPreview();
    }

    [RelayCommand]
    private async Task ScanGameSourceAsync(string? key)
    {
        if (_gameLibraryService is null || string.IsNullOrWhiteSpace(key) || IsScanningGames)
            return;

        IsScanningGames = true;
        try
        {
            var label = GameSources.DisplayName(key);
            GameLibraryStatus = $"Scanning {label}…";
            var result = await _gameLibraryService.ScanAsync(key, GameLibrarySnapshot());
            ReplaceGameLibrary(result.Library);
            GameLibraryStatus = result.Found == 0
                ? $"{label}: no installed games found (is it installed on this computer?)."
                : $"{label}: {result.Found} game(s) found — {result.Added} new, {result.Updated} updated, {result.Removed} removed. Press Save to keep the changes.";
        }
        catch (Exception ex)
        {
            GameLibraryStatus = $"Scan failed: {ex.Message}";
        }
        finally
        {
            IsScanningGames = false;
        }
    }

    [RelayCommand]
    private async Task ScanAllGamesAsync()
    {
        if (_gameLibraryService is null || IsScanningGames)
            return;

        IsScanningGames = true;
        try
        {
            var library = GameLibrarySnapshot();
            var totalFound = 0;
            foreach (var source in GameSourceButtons)
            {
                GameLibraryStatus = $"Scanning {source.Label}…";
                var result = await _gameLibraryService.ScanAsync(source.Key, library);
                library = result.Library.ToList();
                totalFound += result.Found;
            }

            ReplaceGameLibrary(library);
            GameLibraryStatus = $"Scan finished: {totalFound} installed game(s) found. Press Save to keep the changes.";
        }
        catch (Exception ex)
        {
            GameLibraryStatus = $"Scan failed: {ex.Message}";
        }
        finally
        {
            IsScanningGames = false;
        }
    }

    [RelayCommand]
    private void AddGame()
    {
        var entry = new GameLibraryEntry
        {
            Id = $"{GameSources.Manual}:{Guid.NewGuid():N}",
            Source = GameSources.Manual,
            Name = "New game",
            UserEdited = true
        };
        GameLibraryEntries.Insert(0, new GameEntryViewModel(entry, OnGameEdited));
        OnPropertyChanged(nameof(HasGameEntries));
        OnGameEdited();
    }

    [RelayCommand]
    private void RemoveGame(GameEntryViewModel? game)
    {
        if (game is null)
            return;
        GameLibraryEntries.Remove(game);
        OnPropertyChanged(nameof(HasGameEntries));
        OnGameEdited();
    }

    [RelayCommand]
    private async Task FetchGameArtworkAsync()
    {
        if (_gameLibraryService is null || IsScanningGames)
            return;

        if (string.IsNullOrWhiteSpace(SteamGridDbApiKey))
        {
            GameLibraryStatus = "Enter a SteamGridDB API key first (steamgriddb.com → Preferences → API).";
            return;
        }

        IsScanningGames = true;
        try
        {
            var library = GameLibrarySnapshot();
            var progress = new Progress<string>(m => GameLibraryStatus = m);
            var saved = await _gameLibraryService.FetchArtworkAsync(library, SteamGridDbApiKey, replaceExisting: false, progress);
            ReplaceGameLibrary(library);
            GameLibraryStatus = $"SteamGridDB: downloaded {saved} cover(s). Press Save to keep the changes.";
        }
        catch (Exception ex)
        {
            GameLibraryStatus = $"Artwork download failed: {ex.Message}";
        }
        finally
        {
            IsScanningGames = false;
        }
    }
}
