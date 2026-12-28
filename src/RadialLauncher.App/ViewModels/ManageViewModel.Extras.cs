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
    [ObservableProperty] private bool _enableWindowSwitch = true;
    [ObservableProperty] private bool _enableControllerShortcuts = true;
    partial void OnEnableControllerShortcutsChanged(bool value) => MarkDirty();
    partial void OnEnableWindowSwitchChanged(bool value) => MarkDirty();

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
    [ObservableProperty] private bool _showStore;
    // ── Browser ──
    [ObservableProperty] private int _browserModeIndex;
    [ObservableProperty] private string _browserHomeUrl = "https://duckduckgo.com/";
    [ObservableProperty] private string _browserSearchUrl = "https://duckduckgo.com/?q={0}";
    [ObservableProperty] private bool _browserOpenLinksInside = true;
    [ObservableProperty] private bool _browserFullscreen = true;
    [ObservableProperty] private bool _showBrowserMenu;
    [ObservableProperty] private string _browserBookmarksText = string.Empty;
    partial void OnBrowserModeIndexChanged(int value) => MarkDirty();
    partial void OnBrowserHomeUrlChanged(string value) => MarkDirty();
    partial void OnBrowserSearchUrlChanged(string value) => MarkDirty();
    partial void OnBrowserOpenLinksInsideChanged(bool value) => MarkDirty();
    partial void OnBrowserFullscreenChanged(bool value) => MarkDirty();
    partial void OnBrowserBookmarksTextChanged(string value) => MarkDirty();
    partial void OnShowBrowserMenuChanged(bool value)
    {
        MarkDirty();
        SyncSystemPlaceholder("browser", value);
        RefreshValidationAndPreview();
    }

    private static string BookmarksToText(IEnumerable<RadialLauncher.Core.Models.BrowserBookmark> bookmarks) =>
        string.Join("\n", bookmarks.Select(b => b.Title + " | " + b.Url));

    private static List<RadialLauncher.Core.Models.BrowserBookmark> TextToBookmarks(string? text)
    {
        var list = new List<RadialLauncher.Core.Models.BrowserBookmark>();
        foreach (var line in (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split('|', 2, StringSplitOptions.TrimEntries);
            var url = parts.Length == 2 ? parts[1] : parts[0];
            var title = parts.Length == 2 && parts[0].Length > 0 ? parts[0] : RadialLauncher.Core.Services.BrowserAddress.DisplayHost(url);
            if (RadialLauncher.Core.Services.BrowserAddress.IsWebAddress(url) || RadialLauncher.Core.Services.BrowserAddress.IsWebAddress("https://" + url))
                list.Add(new RadialLauncher.Core.Models.BrowserBookmark(title, RadialLauncher.Core.Services.BrowserAddress.IsWebAddress(url) ? url : "https://" + url));
        }

        return list;
    }
    [ObservableProperty] private string _ggDealsApiKey = string.Empty;
    [ObservableProperty] private string _ggDealsRegion = "us";
    [ObservableProperty] private string _storeWishlist = string.Empty;
    [ObservableProperty] private bool _storeIncludeSteamWishlist = true;
    [ObservableProperty] private bool _storeShowWishlist = true;
    [ObservableProperty] private bool _storeShowPopular = true;
    [ObservableProperty] private bool _storeShowBest = true;
    [ObservableProperty] private bool _storeShowNew = true;
    [ObservableProperty] private bool _storeShowLow = true;
    [ObservableProperty] private bool _storeShowSites = true;
    [ObservableProperty] private string? _storeStatus;
    [ObservableProperty] private bool _isFetchingStore;
    public IReadOnlyList<string> StoreRegions { get; } = ["eu", "us", "gb", "de", "fr", "es", "it", "nl", "pl", "ca", "au", "br", "se", "no", "dk", "fi", "ch", "at", "be", "ie", "pt", "nz", "jp"];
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

    partial void OnShowStoreChanged(bool value)
    {
        MarkDirty();
        SyncSystemPlaceholder("store", value);
        RefreshValidationAndPreview();
    }
    partial void OnGgDealsApiKeyChanged(string value) => MarkDirty();
    partial void OnGgDealsRegionChanged(string value) => MarkDirty();
    partial void OnStoreWishlistChanged(string value) => MarkDirty();
    partial void OnStoreIncludeSteamWishlistChanged(bool value) => MarkDirty();
    partial void OnStoreShowWishlistChanged(bool value) => MarkDirty();
    partial void OnStoreShowPopularChanged(bool value) => MarkDirty();
    partial void OnStoreShowBestChanged(bool value) => MarkDirty();
    partial void OnStoreShowNewChanged(bool value) => MarkDirty();
    partial void OnStoreShowLowChanged(bool value) => MarkDirty();
    partial void OnStoreShowSitesChanged(bool value) => MarkDirty();

    // ── RAWG and Steam: game information ──
    [ObservableProperty] private string _rawgApiKey = string.Empty;
    [ObservableProperty] private string _apiLeagueApiKey = string.Empty;
    [ObservableProperty] private bool _storeShowSimilar = true;
    partial void OnApiLeagueApiKeyChanged(string value) => MarkDirty();
    partial void OnStoreShowSimilarChanged(bool value) => MarkDirty();
    [ObservableProperty] private string _steamApiKey = string.Empty;
    [ObservableProperty] private string _steamId64 = string.Empty;
    [ObservableProperty] private bool _showGameInfo = true;
    [ObservableProperty] private string? _gameInfoStatus;
    [ObservableProperty] private bool _isFetchingInfo;
    partial void OnRawgApiKeyChanged(string value) => MarkDirty();
    partial void OnSteamApiKeyChanged(string value) => MarkDirty();
    partial void OnSteamId64Changed(string value) => MarkDirty();
    partial void OnShowGameInfoChanged(bool value) => MarkDirty();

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
        _enableWindowSwitch = s.EnableWindowSwitch;
        _enableControllerShortcuts = s.EnableControllerShortcuts;
        _contextProfilesChangeMenu = s.ContextProfilesChangeMenu;
        _contextProfilesChangeTheme = s.ContextProfilesChangeTheme;
        _showGameLibrary = s.ShowGameLibrary;
        _showStore = s.ShowStore;
        _browserModeIndex = (int)s.BrowserMode;
        _browserHomeUrl = s.BrowserHomeUrl;
        _browserSearchUrl = s.BrowserSearchUrl;
        _browserOpenLinksInside = s.BrowserOpenLinksInside;
        _browserFullscreen = s.BrowserFullscreen;
        _showBrowserMenu = s.ShowBrowserMenu;
        _browserBookmarksText = BookmarksToText(s.BrowserBookmarks);
        _ggDealsApiKey = s.GgDealsApiKey ?? string.Empty;
        _ggDealsRegion = string.IsNullOrWhiteSpace(s.GgDealsRegion) ? "eu" : s.GgDealsRegion;
        _storeWishlist = s.StoreWishlist ?? string.Empty;
        _storeIncludeSteamWishlist = s.StoreIncludeSteamWishlist;
        _storeShowWishlist = s.StoreShowWishlist;
        _storeShowPopular = s.StoreShowPopular;
        _storeShowBest = s.StoreShowBest;
        _storeShowNew = s.StoreShowNew;
        _storeShowLow = s.StoreShowLow;
        _storeShowSites = s.StoreShowSites;
        _gameLibraryFolderPerLauncher = s.GameLibraryFolderPerLauncher;
        _steamGridDbApiKey = s.SteamGridDbApiKey;
        _rawgApiKey = s.RawgApiKey ?? string.Empty;
        _apiLeagueApiKey = s.ApiLeagueApiKey ?? string.Empty;
        _storeShowSimilar = s.StoreShowSimilar;
        _steamApiKey = s.SteamApiKey ?? string.Empty;
        _steamId64 = s.SteamId64 ?? string.Empty;
        _showGameInfo = s.ShowGameInfo;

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
        OnPropertyChanged(nameof(EnableWindowSwitch));
        OnPropertyChanged(nameof(EnableControllerShortcuts));
        OnPropertyChanged(nameof(ContextProfilesChangeMenu));
        OnPropertyChanged(nameof(ContextProfilesChangeTheme));
        OnPropertyChanged(nameof(ShowGameLibrary));
        OnPropertyChanged(nameof(ShowStore));
        OnPropertyChanged(nameof(BrowserModeIndex));
        OnPropertyChanged(nameof(BrowserHomeUrl));
        OnPropertyChanged(nameof(BrowserSearchUrl));
        OnPropertyChanged(nameof(BrowserOpenLinksInside));
        OnPropertyChanged(nameof(BrowserFullscreen));
        OnPropertyChanged(nameof(ShowBrowserMenu));
        OnPropertyChanged(nameof(BrowserBookmarksText));
        OnPropertyChanged(nameof(GgDealsApiKey));
        OnPropertyChanged(nameof(GgDealsRegion));
        OnPropertyChanged(nameof(StoreWishlist));
        OnPropertyChanged(nameof(StoreIncludeSteamWishlist));
        OnPropertyChanged(nameof(StoreShowWishlist));
        OnPropertyChanged(nameof(StoreShowPopular));
        OnPropertyChanged(nameof(StoreShowBest));
        OnPropertyChanged(nameof(StoreShowNew));
        OnPropertyChanged(nameof(StoreShowLow));
        OnPropertyChanged(nameof(StoreShowSites));
        OnPropertyChanged(nameof(GameLibraryFolderPerLauncher));
        OnPropertyChanged(nameof(SteamGridDbApiKey));
        OnPropertyChanged(nameof(RawgApiKey));
        OnPropertyChanged(nameof(ApiLeagueApiKey));
        OnPropertyChanged(nameof(StoreShowSimilar));
        OnPropertyChanged(nameof(SteamApiKey));
        OnPropertyChanged(nameof(SteamId64));
        OnPropertyChanged(nameof(ShowGameInfo));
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
        settings.EnableWindowSwitch = EnableWindowSwitch;
        settings.EnableControllerShortcuts = EnableControllerShortcuts;
        settings.GameControllerProfiles = GameProfiles.Select(g => g.ToModel()).ToList();
        settings.ContextProfilesChangeMenu = ContextProfilesChangeMenu;
        settings.ContextProfilesChangeTheme = ContextProfilesChangeTheme;
        settings.ShowGameLibrary = ShowGameLibrary;
        settings.ShowStore = ShowStore;
        settings.BrowserMode = (RadialLauncher.Core.Models.BrowserMode)Math.Clamp(BrowserModeIndex, 0, 3);
        settings.BrowserHomeUrl = string.IsNullOrWhiteSpace(BrowserHomeUrl) ? "https://duckduckgo.com/" : BrowserHomeUrl.Trim();
        settings.BrowserSearchUrl = BrowserSearchUrl;
        settings.BrowserOpenLinksInside = BrowserOpenLinksInside;
        settings.BrowserFullscreen = BrowserFullscreen;
        settings.ShowBrowserMenu = ShowBrowserMenu;
        settings.BrowserBookmarks = TextToBookmarks(BrowserBookmarksText);
        settings.GgDealsApiKey = GgDealsApiKey ?? string.Empty;
        settings.GgDealsRegion = string.IsNullOrWhiteSpace(GgDealsRegion) ? "eu" : GgDealsRegion;
        settings.GgDealsRegionChosen = settings.GgDealsRegion != "eu";
        settings.StoreWishlist = StoreWishlist ?? string.Empty;
        settings.StoreIncludeSteamWishlist = StoreIncludeSteamWishlist;
        settings.StoreShowWishlist = StoreShowWishlist;
        settings.StoreShowPopular = StoreShowPopular;
        settings.StoreShowBest = StoreShowBest;
        settings.StoreShowNew = StoreShowNew;
        settings.StoreShowLow = StoreShowLow;
        settings.StoreShowSites = StoreShowSites;
        settings.GameLibraryFolderPerLauncher = GameLibraryFolderPerLauncher;
        settings.SteamGridDbApiKey = SteamGridDbApiKey ?? string.Empty;
        settings.RawgApiKey = RawgApiKey ?? string.Empty;
        settings.ApiLeagueApiKey = ApiLeagueApiKey ?? string.Empty;
        settings.StoreShowSimilar = StoreShowSimilar;
        settings.SteamApiKey = SteamApiKey ?? string.Empty;
        settings.SteamId64 = SteamId64 ?? string.Empty;
        settings.ShowGameInfo = ShowGameInfo;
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

        var sgdbKey = RadialLauncher.Core.Services.SteamGridDbKey.Resolve(SteamGridDbApiKey, PlatformService?.GetAppDataDirectory());
        if (string.IsNullOrWhiteSpace(sgdbKey))
        {
            GameLibraryStatus = "Enter a SteamGridDB API key first (steamgriddb.com → Preferences → API).";
            return;
        }

        IsScanningGames = true;
        try
        {
            var library = GameLibrarySnapshot();
            var progress = new Progress<string>(m => GameLibraryStatus = m);
            var saved = await _gameLibraryService.FetchArtworkAsync(library, sgdbKey, replaceExisting: false, progress);
            ReplaceGameLibrary(library);
            GameLibraryStatus = $"SteamGridDB: {saved} game(s) got new covers, icons or logos. Press Save to keep the changes.";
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

    private string GameInfoCachePath => Path.Combine(PlatformService?.GetAppDataDirectory() ?? Path.GetTempPath(), "gameinfo.json");

    /// <summary>The games the menus can show information for: the library and every Steam game in the menu.</summary>
    private List<RadialLauncher.Infrastructure.GameArt.GameRef> CollectGameRefs()
    {
        var refs = new List<RadialLauncher.Infrastructure.GameArt.GameRef>();
        foreach (var g in GameLibraryEntries)
        {
            var e = g.ToEntry();
            refs.Add(new(e.Name, e.Source == "steam" ? e.ExternalId : null));
        }

        void Walk(MenuNode n)
        {
            if (n.Type == MenuNodeType.App && RadialLauncher.Core.Services.ProtonDbCache.SteamAppIdOf(n) is { } id)
                refs.Add(new(n.Name, id));
            foreach (var c in n.Children) Walk(c);
        }
        Walk(BuildCurrentConfig().Root);
        return refs;
    }

    [RelayCommand]
    private async Task FetchGameInfoAsync()
    {
        if (IsFetchingInfo)
            return;
        var rawgKey = RadialLauncher.Core.Services.RawgKey.Resolve(RawgApiKey, PlatformService?.GetAppDataDirectory());
        if (string.IsNullOrWhiteSpace(rawgKey) && (string.IsNullOrWhiteSpace(SteamApiKey) || string.IsNullOrWhiteSpace(SteamId64)))
        {
            GameInfoStatus = "Enter a RAWG key, or a Steam key with your SteamID64, first.";
            return;
        }

        IsFetchingInfo = true;
        try
        {
            var refs = CollectGameRefs();
            if (refs.Count == 0)
            {
                GameInfoStatus = "No games found yet. Scan a launcher first.";
                return;
            }

            var progress = new Progress<string>(m => GameInfoStatus = m);
            var service = new RadialLauncher.Infrastructure.GameArt.GameInfoService();
            var count = await service.FetchAsync(refs, rawgKey, SteamApiKey, SteamId64, progress);
            RadialLauncher.Core.Services.GameInfoCache.Save(GameInfoCachePath);
            GameInfoStatus = $"Game information found for {count} of {refs.Count} game(s). It shows in the menu the next time it opens.";
        }
        catch (Exception ex)
        {
            GameInfoStatus = "Fetching game information failed: " + ex.Message;
        }
        finally
        {
            IsFetchingInfo = false;
        }
    }

    private string StoreCachePath => Path.Combine(PlatformService?.GetAppDataDirectory() ?? Path.GetTempPath(), "store.json");

    /// <summary>Asks gg.deals for the prices of the wishlist (and Steam's image server for the covers) and keeps them for the Store category.</summary>
    [RelayCommand]
    private async Task FetchStoreAsync()
    {
        if (IsFetchingStore)
            return;
        var key = RadialLauncher.Core.Services.GgDealsKey.Resolve(GgDealsApiKey, PlatformService?.GetAppDataDirectory());
        if (string.IsNullOrWhiteSpace(key))
        {
            StoreStatus = "Enter a gg.deals API key first (gg.deals/api).";
            return;
        }

        IsFetchingStore = true;
        var storeActivityOpen = false;
        try
        {
            var service = new RadialLauncher.Infrastructure.GameArt.StoreService();
            var settings = BuildCurrentConfig().Settings;
            var progress = new Progress<string>(m => { StoreStatus = m; RadialLauncher.App.Services.StoreActivity.Report(m); });
            RadialLauncher.App.Services.StoreActivity.Begin("Loading the Store…");
            storeActivityOpen = true;
            var result = await service.RefreshAllAsync(settings, key, RadialLauncher.Core.Services.DealCache.ArtFolder, TimeSpan.Zero, progress);
            RadialLauncher.Core.Services.DealCache.Save(StoreCachePath);
            var infoCount = 0;
            var rawgKey = RadialLauncher.Core.Services.RawgKey.Resolve(RawgApiKey, PlatformService?.GetAppDataDirectory());
            if (!string.IsNullOrWhiteSpace(rawgKey))
            {
                // gg.deals gives prices only: the description, genres and rating of each game come from RAWG (asked once per game, then kept in gameinfo.json)
                StoreStatus = "Reading game information from RAWG…";
                RadialLauncher.App.Services.StoreActivity.Report(StoreStatus);
                var games = RadialLauncher.Core.Services.DealCache.AllDeals().Where(d => !string.IsNullOrWhiteSpace(d.Title))
                    .Select(d => new RadialLauncher.Infrastructure.GameArt.GameRef(d.Title, d.AppId)).Take(100).ToList();
                infoCount = await new RadialLauncher.Infrastructure.GameArt.GameInfoService().FetchAsync(games, rawgKey, string.Empty, string.Empty, progress);
                RadialLauncher.Core.Services.GameInfoCache.Save(GameInfoCachePath);
            }
            StoreStatus = $"gg.deals: prices for {result.Priced} game(s) ({result.Wishlist} on your wishlist, {result.Listed} from Steam's lists), {result.Covers} new cover(s)"
                          + (infoCount > 0 ? $", game information for {infoCount} (RAWG, saved for next time)" : "")
                          + ". The Store shows them the next time the menu opens.";
        }
        catch (Exception ex)
        {
            StoreStatus = "Fetching prices failed: " + ex.Message;
        }
        finally
        {
            if (storeActivityOpen)
                RadialLauncher.App.Services.StoreActivity.End();
            IsFetchingStore = false;
        }
    }

    // ── ProtonDB ──
    [ObservableProperty] private string? _protonDbStatus;
    [ObservableProperty] private bool _isFetchingProton;

    private string ProtonCachePath => Path.Combine(PlatformService?.GetAppDataDirectory() ?? Path.GetTempPath(), "protondb.json");

    /// <summary>Asks ProtonDB for the rating of every Steam game in the library and in the menu, and keeps the answers for the tiles.</summary>
    [RelayCommand]
    private async Task FetchProtonDbAsync()
    {
        if (IsFetchingProton)
            return;
        IsFetchingProton = true;
        try
        {
            var ids = new HashSet<string>();
            foreach (var g in GameLibraryEntries)
                if (g.SourceLabel == GameSources.DisplayName("steam"))
                {
                    var e = g.ToEntry();
                    if (!string.IsNullOrWhiteSpace(e.ExternalId)) ids.Add(e.ExternalId!);
                }
            void Walk(MenuNode n)
            {
                if (RadialLauncher.Core.Services.ProtonDbCache.SteamAppIdOf(n) is { } id) ids.Add(id);
                foreach (var c in n.Children) Walk(c);
            }
            Walk(BuildCurrentConfig().Root);
            if (ids.Count == 0)
            {
                ProtonDbStatus = "No Steam games found yet. Scan the Steam library first.";
                return;
            }

            ProtonDbStatus = $"Asking ProtonDB about {ids.Count} game(s)…";
            var service = new RadialLauncher.Infrastructure.GameArt.ProtonDbService();
            var progress = new Progress<string>(m => ProtonDbStatus = m);
            var found = await service.FetchAsync(ids, progress);
            RadialLauncher.Core.Services.ProtonDbCache.Save(ProtonCachePath);
            ProtonDbStatus = $"ProtonDB: {found} of {ids.Count} game(s) have a rating. It shows on their tiles the next time the menu opens.";
        }
        catch (Exception ex)
        {
            ProtonDbStatus = "ProtonDB lookup failed: " + ex.Message;
        }
        finally
        {
            IsFetchingProton = false;
        }
    }
}
