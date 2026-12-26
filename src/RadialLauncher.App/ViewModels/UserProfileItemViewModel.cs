using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.ViewModels;

public sealed record UserBaseOption(Guid Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>One row of the user-profile list in Settings → Profiles.</summary>
public sealed partial class UserProfileItemViewModel : ObservableObject
{
    public Guid Id { get; }

    [ObservableProperty] private string _name;
    [ObservableProperty] private bool _isActive;
    [ObservableProperty] private string _imagePath;
    [ObservableProperty] private Bitmap? _picture;

    public bool CanSwitch => !IsActive;
    public bool HasPicture => Picture is not null;
    public bool NoPicture => Picture is null;

    public string Initials
    {
        get
        {
            var parts = (Name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 0 ? "?" : parts.Length == 1 ? parts[0][..1].ToUpperInvariant() : (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
        }
    }

    public UserProfileItemViewModel(Guid id, string name, bool isActive, string? imagePath = null)
    {
        Id = id;
        _name = name;
        _isActive = isActive;
        _imagePath = imagePath ?? string.Empty;
        _picture = ProfilePictureStore.Load(_imagePath);
    }

    partial void OnIsActiveChanged(bool value) => OnPropertyChanged(nameof(CanSwitch));
    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(Initials));
    partial void OnPictureChanged(Bitmap? value) { OnPropertyChanged(nameof(HasPicture)); OnPropertyChanged(nameof(NoPicture)); }

    // ── what changes when switching to this user ──
    public static IReadOnlyList<string> ScopeOptions { get; } = new[]
    {
        "Everything changes (this user has a whole setup of their own)",
        "Only the look changes (menu and all other settings stay)",
        "Choose what changes"
    };

    private bool _loadingScope = true;
    public Func<UserProfileItemViewModel, Task>? ScopeChanged { get; set; }

    [ObservableProperty] private int _scopeIndex;
    [ObservableProperty] private bool _ownMenu;
    [ObservableProperty] private bool _ownMenuStyle = true;
    [ObservableProperty] private bool _ownColors = true;
    [ObservableProperty] private bool _ownSounds;
    [ObservableProperty] private bool _ownController;
    [ObservableProperty] private bool _ownGames;
    [ObservableProperty] private IReadOnlyList<UserBaseOption> _baseOptions = Array.Empty<UserBaseOption>();
    [ObservableProperty] private UserBaseOption? _selectedBase;

    public bool ShowCustomParts => ScopeIndex == 2;
    public bool ShowBase => ScopeIndex != 0;

    public UserSwitchScope Scope => ScopeIndex switch { 1 => UserSwitchScope.LookOnly, 2 => UserSwitchScope.Custom, _ => UserSwitchScope.Everything };

    public SettingParts OwnParts =>
        (OwnMenu ? SettingParts.Menu : 0) | (OwnMenuStyle ? SettingParts.MenuStyle : 0) | (OwnColors ? SettingParts.Colors : 0) |
        (OwnSounds ? SettingParts.Sounds : 0) | (OwnController ? SettingParts.Controller : 0) | (OwnGames ? SettingParts.Games : 0);

    public void LoadScope(UserProfileInfo info, IReadOnlyList<UserProfileInfo> users)
    {
        _loadingScope = true;
        ScopeIndex = info.Scope switch { UserSwitchScope.LookOnly => 1, UserSwitchScope.Custom => 2, _ => 0 };
        var parts = info.OwnParts;
        OwnMenu = parts.HasFlag(SettingParts.Menu);
        OwnMenuStyle = parts.HasFlag(SettingParts.MenuStyle);
        OwnColors = parts.HasFlag(SettingParts.Colors);
        OwnSounds = parts.HasFlag(SettingParts.Sounds);
        OwnController = parts.HasFlag(SettingParts.Controller);
        OwnGames = parts.HasFlag(SettingParts.Games);
        BaseOptions = users.Where(u => u.Id != info.Id && u.Scope == UserSwitchScope.Everything).Select(u => new UserBaseOption(u.Id, u.Name)).ToList();
        SelectedBase = BaseOptions.FirstOrDefault(o => o.Id == info.BaseUserId) ?? BaseOptions.FirstOrDefault();
        _loadingScope = false;
        OnPropertyChanged(nameof(ShowCustomParts));
        OnPropertyChanged(nameof(ShowBase));
    }

    private void ScopeEdited()
    {
        if (_loadingScope)
            return;
        OnPropertyChanged(nameof(ShowCustomParts));
        OnPropertyChanged(nameof(ShowBase));
        _ = ScopeChanged?.Invoke(this);
    }

    partial void OnScopeIndexChanged(int value) => ScopeEdited();
    partial void OnOwnMenuChanged(bool value) => ScopeEdited();
    partial void OnOwnMenuStyleChanged(bool value) => ScopeEdited();
    partial void OnOwnColorsChanged(bool value) => ScopeEdited();
    partial void OnOwnSoundsChanged(bool value) => ScopeEdited();
    partial void OnOwnControllerChanged(bool value) => ScopeEdited();
    partial void OnOwnGamesChanged(bool value) => ScopeEdited();
    partial void OnSelectedBaseChanged(UserBaseOption? value) => ScopeEdited();
}
