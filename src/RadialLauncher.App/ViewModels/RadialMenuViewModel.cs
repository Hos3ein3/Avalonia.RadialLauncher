using CommunityToolkit.Mvvm.ComponentModel;
using RadialLauncher.App.Resources;
using RadialLauncher.App.Services;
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

    /// <summary>Builds the live "Task manager" folder (running programs with CPU / RAM / GPU / network use).</summary>
    public Func<MenuNode?>? TaskManagerProvider { get; set; }

    /// <summary>Builds the live "Gallery" folder (the files in Assets/myMedia/gallery).</summary>
    public Func<MenuNode?>? GalleryProvider { get; set; }
    public Func<MenuNode?>? ConnectedDevicesProvider { get; set; }
    public Func<MenuNode?>? ProfileProvider { get; set; }
    /// <summary>The menu style a context-aware profile asks for (not saved); null = the one in the settings.</summary>
    public MenuStyleMode? StyleOverride { get; set; }
    /// <summary>Example Games category for the Menu editor's live preview when the library is empty.</summary>
    public Func<MenuNode?>? GamesSampleProvider { get; set; }
    public Func<MenuNode?>? StoreSampleProvider { get; set; }

    /// <summary>Puts the items of a built-in category in the order the user chose in the Menu editor (by item name; the rest keep their order and go last).</summary>
    private void ApplyBuiltInOrder(string key, MenuNode node)
    {
        if (Settings.BuiltInItemOrder is { } all && all.TryGetValue(key, out var names) && names.Count > 0 && node.Children.Count > 1)
        {
            node.Children = node.Children.Select((c, i) => (c, i))
                .OrderBy(x => { var r = names.IndexOf(x.c.Name); return r < 0 ? int.MaxValue : r; })
                .ThenBy(x => x.i).Select(x => x.c).ToList();
        }
    }

    private MenuConfig? _lastConfig;

    /// <summary>Re-reads the live task list without leaving the current folder.</summary>
    public void RefreshTaskManager()
    {
        if (_lastConfig is null || !OpenRingCategories.Any(c => c.Id == SystemCategoryCatalog.All.First(e => e.Key == "monitor").Id))
            return;

        IsLiveRefresh = true;
        try { LoadConfig(_lastConfig, resetNavigation: false); }
        finally { IsLiveRefresh = false; }
    }

    /// <summary>True while a periodic task-list refresh reloads the menu, so views keep the cursor where it is.</summary>
    public bool IsLiveRefresh { get; private set; }

    public void LoadConfig(MenuConfig config, bool resetNavigation = true, MenuNode? effectiveRoot = null)
    {
        _lastConfig = config;
        GameInfoDisplay.SetLibrary(config.GameLibrary.Where(g => !g.Hidden).Select(g => g.Name));
        _root = (effectiveRoot ?? config.Root).Clone();
        Settings = config.Settings.Clone();
        Settings.Normalize();
        if (StyleOverride is { } styleFromProfile)
            Settings.MenuStyle = styleFromProfile;
        // the Date & time badge can be switched off for single themes (Menu editor → Built-in categories)
        if (Settings.HiddenSystemCategoriesByStyle.TryGetValue(Settings.MenuStyle.ToString(), out var hiddenClock) && hiddenClock.Contains("clock"))
            Settings.ShowDateAndTime = false;
        if (Settings.MenuOrderPerTheme && MenuOrderService.StyleKey(Settings.MenuStyle) is { } orderKey &&
            config.StyleMenuOrders.TryGetValue(orderKey, out var themeOrder))
            MenuOrderService.Apply(_root, themeOrder);

        // Build the live system categories, then put each one where the user placed its stand-in in the Menu editor
        // (or at the end if there is none). A stand-in with no live content (feature off, nothing running...) disappears.
        var live = new Dictionary<Guid, MenuNode>();
        void AddLive(string key, MenuNode? node)
        {
            if (node is null)
                return;
            if (Settings.HiddenSystemCategoriesByStyle.TryGetValue(Settings.MenuStyle.ToString(), out var hiddenHere) && hiddenHere.Contains(key))
                return;
            var entry = SystemCategoryCatalog.All.First(e => e.Key == key);
            node.Id = entry.Id;
            ApplyBuiltInOrder(key, node);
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

        if (Settings.ShowGalleryMenu && GalleryProvider is not null)
            AddLive("gallery", GalleryProvider());

        if (Settings.ShowConnectedDevices && ConnectedDevicesProvider is not null)
            AddLive("connected", ConnectedDevicesProvider());



        if (Settings.ShowGameLibrary)
            AddLive("games", BuildGamesCategory(config.GameLibrary, Settings.GameLibraryFolderPerLauncher) ?? GamesSampleProvider?.Invoke());

        if (Settings.ShowBrowserMenu)
            AddLive("browser", BuildBrowserCategory(Settings));

        if (Settings.ShowStore)
            AddLive("store", BuildStoreCategory(Settings) ?? StoreSampleProvider?.Invoke());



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
            MenuNode? headerRoot = null;          // Task manager / Power are not in the tree: their folders are searched inside them
            foreach (var id in oldIds.Skip(1))
            {
                var match = treeService.FindNode(_root, id);
                if (match is null && SystemCategoryCatalog.Find(id) is { } hdr && SystemCategoryCatalog.IsHeaderOnly(hdr.Key))
                    match = headerRoot = BuildHeaderCategory(hdr.Key);
                else if (match is null && headerRoot is not null)
                    match = treeService.FindNode(headerRoot, id);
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

    /// <summary>
    /// The Store: lists as sub-categories - Your wishlist, Most popular (Steam top sellers), Best deals (Steam specials, biggest discount first),
    /// New releases and Historical low - each game with its cover, price, discount, lowest price and bundles. Each opens its gg.deals page.
    /// </summary>
    public static MenuNode BuildStoreCategory(AppSettings settings)
    {
        var category = new MenuNode { Name = "Store", IconPath = "builtin:store", Type = MenuNodeType.Category, IsEnabled = true, LoadKey = "store" };

        MenuNode Item(DealInfo d, string list) => new()
        {
            Id = GameNodeId($"store:{list}:{d.AppId}"),
            Name = string.IsNullOrWhiteSpace(d.Title) ? "Game " + d.AppId : d.Title,
            IconPath = DealCache.CoverPath(d.AppId) ?? "builtin:store",          // the game's own picture, not a shop symbol
            CoverArtPath = DealCache.CoverPath(d.AppId),
            LogoPath = DealCache.LogoPath(d.AppId),
            PriceBadge = DealCache.Badge(d),
            DiscountBadge = d.DiscountPercent > 0 ? $"-{d.DiscountPercent}%" : null,
            HistoricalLow = d.AtHistoricalLow,
            InfoText = DealCache.Detail(d),
            SteamAppIdHint = d.AppId,
            LoadKey = "steam:" + d.AppId,
            StoreGame = true,
            Type = MenuNodeType.App,
            IsEnabled = true,
            AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = d.Url }
        };

        void AddList(string key, string name, string icon, IEnumerable<string> ids, bool on, bool cheapestFirst = false)
        {
            if (!on)
                return;
            var deals = ids.Select(DealCache.Get).Where(d => d is not null && !string.IsNullOrWhiteSpace(d.Url)).Select(d => d!).ToList();
            if (cheapestFirst)
                deals = deals.OrderBy(d => d.BestNow ?? d.SteamPrice ?? decimal.MaxValue).ToList();
            if (deals.Count == 0)
                return;
            category.Children.Add(new MenuNode
            {
                Id = GameNodeId("store:list:" + key),
                Name = name,
                IconPath = icon,
                CoverArtPath = deals.Select(d => DealCache.CoverPath(d.AppId)).FirstOrDefault(c => c is not null),
                Type = MenuNodeType.Category,
                IsEnabled = true,
                Children = deals.Select(d => Item(d, key)).ToList()
            });
        }

        AddList("wishlist", "Your wishlist", "builtin:heart", DealCache.WishlistIds(settings), settings.StoreShowWishlist, cheapestFirst: true);
        AddList("popular", "Most popular", "builtin:crown", DealCache.List("popular"), settings.StoreShowPopular);
        AddList("best", "Best deals", "builtin:award", DealCache.List("best"), settings.StoreShowBest);
        AddList("new", "New releases", "builtin:rocket", DealCache.List("new"), settings.StoreShowNew);
        AddList("low", "Historical low", "builtin:trophy", DealCache.List("low"), settings.StoreShowLow, cheapestFirst: true);

        if (settings.StoreShowSimilar && BuildSimilarGames(settings) is { } similar)
            category.Children.Add(similar);

        if (settings.StoreShowSites)
            category.Children.Add(BuildStoreSites());

        category.Children.Add(new MenuNode
        {
            Id = GameNodeId("store:site"),
            Name = category.Children.Count == 0 ? "Open gg.deals (add games to your wishlist in Settings)" : "More deals on gg.deals",
            IconPath = "builtin:globe",
            InfoText = "Prices by gg.deals",
            Type = MenuNodeType.App,
            IsEnabled = true,
            AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "https://gg.deals/deals/" }
        });
        MarkStoreSection(category);
        return category;
    }

    private static void MarkStoreSection(MenuNode node)
    {
        node.StoreSection = true;
        foreach (var c in node.Children)
            MarkStoreSection(c);
    }

    /// <summary>"Similar games": games like the ones on the wishlist (API League), each with its picture, year and genre; opens its page.</summary>
    public static MenuNode? BuildSimilarGames(AppSettings settings)
    {
        var wishlistNames = DealCache.WishlistIds(settings).Select(DealCache.Get).Where(d => d is not null).Select(d => d!.Title).ToList();
        var games = GameDetailsCache.AllSimilar(wishlistNames.Concat(GameInfoDisplay.LibraryNames)).Where(g => !string.IsNullOrWhiteSpace(g.Link)).Take(60).ToList();
        if (games.Count == 0)
            return null;
        string? Cover(SimilarGame g) => GameDetailsCache.CoverFile(DealCache.ArtFolder, g.Id);

        return new MenuNode
        {
            Id = GameNodeId("store:similar"),
            LoadKey = "store:similar",
            Name = "Similar games",
            IconPath = "builtin:sparkles",
            CoverArtPath = games.Select(Cover).FirstOrDefault(c => c is not null),
            Type = MenuNodeType.Category,
            IsEnabled = true,
            Children = games.Select(g => new MenuNode
            {
                Id = GameNodeId("store:similar:" + g.Id),
                Name = g.Name,
                IconPath = Cover(g) ?? "builtin:store",
                CoverArtPath = Cover(g),
                InfoText = string.Join(" · ", new[] { g.Year?.ToString(), g.Genre }.Where(x => !string.IsNullOrWhiteSpace(x))),
                StoreGame = true,
                LoadKey = GameInfoCache.KeyFor(g.Name, null),
                Type = MenuNodeType.App,
                IsEnabled = true,
                AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = g.Link }
            }).ToList()
        };
    }

    /// <summary>"Stores and deals sites": game stores, deal trackers and game-information sites, each with its own icon; they open in the chosen browser.</summary>
    public static MenuNode BuildStoreSites()
    {
        var all = new MenuNode { Id = GameNodeId("store:sites"), Name = "Stores and sites", IconPath = "builtin:globe", Type = MenuNodeType.Category, IsEnabled = true };
        foreach (var group in StoreSites.All.GroupBy(s => s.Group))
            all.Children.Add(new MenuNode
            {
                Id = GameNodeId("store:sites:" + group.Key),
                Name = group.Key,
                IconPath = StoreSites.GroupIcon(group.Key),
                Type = MenuNodeType.Category,
                IsEnabled = true,
                Children = group.Select(site => new MenuNode
                {
                    Id = GameNodeId("store:site:" + site.Url),
                    Name = site.Name,
                    IconPath = StoreSites.IconPath(site) ?? StoreSites.GroupIcon(group.Key),
                    InfoText = StoreSites.Domain(site),
                    LoadKey = "site:" + site.Url,
                    Type = MenuNodeType.App,
                    IsEnabled = true,
                    AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenBrowser, Command = site.Url }
                }).ToList()
            });
        return all;
    }

    /// <summary>The Browser category: the home page, the bookmarks and the recently visited pages; each opens in the browser chosen in Features &amp; System.</summary>
    public static MenuNode BuildBrowserCategory(AppSettings settings)
    {
        static MenuNode Page(string key, string title, string url, string icon) => new()
        {
            Id = GameNodeId("browser:" + key),
            Name = title,
            IconPath = icon,
            InfoText = BrowserAddress.DisplayHost(url),
            Type = MenuNodeType.App,
            IsEnabled = true,
            AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenBrowser, Command = url }
        };

        var category = new MenuNode { Name = "Browser", IconPath = "builtin:globe", Type = MenuNodeType.Category, IsEnabled = true };
        category.Children.Add(Page("home", "Home page", settings.BrowserHomeUrl, "builtin:home"));
        var bookmarks = settings.BrowserBookmarks.Where(b => BrowserAddress.IsWebAddress(b.Url)).ToList();
        if (bookmarks.Count > 0)
            category.Children.Add(new MenuNode
            {
                Id = GameNodeId("browser:bookmarks"), Name = "Bookmarks", IconPath = "builtin:bookmark", Type = MenuNodeType.Category, IsEnabled = true,
                Children = bookmarks.Select((b, i) => Page("bookmark:" + i + b.Url, b.Title, b.Url, "builtin:star")).ToList()
            });
        var recent = BrowserHistory.Shared.Recent(15);
        if (recent.Count > 0)
            category.Children.Add(new MenuNode
            {
                Id = GameNodeId("browser:history"), Name = "History", IconPath = "builtin:clock", Type = MenuNodeType.Category, IsEnabled = true,
                Children = recent.Select((h, i) => Page("history:" + i + h.Url, h.Title, h.Url, "builtin:globe")).ToList()
            });
        return category;
    }

    /// <summary>The menu id of a game of the library (the same every time, so a change can be found again).</summary>
    public static Guid GameNodeId(string key) => new(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes("game:" + key)));

    /// <summary>The Games category: one entry per visible game, optionally grouped into a folder per launcher.</summary>
    private static MenuNode? BuildGamesCategory(IReadOnlyList<GameLibraryEntry>? library, bool folderPerLauncher)
    {
        var games = (library ?? []).Where(g => !g.Hidden && !string.IsNullOrWhiteSpace(g.Name) && !string.IsNullOrWhiteSpace(g.Command)).ToList();
        if (games.Count == 0)
            return null;

        static Guid IdFor(string key) => GameNodeId(key);

        static MenuNode ToNode(GameLibraryEntry g) => new()
        {
            Id = IdFor(g.Id),
            Name = g.Name,
            IconPath = !string.IsNullOrWhiteSpace(g.IconPath) && File.Exists(g.IconPath) ? g.IconPath
                : !string.IsNullOrWhiteSpace(g.ArtworkPath) && File.Exists(g.ArtworkPath) ? g.ArtworkPath : "builtin:games",
            CoverArtPath = !string.IsNullOrWhiteSpace(g.ArtworkPath) && File.Exists(g.ArtworkPath) ? g.ArtworkPath : null,
            LogoPath = !string.IsNullOrWhiteSpace(g.LogoPath) && File.Exists(g.LogoPath) ? g.LogoPath : null,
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

    /// <summary>
    /// Task manager and Power are buttons in the header, but their content is the same menu folder as before: this opens it in place
    /// (Back returns to where you were), so it is navigated with keyboard and controller like any other folder.
    /// </summary>
    public void OpenHeaderCategory(string key)
    {
        var node = BuildHeaderCategory(key);
        if (node is null)
            return;
        CollapseOuterRingsAfter(0);
        OpenCategoryInRing(node, 0);
    }

    private MenuNode? BuildHeaderCategory(string key)
    {
        var entry = SystemCategoryCatalog.All.FirstOrDefault(e => e.Key == key);
        if (entry is null)
            return null;
        var node = key switch
        {
            "monitor" => TaskManagerProvider?.Invoke(),
            "power" => _powerMenuProvider?.CreatePowerCategory(),
            _ => null
        };
        if (node is not null)
            node.Id = entry.Id;
        return node;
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
