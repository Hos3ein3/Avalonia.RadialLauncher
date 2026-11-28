using RadialLauncher.Core.Models;

namespace RadialLauncher.App.ViewModels;

public sealed record SystemInfoGroupViewModel(string Title, IReadOnlyList<SystemInfoEntry> Items);
