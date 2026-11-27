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

        if (Settings.ShowRecentMenu && RecentItems is { Count: > 0 })
        {
            _root.Children.Add(new MenuNode
            {
                Id = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeee0003"),
                Name = "Recent",
                IconPath = "builtin:star",
                Type = MenuNodeType.Category,
                IsEnabled = true,
                Children = RecentItems.Select(x => x.Clone()).ToList()
            });
        }

        if (Settings.ShowMediaControls && _mediaControlService is not null)
        {
            _root.Children.Add(_mediaControlService.CreateMediaCategory());
        }

        if (Settings.ShowRunningApps && RunningAppsCategory is { Children.Count: > 0 })
        {
            _root.Children.Add(RunningAppsCategory.Clone());
        }

        if (Settings.ShowTimerMenu && _timerService is not null)
        {
            _root.Children.Add(_timerService.CreateTimerCategory());
        }

        if (Settings.ShowFocusMenu && _presentationService is not null)
        {
            _root.Children.Add(_presentationService.CreateFocusCategory());
        }

        if (Settings.ShowDeviceSwitcherMenu && DevicesCategory is { Children.Count: > 0 })
        {
            _root.Children.Add(DevicesCategory.Clone());
        }

        if (Settings.ShowPowerMenu && _powerMenuProvider is not null)
        {
            _root.Children.Add(_powerMenuProvider.CreatePowerCategory());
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
