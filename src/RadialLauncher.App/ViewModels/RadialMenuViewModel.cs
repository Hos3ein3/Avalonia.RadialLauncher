using CommunityToolkit.Mvvm.ComponentModel;
using RadialLauncher.App.Resources;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.ViewModels;

public partial class RadialMenuViewModel : ObservableObject
{
    private readonly List<MenuNode> _openRingCategories = new();
    private readonly ICommandAvailabilityChecker? _availabilityChecker;
    private readonly IPowerMenuProvider? _powerMenuProvider;
    private readonly IMediaControlService? _mediaControlService;
    private readonly ISessionTimerService? _timerService;
    private readonly IPresentationModeService? _presentationService;
    private MenuNode _root = new() { Id = Guid.Empty, Name = "Home", Type = MenuNodeType.Category };

    public IReadOnlyList<MenuNode>? RecentItems { get; set; }
    public MenuNode? RunningAppsCategory { get; set; }
    public MenuNode? DevicesCategory { get; set; }

    [ObservableProperty]
    private MenuNode _currentCategory;

    [ObservableProperty]
    private int _currentPageIndex;

    [ObservableProperty]
    private AppSettings _settings = new();

    public RadialMenuViewModel(
        ICommandAvailabilityChecker? availabilityChecker = null,
        IPowerMenuProvider? powerMenuProvider = null,
        IMediaControlService? mediaControlService = null,
        ISessionTimerService? timerService = null,
        IPresentationModeService? presentationService = null)
    {
        _availabilityChecker = availabilityChecker;
        _powerMenuProvider = powerMenuProvider;
        _mediaControlService = mediaControlService;
        _timerService = timerService;
        _presentationService = presentationService;
        _currentCategory = _root;
        _openRingCategories.Add(_root);

        if (_timerService is not null)
        {
            _timerService.TimerChanged += () =>
            {
                OnPropertyChanged(nameof(IsTimerRunning));
                OnPropertyChanged(nameof(CenterSubtitle));
            };
        }
    }

    public bool IsTimerRunning => _timerService?.IsRunning == true;

    public IReadOnlyList<MenuNode> OpenRingCategories => _openRingCategories;
    public IReadOnlyList<MenuNode> CurrentItems => CurrentCategory.Children;
    public int PageCount => RadialLayoutCalculator.GetPageCount(CurrentCategory.Children.Count, GetEffectiveRingCapacity(CurrentCategory));
    public int? GetEffectiveRingCapacity(MenuNode category) =>
        Settings.EnableCustomLayoutSizing ? category.MaxSlicesPerRing : null;
    public bool CanGoBack => _openRingCategories.Count > 1;
    public string CenterTitle => _openRingCategories.Count <= 1
        ? AppStrings.HomeTitle
        : (string.IsNullOrWhiteSpace(CurrentCategory.Name) ? AppStrings.HomeTitle : CurrentCategory.Name);
    public string CenterSubtitle => _timerService is { IsRunning: true }
        ? $"{_timerService.Label} {_timerService.FormattedRemaining}"
        : $"{CurrentItems.Count} {(CurrentItems.Count == 1 ? "item" : "items")}";
    public bool ReduceAnimation => Settings.ReduceAnimation;
    public double OpacityFactor => Settings.OpacityPercent / 100.0;
    public int VersionTick { get; private set; }
    public string ActiveProfileName { get; private set; } = "Default";

    public void SetActiveProfileName(string? name)
    {
        var resolved = string.IsNullOrWhiteSpace(name) ? "Default" : name.Trim();
        if (ActiveProfileName != resolved)
        {
            ActiveProfileName = resolved;
            OnPropertyChanged(nameof(ActiveProfileName));
        }
    }

    public bool IsNodeAvailable(MenuNode node)
    {
        if (!node.IsEnabled)
            return false;

        if (node.Type == MenuNodeType.Category)
            return true;

        return _availabilityChecker is null || _availabilityChecker.IsAppAvailable(node.AppDetails);
    }

