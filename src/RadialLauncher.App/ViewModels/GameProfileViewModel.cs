using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.ViewModels;

/// <summary>One "button → action" change inside a game profile.</summary>
public sealed partial class ButtonOverrideViewModel : ObservableObject
{
    private readonly Action _changed;

    public string Key { get; }
    public string Label { get; }

    [ObservableProperty] private ControllerAction _action;

    public ButtonOverrideViewModel(string key, string label, ControllerAction action, Action changed)
    {
        Key = key;
        Label = label;
        _action = action;
        _changed = changed;
    }

    partial void OnActionChanged(ControllerAction value) => _changed();
}

/// <summary>Editable controller profile for one game (see <see cref="GameControllerProfile"/>).</summary>
public sealed partial class GameProfileViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly Func<string, string> _labelOf;
    private bool _loading = true;

    public Guid Id { get; }
    public static IReadOnlyList<ControllerAction> ActionOptions { get; } = Enum.GetValues<ControllerAction>();

    [ObservableProperty] private string _name;
    [ObservableProperty] private bool _enabled;
    private string _processNames;
    [ObservableProperty] private bool _ignoreAllButtons;
    [ObservableProperty] private string? _newButtonLabel;

    public ObservableCollection<ButtonOverrideViewModel> Overrides { get; } = new();

    /// <summary>The game's programs, shown as removable chips (picked with "Select a program", never typed).</summary>
    public ObservableCollection<string> Programs { get; } = new();

    private string ProcessNames => string.Join(", ", Programs);
    public IReadOnlyList<string> ButtonLabels { get; }

    public GameProfileViewModel(GameControllerProfile model, Func<string, string> labelOf, Action changed)
    {
        _changed = changed;
        _labelOf = labelOf;
        Id = model.Id;
        _name = model.Name;
        _enabled = model.Enabled;
        foreach (var p in model.ProcessList())
            Programs.Add(p);
        _ignoreAllButtons = model.IgnoreAllButtons;
        ButtonLabels = ControllerButtonLabels.OverridableKeys.Select(labelOf).ToList();
        foreach (var (key, action) in model.Overrides.OrderBy(o => o.Key))
            Overrides.Add(new ButtonOverrideViewModel(key, labelOf(key), action, Changed));
        _loading = false;
    }

    public GameControllerProfile ToModel() => new()
    {
        Id = Id,
        Name = string.IsNullOrWhiteSpace(Name) ? "Game profile" : Name.Trim(),
        Enabled = Enabled,
        ProcessNames = ProcessNames,
        IgnoreAllButtons = IgnoreAllButtons,
        Overrides = Overrides.ToDictionary(o => o.Key, o => o.Action, StringComparer.OrdinalIgnoreCase)
    };

    private void Changed()
    {
        if (!_loading)
            _changed();
    }

    partial void OnNameChanged(string value) => Changed();
    partial void OnEnabledChanged(bool value) => Changed();
    partial void OnIgnoreAllButtonsChanged(bool value) => Changed();

    /// <summary>Adds a change for the chosen button; the action starts as "None" (= the launcher ignores that button).</summary>
    [RelayCommand]
    private void AddOverride()
    {
        if (string.IsNullOrWhiteSpace(NewButtonLabel))
            return;

        var key = ControllerButtonLabels.OverridableKeys.FirstOrDefault(k => _labelOf(k) == NewButtonLabel);
        if (key is null || Overrides.Any(o => string.Equals(o.Key, key, StringComparison.OrdinalIgnoreCase)))
            return;

        Overrides.Add(new ButtonOverrideViewModel(key, _labelOf(key), ControllerAction.None, Changed));
        Changed();
    }

    [RelayCommand]
    private void RemoveOverride(ButtonOverrideViewModel? item)
    {
        if (item is not null && Overrides.Remove(item))
            Changed();
    }

    public void AddProcess(string processName)
    {
        var name = GameControllerProfile.NormalizeProcessName(processName);
        if (name.Length == 0 || Programs.Any(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase)))
            return;
        Programs.Add(name);
        Changed();
    }

    [RelayCommand]
    private void RemoveProgram(string? name)
    {
        if (name is not null && Programs.Remove(name))
            Changed();
    }
}
