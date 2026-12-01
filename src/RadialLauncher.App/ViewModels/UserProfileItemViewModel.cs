using CommunityToolkit.Mvvm.ComponentModel;

namespace RadialLauncher.App.ViewModels;

/// <summary>One row of the user-profile list in Settings → Profiles.</summary>
public sealed partial class UserProfileItemViewModel : ObservableObject
{
    public Guid Id { get; }

    [ObservableProperty] private string _name;
    [ObservableProperty] private bool _isActive;

    public bool CanSwitch => !IsActive;

    public UserProfileItemViewModel(Guid id, string name, bool isActive)
    {
        Id = id;
        _name = name;
        _isActive = isActive;
    }

    partial void OnIsActiveChanged(bool value) => OnPropertyChanged(nameof(CanSwitch));
}