    public void LoadConfig(MenuConfig config, bool resetNavigation = true, MenuNode? effectiveRoot = null)
    {
        _root = (effectiveRoot ?? config.Root).Clone();
        Settings = config.Settings.Clone();
        Settings.Normalize();

        // Build the live system categories, then put each one where the user placed its stand-in in the Menu editor
        // (or at the end if there is none). A stand-in with no live content (feature off, nothing running...) disappears.
        var live = new Dictionary<Guid, MenuNode>();
        void AddLive(string key, MenuNode? node)
        {
            if (node is null)
                return;
            var entry = SystemCategoryCatalog.All.First(e => e.Key == key);
            node.Id = entry.Id;
            live[entry.Id] = node;
        }

        if (Settings.ShowRecentMenu && RecentItems is { Count: > 0 })
        {
            AddLive("recent", new MenuNode
            {
                Name = "Recent",
                IconPath = "builtin:star",
                Type = MenuNodeType.Category,
                IsEnabled = true,
                Children = RecentItems.Select(x => x.Clone()).ToList()
            });
        }

        if (Settings.ShowMediaControls && _mediaControlService is not null)
            AddLive("media", _mediaControlService.CreateMediaCategory());

        if (Settings.ShowRunningApps && RunningAppsCategory is { Children.Count: > 0 })
            AddLive("running", RunningAppsCategory.Clone());

        if (Settings.ShowTimerMenu && _timerService is not null)
            AddLive("timer", _timerService.CreateTimerCategory());

        if (Settings.ShowFocusMenu && _presentationService is not null)
            AddLive("focus", _presentationService.CreateFocusCategory());

        if (Settings.ShowDeviceSwitcherMenu && DevicesCategory is { Children.Count: > 0 })
            AddLive("devices", DevicesCategory.Clone());

        if (Settings.ShowResourceMonitor)
        {
            // Like Power: a single entry in the menu that opens the task manager.
            AddLive("monitor", new MenuNode
            {
                Name = "Task manager",
                IconPath = "builtin:desktop",
                Type = MenuNodeType.App,
                IsEnabled = true,
                AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenResourceMonitor, Command = "monitor" }
            });
        }

        if (Settings.ShowGameLibrary)
            AddLive("games", BuildGamesCategory(config.GameLibrary, Settings.GameLibraryFolderPerLauncher));

        if (Settings.ShowPowerMenu && _powerMenuProvider is not null)
            AddLive("power", _powerMenuProvider.CreatePowerCategory());

        var placed = new HashSet<Guid>();
        ReplaceSystemPlaceholders(_root, live, placed);
        foreach (var entry in SystemCategoryCatalog.All)
        {
            if (live.TryGetValue(entry.Id, out var node) && !placed.Contains(entry.Id))
                _root.Children.Add(node);
        }

