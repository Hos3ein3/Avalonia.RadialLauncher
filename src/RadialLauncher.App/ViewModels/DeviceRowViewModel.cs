using CommunityToolkit.Mvvm.ComponentModel;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.ViewModels;

/// <summary>One device line on the I/O tab.</summary>
public sealed partial class DeviceRowViewModel : ObservableObject
{
    public DeviceRowViewModel(DeviceInfo info) => Info = info;

    public DeviceInfo Info { get; }
    public DeviceKind Kind => Info.Kind;
    public string Name => Info.Name;
    public string Detail => Info.Detail;
    public bool IsDefault => Info.IsDefault;

    public bool IsAudio => Kind is DeviceKind.AudioOutput or DeviceKind.AudioInput;
    public bool IsController => Kind == DeviceKind.Controller;
    public bool IsDisplay => Kind == DeviceKind.Display;
}

public sealed class DeviceSectionViewModel
{
    public DeviceSectionViewModel(string title, string emptyText, DeviceKind kind, IReadOnlyList<DeviceRowViewModel> rows)
    {
        Title = title;
        EmptyText = emptyText;
        Kind = kind;
        Rows = rows;
    }

    public string Title { get; }
    public string EmptyText { get; }
    public DeviceKind Kind { get; }
    public IReadOnlyList<DeviceRowViewModel> Rows { get; }
    public bool IsEmpty => Rows.Count == 0;
    public string Heading => $"{Title} ({Rows.Count})";
}
