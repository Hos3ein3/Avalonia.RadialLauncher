using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.ViewModels;

// Features & System: startup menu + resource monitor.  Themes: console styles (PS5 / PS4 / PS3 / Xbox One / Xbox 360).
public partial class ManageViewModel
{
    [ObservableProperty] private bool _showMenuOnStartup;
    [ObservableProperty] private bool _showResourceMonitor;
    [ObservableProperty] private bool _resourceMonitorAlwaysOn;
    [ObservableProperty] private ScreenCorner _resourceMonitorCorner = ScreenCorner.TopRight;
    [ObservableProperty] private int _resourceMonitorScalePercent = 100;

    partial void OnShowMenuOnStartupChanged(bool value) => MarkDirty();
    partial void OnShowResourceMonitorChanged(bool value)
    {
        MarkDirty();
        SyncSystemPlaceholder("monitor", value);
        RefreshValidationAndPreview();
    }
    partial void OnResourceMonitorAlwaysOnChanged(bool value) => MarkDirty();
    partial void OnResourceMonitorCornerChanged(ScreenCorner value) => MarkDirty();
    partial void OnResourceMonitorScalePercentChanged(int value) => MarkDirty();

    public ObservableCollection<ConsoleStyleViewModel> ConsoleStyleItems { get; } = new();

    private void LoadConsoleFromSettings(AppSettings s)
    {
        _showMenuOnStartup = s.ShowMenuOnStartup;
        _showResourceMonitor = s.ShowResourceMonitor;
        _resourceMonitorAlwaysOn = s.ResourceMonitorAlwaysOn;
        _resourceMonitorCorner = s.ResourceMonitorCorner;
        _resourceMonitorScalePercent = s.ResourceMonitorScalePercent;

        ConsoleStyleItems.Clear();
        foreach (var style in ConsoleStyles.All)
            ConsoleStyleItems.Add(new ConsoleStyleViewModel(style, s.ConsoleStyleFor(style), OnConsoleStyleEdited, UseConsoleStyle));
    }

    private void NotifyConsoleLoaded()
    {
        OnPropertyChanged(nameof(ShowMenuOnStartup));
        OnPropertyChanged(nameof(ShowResourceMonitor));
        OnPropertyChanged(nameof(ResourceMonitorAlwaysOn));
        OnPropertyChanged(nameof(ResourceMonitorCorner));
        OnPropertyChanged(nameof(ResourceMonitorScalePercent));
    }

    private void ApplyConsoleToSettings(AppSettings settings)
    {
        settings.ShowMenuOnStartup = ShowMenuOnStartup;
        settings.ShowResourceMonitor = ShowResourceMonitor;
        settings.ResourceMonitorAlwaysOn = ResourceMonitorAlwaysOn;
        settings.ResourceMonitorCorner = ResourceMonitorCorner;
        settings.ResourceMonitorScalePercent = ResourceMonitorScalePercent;

        // Only palettes that differ from the console's own look are stored; the rest keep following the built-in defaults.
        settings.ConsoleStyles = ConsoleStyleItems
            .Where(i => i.IsCustomized)
            .ToDictionary(i => ConsoleStyles.Key(i.Style), i => i.ToSettings());
    }

    private void OnConsoleStyleEdited() => MarkDirty();

    private void UseConsoleStyle(MenuStyleMode style) => MenuStyle = style;
}