        if (resetNavigation)
        {
            ResetToRoot();
        }
        else
        {
            // Rebuild open ring path by matching IDs if they still exist
            var oldIds = _openRingCategories.Select(c => c.Id).ToList();
            _openRingCategories.Clear();
            _openRingCategories.Add(_root);

            var treeService = new MenuTreeService();
            foreach (var id in oldIds.Skip(1))
            {
                var match = treeService.FindNode(_root, id);
                if (match is { Type: MenuNodeType.Category })
                    _openRingCategories.Add(match);
                else
                    break;
            }

            CurrentCategory = _openRingCategories[^1];
            CurrentPageIndex = Math.Clamp(CurrentPageIndex, 0, Math.Max(0, PageCount - 1));
            NotifyLayerChanged();
        }
    }

    /// <summary>The Games category: one entry per visible game, optionally grouped into a folder per launcher.</summary>
    private static MenuNode? BuildGamesCategory(IReadOnlyList<GameLibraryEntry>? library, bool folderPerLauncher)
    {
        var games = (library ?? []).Where(g => !g.Hidden && !string.IsNullOrWhiteSpace(g.Name) && !string.IsNullOrWhiteSpace(g.Command)).ToList();
        if (games.Count == 0)
            return null;

        static Guid IdFor(string key) => new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes("game:" + key)));

        static MenuNode ToNode(GameLibraryEntry g) => new()
        {
            Id = IdFor(g.Id),
            Name = g.Name,
            IconPath = !string.IsNullOrWhiteSpace(g.ArtworkPath) && File.Exists(g.ArtworkPath) ? g.ArtworkPath : "builtin:games",
            Type = MenuNodeType.App,
            IsEnabled = true,
            AppDetails = new AppItemDetails
            {
                LaunchType = g.LaunchType,
                Command = g.Command,
                Arguments = g.Arguments,
                WorkingDirectory = g.WorkingDirectory
            }
        };

        var category = new MenuNode { Name = "Games", IconPath = "builtin:games", Type = MenuNodeType.Category, IsEnabled = true };
        var sources = games.Select(g => g.Source).Distinct().ToList();
        if (!folderPerLauncher || sources.Count == 0)
        {
            category.Children = games.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Select(ToNode).ToList();
            return category;
        }

        foreach (var source in sources.OrderBy(s => GameSources.DisplayName(s), StringComparer.OrdinalIgnoreCase))
        {
            category.Children.Add(new MenuNode
            {
                Id = IdFor("source:" + source),
                Name = GameSources.DisplayName(source),
                IconPath = "builtin:games",
                Type = MenuNodeType.Category,
                IsEnabled = true,
                Children = games.Where(g => g.Source == source).OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Select(ToNode).ToList()
            });
        }

        return category;
    }

    private static void ReplaceSystemPlaceholders(MenuNode parent, Dictionary<Guid, MenuNode> live, HashSet<Guid> placed)
    {
        for (var i = parent.Children.Count - 1; i >= 0; i--)
        {
            var child = parent.Children[i];
            if (child.IsSystemPlaceholder)
            {
                if (live.TryGetValue(child.Id, out var node) && placed.Add(child.Id))
                    parent.Children[i] = node;
                else
                    parent.Children.RemoveAt(i);
                continue;
            }

            if (child.Type == MenuNodeType.Category)
                ReplaceSystemPlaceholders(child, live, placed);
        }
    }

    public void ResetToRoot()
    {
        _openRingCategories.Clear();
        _openRingCategories.Add(_root);
        CurrentCategory = _root;
        CurrentPageIndex = 0;
        NotifyLayerChanged();
    }

    public void OpenCategoryInRing(MenuNode category, int sourceRingIndex)
    {
        if (category.Type != MenuNodeType.Category || !category.IsEnabled)
            return;

        if (sourceRingIndex + 1 < _openRingCategories.Count &&
            _openRingCategories[sourceRingIndex + 1].Id == category.Id &&
            _openRingCategories.Count == sourceRingIndex + 2)
        {
            return;
        }

        // Keep rings 0..sourceRingIndex and append this category as ring sourceRingIndex + 1
        var keepCount = Math.Clamp(sourceRingIndex + 1, 1, _openRingCategories.Count);
        if (_openRingCategories.Count > keepCount)
            _openRingCategories.RemoveRange(keepCount, _openRingCategories.Count - keepCount);

        if (_openRingCategories[^1].Id != category.Id)
            _openRingCategories.Add(category);

        CurrentCategory = category;
        CurrentPageIndex = 0;
        NotifyLayerChanged();
    }

    public void CollapseOuterRingsAfter(int ringIndex)
    {
        var keepCount = Math.Clamp(ringIndex + 1, 1, _openRingCategories.Count);
        if (_openRingCategories.Count <= keepCount)
            return;

        _openRingCategories.RemoveRange(keepCount, _openRingCategories.Count - keepCount);
        CurrentCategory = _openRingCategories[^1];
        CurrentPageIndex = 0;
        NotifyLayerChanged();
    }

    public void OpenCategory(MenuNode category) =>
        OpenCategoryInRing(category, _openRingCategories.Count - 1);

    public void GoBack()
    {
        if (_openRingCategories.Count <= 1)
            return;

        _openRingCategories.RemoveAt(_openRingCategories.Count - 1);
        CurrentCategory = _openRingCategories[^1];
        CurrentPageIndex = 0;
        NotifyLayerChanged();
    }

    public void NavigateToBreadcrumb(MenuNode category)
    {
        var idx = _openRingCategories.FindIndex(c => c.Id == category.Id);
        if (idx < 0)
            return;

        if (_openRingCategories.Count > idx + 1)
            _openRingCategories.RemoveRange(idx + 1, _openRingCategories.Count - (idx + 1));

        CurrentCategory = _openRingCategories[^1];
        CurrentPageIndex = 0;
        NotifyLayerChanged();
    }

    public void NextPage()
    {
        if (CurrentPageIndex + 1 < PageCount)
        {
            CurrentPageIndex++;
            NotifyLayerChanged();
        }
    }

    public void PreviousPage()
    {
        if (CurrentPageIndex > 0)
        {
            CurrentPageIndex--;
            NotifyLayerChanged();
        }
    }

    private void NotifyLayerChanged()
    {
        VersionTick++;
        OnPropertyChanged(nameof(OpenRingCategories));
        OnPropertyChanged(nameof(CurrentItems));
        OnPropertyChanged(nameof(PageCount));
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CenterTitle));
        OnPropertyChanged(nameof(CenterSubtitle));
        OnPropertyChanged(nameof(ReduceAnimation));
        OnPropertyChanged(nameof(OpacityFactor));
        OnPropertyChanged(nameof(VersionTick));
    }
}
