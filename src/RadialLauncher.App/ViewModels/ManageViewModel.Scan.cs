using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.ViewModels;

// Features & System → "Scan this computer": finds installed programs, games and launchers and suggests a menu from them.
public partial class ManageViewModel
{
    public sealed record ScanOutcome(IReadOnlyList<ScanSuggestion> Suggestions, int AlreadyInMenu);

    private static void CollectMenuKeys(MenuNode node, HashSet<string> commands, HashSet<string> names)
    {
        foreach (var child in node.Children)
        {
            if (child.Type == MenuNodeType.App)
            {
                if (!string.IsNullOrWhiteSpace(child.AppDetails?.Command))
                    commands.Add(child.AppDetails!.Command.Trim());
                if (!string.IsNullOrWhiteSpace(child.Name))
                    names.Add(child.Name.Trim());
            }
            CollectMenuKeys(child, commands, names);
        }
    }

    /// <summary>Finds everything this computer can run (installed programs plus the games of the launchers it knows) and sorts it into categories.</summary>
    public async Task<ScanOutcome> ScanThisComputerAsync()
    {
        var found = new List<ScanSuggestion>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // games first, so a game that also has a Start Menu shortcut stays a game
        if (_gameLibraryService is not null)
        {
            foreach (var source in _gameLibraryService.SourcesForThisPlatform())
            {
                try
                {
                    var result = await _gameLibraryService.ScanAsync(source.Key, Array.Empty<GameLibraryEntry>());
                    foreach (var g in result.Library.Where(g => !g.Hidden && !string.IsNullOrWhiteSpace(g.Name) && !string.IsNullOrWhiteSpace(g.Command)))
                        if (seenNames.Add(g.Name.Trim()))
                            found.Add(new ScanSuggestion
                            {
                                Category = AppCategorizer.Games, Name = g.Name.Trim(), LaunchType = g.LaunchType, Command = g.Command,
                                Arguments = g.Arguments, IconPath = g.ArtworkPath, Source = GameSources.DisplayName(g.Source)
                            });
                }
                catch { }
            }
        }

        IReadOnlyList<InstalledAppEntry> apps;
        try { apps = await _installedAppsProvider.GetInstalledAppsAsync(); }
        catch { apps = Array.Empty<InstalledAppEntry>(); }
        foreach (var a in apps.Where(a => !string.IsNullOrWhiteSpace(a.Name) && !string.IsNullOrWhiteSpace(a.Command)))
            if (seenNames.Add(a.Name.Trim()))
                found.Add(new ScanSuggestion
                {
                    Category = AppCategorizer.Classify(a.Name, a.Command, a.Hint), Name = a.Name.Trim(), LaunchType = a.LaunchType,
                    Command = a.Command, Arguments = a.Arguments, IconPath = a.IconPath, Source = a.SourceDescription
                });

        // what is already in the menu is not suggested again
        var commands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectMenuKeys(BuildCurrentConfig().Root, commands, names);
        var fresh = found.Where(f => !commands.Contains(f.Command.Trim()) && !names.Contains(f.Name)).ToList();
        foreach (var f in fresh)
            f.Selected = AppCategorizer.SelectedByDefault(f.Category);

        var order = AppCategorizer.All.Select(c => c.Name).ToList();
        var sorted = fresh.OrderBy(f => order.IndexOf(f.Category)).ThenBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return new ScanOutcome(sorted, found.Count - fresh.Count);
    }

    /// <summary>Adds the chosen suggestions to the menu, each under a category folder of its kind (an existing folder of that name is reused).</summary>
    public int AddScanSuggestions(IEnumerable<ScanSuggestion> chosen)
    {
        var list = chosen.ToList();
        if (list.Count == 0)
            return 0;
        var model = BuildCurrentConfig();
        foreach (var group in list.GroupBy(s => s.Category))
        {
            var folder = model.Root.Children.FirstOrDefault(c => c.Type == MenuNodeType.Category && string.Equals(c.Name, group.Key, StringComparison.OrdinalIgnoreCase));
            if (folder is null)
            {
                folder = _treeService.AddCategory(model.Root, group.Key);
                folder.IconPath = AppCategorizer.IconFor(group.Key);
            }
            foreach (var s in group)
            {
                var node = _treeService.AddApp(folder, s.Name, s.Command);
                node.IconPath = s.IconPath;
                node.AppDetails = new AppItemDetails { LaunchType = s.LaunchType, Command = s.Command, Arguments = s.Arguments };
            }
        }
        ReloadKeepingSelection(model, null);
        return list.Count;
    }
}
