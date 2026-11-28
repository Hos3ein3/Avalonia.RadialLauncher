using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadialLauncher.App.Models;
using RadialLauncher.App.Services;

namespace RadialLauncher.App.ViewModels;

public partial class ControllerMapViewModel : ObservableObject
{
    public ObservableCollection<ControllerMapDefinition> Controllers { get; } = new(ControllerMapCatalog.GetControllers());

    [ObservableProperty]
    private ControllerMapDefinition? _selectedControllerItem;

    [ObservableProperty]
    private ControllerMapTheme? _selectedTheme;

    [ObservableProperty]
    private string? _activeImage;

    [ObservableProperty]
    private bool _hasMultipleThemes;

    [ObservableProperty]
    private string? _selectedButton;

    public event Action<string, string>? ButtonClicked;

    public ControllerMapViewModel()
    {
        SelectedControllerItem = Controllers.FirstOrDefault();
    }

    partial void OnSelectedControllerItemChanged(ControllerMapDefinition? value)
    {
        HasMultipleThemes = value?.Themes.Count > 1;
        SelectedTheme = value?.Themes.FirstOrDefault();
        ActiveImage = SelectedTheme?.Image ?? value?.Image;
    }

    partial void OnSelectedThemeChanged(ControllerMapTheme? value)
    {
        if (value is not null && !string.IsNullOrWhiteSpace(value.Image))
            ActiveImage = value.Image;
        else if (SelectedControllerItem is not null)
            ActiveImage = SelectedControllerItem.Image;
    }

    public void SetControllerById(string? controllerId)
    {
        var match = ControllerMapCatalog.FindById(controllerId);
        if (match is not null && !ReferenceEquals(SelectedControllerItem, match))
            SelectedControllerItem = match;
    }

    [RelayCommand]
    private void SelectButton(string? buttonName)
    {
        if (string.IsNullOrWhiteSpace(buttonName) || SelectedControllerItem is null)
            return;

        SelectedButton = buttonName;
        ButtonClicked?.Invoke(SelectedControllerItem.Id, buttonName);
    }
}
