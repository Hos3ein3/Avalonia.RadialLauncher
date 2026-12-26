using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.ViewModels;

/// <summary>One line of Diagnostics → Saved files: a kind of saved data, how much room it takes and (when allowed) its own Clear button.</summary>
public sealed class StorageRowViewModel
{
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string SizeText { get; init; }
    public required bool CanClear { get; init; }
    public required string Warning { get; init; }
    public bool HasWarning => Warning.Length > 0;
}

public partial class ManageViewModel
{
    public ObservableCollection<StorageRowViewModel> StorageRows { get; } = new();

    [ObservableProperty] private string _storageSummary = "Press “Scan saved files” to see what the app keeps on this computer.";

    private string AppDataPath => PlatformService?.GetAppDataDirectory() ?? Path.GetTempPath();

    [RelayCommand]
    public void ScanStorage()
    {
        var entries = StorageUsage.Scan(AppDataPath);
        StorageRows.Clear();
        foreach (var e in entries.OrderByDescending(e => e.Bytes))
        {
            StorageRows.Add(new StorageRowViewModel
            {
                Key = e.Category.Key,
                Title = e.Category.Title,
                Description = e.Category.Description,
                SizeText = e.Files == 0 ? "empty" : $"{StorageUsage.FormatSize(e.Bytes)} · {e.Files} file(s)",
                CanClear = e.Category.Clearable && e.Files > 0,
                Warning = e.Category.Warning
            });
        }

        var total = entries.Sum(e => e.Bytes);
        StorageSummary = $"{AppDataPath} — {StorageUsage.FormatSize(total)} in {entries.Sum(e => e.Files)} file(s).";
    }

    /// <summary>Clears one kind of saved data, forgets what the running app holds of it, and scans again.</summary>
    public void ClearStorage(string key)
    {
        var result = StorageUsage.Clear(AppDataPath, key);
        switch (key)
        {
            case "gameinfo": GameInfoCache.Clear(); GameDetailsCache.ClearDetails(); break;
            case "protondb": ProtonDbCache.Clear(); break;
            case "store": DealCache.Clear(); GameDetailsCache.ClearSimilar(); break;
            case "browser": BrowserHistory.Shared.Clear(); break;
        }

        ScanStorage();
        StatusMessage = $"Cleared {StorageUsage.Find(key)?.Title}: {result.Files} file(s), {StorageUsage.FormatSize(result.Bytes)} freed.";
    }

    public string? StorageTitleOf(string key) => StorageUsage.Find(key)?.Title;
    public string? StorageWarningOf(string key) => StorageUsage.Find(key)?.Warning;
}
