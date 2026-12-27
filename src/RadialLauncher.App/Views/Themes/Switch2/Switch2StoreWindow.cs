using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.Services.Browser;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// Switch 2 Store, like the console's: a narrow rail of icons on the left (the profile, then one icon per page - Home and each list, the
/// chosen one marked by a white bar - and Refresh at the bottom), and on the right a wide hero carousel that turns by itself every 7 seconds (LB / RB
/// chips by its dots) with two promo tiles beside it, a row with a big Refresh tile, shortcuts and two wide cards, then shelves of 200x300 poster tiles
/// with their title and price underneath. A tile still being fetched shows a shimmering placeholder. The data is the Store of the shared menu
/// (<see cref="RadialMenuViewModel.BuildStoreCategory"/>): prices, lists and covers are fetched when the Store is opened.
/// </summary>
public class Switch2StoreWindow : Window, IBrowserHost, IControllerPassThrough
{
    // the theme (light / dark) must be chosen before the fields below are built: they read its colours
    private readonly bool _themed = Switch2Tokens.Prepare();

    private const double PosterW = 200;
    private const double PosterH = 300;
    private const double PosterGap = 24;
    private const double ShelfPad = 18;
    private const double ContentX = 380;
    private const double ShelfHeight = 470;
    private const int HeroCount = 5;
    private static readonly TimeSpan HeroEvery = TimeSpan.FromSeconds(7);

    private readonly AppSettings _settings;
    private readonly Func<MenuNode> _data;
    private readonly bool _motion;

    private readonly Grid _design = new() { Width = Switch2Ui.DesignWidth, Height = Switch2Ui.DesignHeight };
    private readonly Canvas _content = new() { Width = Switch2Ui.DesignWidth, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly Border _viewport = new() { ClipToBounds = true };
    private readonly StackPanel _rail = new() { Orientation = Orientation.Vertical, Spacing = 2 };
    private readonly List<Switch2Focusable> _railItems = new();
    private readonly Switch2FocusGrid _railGrid = new();
    private readonly Switch2FocusGrid _grid = new();
    private readonly List<(Switch2Focusable Item, string Name)> _tabs = new();
    private readonly Dictionary<Switch2Focusable, MenuNode> _nodeOf = new();
    private readonly Dictionary<Control, double> _tops = new();
    private readonly Dictionary<int, (Canvas Strip, double Scroll)> _shelves = new();
    private readonly Border _browserLayer = new() { IsVisible = false };
    private readonly Border _railLabel = new() { IsVisible = false, IsHitTestVisible = false };
    private readonly TextBlock _railLabelText = Switch2Ui.Text(string.Empty, 24, FontWeight.SemiBold);
    private bool _inRail;
    private bool _busy;
    private int _tab;
    private double _scroll;

    // hero
    private readonly List<MenuNode> _hero = new();
    private int _heroIndex;
    private Image? _heroArt;
    private TextBlock? _heroTitle;
    private TextBlock? _heroLine;
    private StackPanel? _heroDots;
    private Border? _heroFrame;
    private Switch2Focusable? _heroItem;
    private DispatcherTimer? _heroTimer;
    private DispatcherTimer? _spinTimer;
    private DispatcherTimer? _redrawTimer;
    private PathIcon? _spinIcon;

    public event Action<MenuNode>? DetailRequested;
    public event Action<string>? LinkRequested;
    public event Action? RefreshRequested;

    public bool BrowserVisible => _browserLayer.IsVisible;
    public bool PassThrough => _browserLayer.IsVisible;
    public int TabIndex => _tab;
    public int HeroIndex => _heroIndex;
    public int HeroItems => _hero.Count;
    public int FocusedRow => _grid.Row;
    public int FocusedColumn => _grid.Col;
    public IReadOnlyList<string> TabNames => _tabs.Where(t => t.Name != "Refresh").Select(t => t.Name).ToList();
    public int CardCount => _nodeOf.Count;
    public int SkeletonCount { get; private set; }

    public Switch2StoreWindow(AppSettings settings, Func<MenuNode> data)
    {
        Switch2Tokens.Apply(settings);
        _settings = settings;
        _data = data;
        _motion = !settings.ReduceAnimation;

        Title = "RadialLauncher — Store";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch2).Top);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        FontFamily = new FontFamily(Switch2Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        // Switch 2: a vertical menu on the left (Featured, then each list, then Refresh), the chosen entry marked by a white bar
        var railHost = new Border { Width = 330, Background = new SolidColorBrush(Switch2Tokens.Light ? Color.FromArgb(235, 255, 255, 255) : Color.FromArgb(240, 30, 30, 38)), BoxShadow = new BoxShadows(new BoxShadow { Blur = 28, OffsetX = 4, Color = Color.FromArgb(Switch2Tokens.Light ? (byte)40 : (byte)110, 0, 0, 0) }), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Stretch, Child = _rail };
        _rail.Margin = new Thickness(0, 150, 0, 0);
        _rail.VerticalAlignment = VerticalAlignment.Top;
        _viewport.Margin = new Thickness(ContentX - ShelfPad, 50, 0, 80);
        _viewport.Child = _content;
        _railLabel.Child = _railLabelText;
        _railLabel.Padding = new Thickness(18, 8);
        _railLabel.Background = new SolidColorBrush(Switch2Tokens.Surface);
        _railLabel.CornerRadius = new CornerRadius(3);
        _railLabel.HorizontalAlignment = HorizontalAlignment.Left;
        _railLabel.VerticalAlignment = VerticalAlignment.Top;
        _railLabel.ZIndex = 5;

        var hints = new Switch2HintsBar { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 90, 30) };
        hints.Set(new Switch2HintsBar.Hint("Select", "Enter", "FaceBottom"), new Switch2HintsBar.Hint("Back", "Esc", "FaceRight"), new Switch2HintsBar.Hint("Details", "F3", "FaceLeft"), new Switch2HintsBar.Hint("Refresh", "F5 / R", "FaceTop"), new Switch2HintsBar.Hint("Pages", "Tab", "LB"));
        _design.Children.Add(_viewport);
        _design.Children.Add(railHost);
        _design.Children.Add(_railLabel);
        _design.Children.Add(hints);

        var backdrop = Switch2Ui.Shell(new Grid(), ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch2).Top, ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch2).Bottom);
        backdrop.IsHitTestVisible = false;
        _browserLayer.Bind(Border.BackgroundProperty, this.GetResourceObservable("ThemeSurfaceBrush"));
        Content = new Grid { Children = { backdrop, new Viewbox { Stretch = Stretch.Uniform, Child = _design }, _browserLayer } };

        _grid.FocusChanged += OnContentFocus;
        _railGrid.FocusChanged += OnRailFocus;
        Rebuild(0, 0, 0);

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DialogOverlay.Register(this, always: true, HandleButton);
        CardLoading.Changed += OnLoadingChanged;
        Opened += (_, _) => Activate();
        Closed += (_, _) =>
        {
            CardLoading.Changed -= OnLoadingChanged;
            _heroTimer?.Stop();
            _spinTimer?.Stop();
            _redrawTimer?.Stop();
        };
    }

    // ── data → page ──────────────────────────────────────────────────────────

    private static bool IsGame(MenuNode n) => n.Type == MenuNodeType.App && (n.StoreGame || GameInfoDisplay.IsGame(n));
    private bool Loading => CardLoading.IsLoading("store") || CardLoading.IsLoading("store:similar");

    private void OnLoadingChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (!IsVisible)
            return;
        _redrawTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _redrawTimer.Stop();
        _redrawTimer.Tick -= RedrawTick;
        _redrawTimer.Tick += RedrawTick;
        _redrawTimer.Start();
    });

    /// <summary>Draws the page again now, keeping the page and the focus.</summary>
    public void Redraw() => Rebuild(_tab, _grid.Row, _grid.Col);

    private void RedrawTick(object? sender, EventArgs e)
    {
        _redrawTimer?.Stop();
        if (IsVisible)
            Redraw();
    }

    private List<MenuNode> Lists(MenuNode store) =>
        store.Children.Where(c => c.Type == MenuNodeType.Category && c.LoadKey != "store:similar" && !string.Equals(c.Name, "Similar games", StringComparison.OrdinalIgnoreCase)).ToList();

    private static List<(string Title, List<MenuNode> Nodes)> Sections(MenuNode list)
    {
        var kids = list.Children.Where(c => c.IsEnabled).ToList();
        if (kids.Count > 0 && kids.All(c => c.Type == MenuNodeType.Category))
            return kids.Where(c => c.Children.Count > 0).Select(c => (c.Name, c.Children.Where(x => x.IsEnabled).ToList())).ToList();
        return new List<(string, List<MenuNode>)> { (list.Name, kids) };
    }

    private static string IconOf(MenuNode list) => list.IconPath is { Length: > 0 } p && p.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) ? p : "builtin:folder";

    private void Rebuild(int tab, int focusRow, int focusCol)
    {
        var store = _data();
        var lists = Lists(store);
        _tab = Math.Clamp(tab, 0, lists.Count);
        _grid.Clear();
        _railGrid.Clear();
        _railItems.Clear();
        _tabs.Clear();
        _nodeOf.Clear();
        _tops.Clear();
        _shelves.Clear();
        _content.Children.Clear();
        _rail.Children.Clear();
        SkeletonCount = 0;

        BuildRail(lists);

        double y;
        if (_tab == 0)
        {
            _hero.Clear();
            foreach (var l in lists)
                foreach (var g in l.Children.Where(IsGame).Take(2))
                    if (CoverArt.Has(g) && _hero.All(h => h.Id != g.Id))
                        _hero.Add(g);
            var all = _hero.ToList();
            _hero.Clear();
            _hero.AddRange(all.Take(HeroCount));
            if (_hero.Count == 0)
                _hero.AddRange(lists.SelectMany(l => l.Children.Where(IsGame)).Take(1));
            _heroIndex = Math.Clamp(_heroIndex, 0, Math.Max(0, _hero.Count - 1));
            var rest = lists.SelectMany(l => l.Children.Where(IsGame)).Where(g => _hero.All(h => h.Id != g.Id)).ToList();
            y = BuildTop(lists, rest);
            foreach (var list in lists)
                foreach (var (title, nodes) in Sections(list))
                    y = BuildShelf(title, nodes, y);
            if (lists.Count == 0)
                y = BuildEmpty(y);
        }
        else
        {
            _hero.Clear();
            _heroTimer?.Stop();
            y = BuildGrid(lists[_tab - 1], 70);
        }

        _content.Height = y + 60;
        var row = Math.Clamp(focusRow, 0, Math.Max(0, _grid.Rows.Count - 1));
        _grid.Start(row, focusCol);
        _railGrid.Start(Math.Min(_tab, _railItems.Count - 1));
        UpdateSpin();
        UpdateScroll();
        RailLook();
    }

    // ── rail ─────────────────────────────────────────────────────────────────

    private Switch2Focusable RailButton(string icon, string name, Action activate, bool selected)
    {
        var label = name == "Refresh"
            ? (Control)new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = 30, Height = 30, Foreground = new SolidColorBrush(Switch2Tokens.TextPrimary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            : Switch2Ui.Text(name, 30, selected ? FontWeight.SemiBold : FontWeight.Normal);
        var underline = new Border { Width = 6, Height = 40, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Switch2Tokens.Light ? Switch2Tokens.Accent : Switch2Tokens.Cyan), Opacity = selected ? 1 : 0, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
        var button = Switch2Ui.Smooth(new Border
        {
            Height = 76,
            Padding = new Thickness(0, 0, 20, 0),
            Background = Brushes.Transparent,
            BorderBrush = new SolidColorBrush(Switch2Tokens.Cyan),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 34, Children = { underline, label } }
        }, _motion);
        label.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(button, name);
        _rail.Children.Add(button);
        var item = new Switch2Focusable { Visual = button, Activate = activate, FocusScale = 1.0 };
        button.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(button).Properties.IsLeftButtonPressed)
                return;
            _inRail = true;
            _railGrid.FocusTo(item);
            activate();
        };
        _railItems.Add(item);
        _tabs.Add((item, name));
        button.Tag = underline;
        return item;
    }

    private void BuildRail(List<MenuNode> lists)
    {
        var name = HeaderActions.UserName?.Invoke() is { Length: > 0 } n ? n : "Player";
        var avatar = Switch2Ui.Avatar(HeaderActions.Avatar?.Invoke(), name, 56);
        avatar.Margin = new Thickness(0, 0, 24, 0);
        _rail.Children.Add(avatar);

        RailButton("builtin:store", "Featured", () => SelectTab(0), _tab == 0);
        for (var i = 0; i < lists.Count; i++)
        {
            var index = i + 1;
            RailButton(IconOf(lists[i]), lists[i].Name, () => SelectTab(index), _tab == index);
        }

        var refresh = RailButton("builtin:refresh", "Refresh", () => RefreshRequested?.Invoke(), false);
        _spinIcon = ((refresh.Visual.Child as StackPanel)?.Children[1] as PathIcon);
        foreach (var item in _railItems)
            _railGrid.AddRow(new[] { item });
    }

    private void RailLook()
    {
        for (var i = 0; i < _tabs.Count; i++)
        {
            var (item, name) = _tabs[i];
            var focused = _inRail && ReferenceEquals(item, _railGrid.Current);
            item.Visual.BorderThickness = new Thickness(focused ? Switch2Tokens.FocusOutline : 0);
            item.Visual.Background = Brushes.Transparent;
            item.Visual.BoxShadow = default;
            if (item.Visual.Tag is Border bar)
                bar.Opacity = i == _tab && name != "Refresh" ? 1 : 0;
        }

        _railLabel.IsVisible = false;
    }

    private void SelectTab(int index)
    {
        if (index == _tab)
            return;
        _scroll = 0;
        Rebuild(index, 0, 0);
    }

    // ── hero, promo tiles, shortcuts ─────────────────────────────────────────

    private Border Wide(MenuNode node, double w, double h, bool centerTitle)
    {
        var face = new Grid { IsHitTestVisible = false };
        var cover = CoverArt.Has(node) && CoverArt.Load(node.CoverArtPath, 900) is { } bmp ? CoverArt.Sharp(new Image { Source = bmp, Stretch = Stretch.UniformToFill }) : null;
        face.Children.Add((Control?)cover ?? new PathIcon { Data = BuiltInIcons.GetGeometry("builtin:store"), Width = 80, Height = 80, Foreground = Brushes.White, Opacity = 0.7, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        face.Children.Add(new Border { VerticalAlignment = VerticalAlignment.Bottom, Height = h * 0.55, Background = new LinearGradientBrush { StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(220, 0, 0, 0), 1) } } });
        var title = Switch2Ui.Text(node.Name, 26, FontWeight.Bold, Colors.White);
        title.TextWrapping = TextWrapping.Wrap;
        title.MaxLines = 2;
        title.TextAlignment = centerTitle ? TextAlignment.Center : TextAlignment.Left;
        title.VerticalAlignment = VerticalAlignment.Bottom;
        title.Margin = new Thickness(18, 0, 18, 16);
        face.Children.Add(title);
        if (node.PriceBadge is { Length: > 0 } price)
            face.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#F57C00")), CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12), Child = new TextBlock { Text = price, FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White } });
        if (CardLoading.IsLoading(node) || (Loading && cover is null))
        {
            face.Children.Add(Switch2Shimmer.Create(0, _motion));
            SkeletonCount++;
        }

        var tile = Switch2Ui.Smooth(new Border { Width = w, Height = h, ClipToBounds = true, CornerRadius = new CornerRadius(Switch2Tokens.TileRadius), Background = new SolidColorBrush(Switch2Tokens.Surface), Cursor = new Cursor(StandardCursorType.Hand), Child = face }, _motion);
        AutomationProperties.SetName(tile, node.Name);
        return tile;
    }

    private Switch2Focusable CardItem(MenuNode node, Border tile, double focusScale = 1.03)
    {
        var item = new Switch2Focusable { Visual = tile, Activate = () => Open(node), FocusScale = focusScale };
        tile.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
                return;
            _inRail = false;
            _grid.FocusTo(item);
            Open(node);
        };
        _nodeOf[item] = node;
        return item;
    }

    private void Place(Control c, double x, double y)
    {
        Canvas.SetLeft(c, x);
        Canvas.SetTop(c, y);
        _content.Children.Add(c);
        _tops[c] = y;
    }

    private double BuildTop(List<MenuNode> lists, List<MenuNode> rest)
    {
        // row A: the hero carousel and two promo tiles
        const double heroW = 1070, heroH = 600, promoW = 500, promoH = 292;
        var art = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, IsHitTestVisible = false });
        var shade = new Border { IsHitTestVisible = false, Background = new LinearGradientBrush { StartPoint = new RelativePoint(0.5, 0.4, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(230, 0, 0, 0), 1) } } };
        var title = Switch2Ui.Text(string.Empty, 52, FontWeight.Normal, Colors.White);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var line = Switch2Ui.Text(string.Empty, 26, FontWeight.Bold, Colors.White);
        line.HorizontalAlignment = HorizontalAlignment.Center;
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center, Children = { Switch2Controller.Button("LB", 34), dots, Switch2Controller.Button("RB", 34) } };
        chips.Children[0].IsVisible = chips.Children[2].IsVisible = InputPrompts.ControllerInUse;      // the shoulder buttons are shown only while a controller is in use
        void ChipsFollowDevice(InputDeviceKind _) => Dispatcher.UIThread.Post(() => chips.Children[0].IsVisible = chips.Children[2].IsVisible = InputPrompts.ControllerInUse);
        InputDeviceTracker.DeviceChanged += ChipsFollowDevice;
        Closed += (_, _) => InputDeviceTracker.DeviceChanged -= ChipsFollowDevice;
        var text = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(30, 0, 30, 26), Children = { title, line, chips } };
        var hero = Switch2Ui.Smooth(new Border { Width = heroW, Height = heroH, ClipToBounds = true, CornerRadius = new CornerRadius(Switch2Tokens.TileRadius), Background = new SolidColorBrush(Switch2Tokens.Surface), Cursor = new Cursor(StandardCursorType.Hand), Child = new Grid { Children = { art, shade, text } } }, _motion);
        AutomationProperties.SetName(hero, "Featured");
        _heroFrame = hero;
        _heroArt = art;
        _heroTitle = title;
        _heroLine = line;
        _heroDots = dots;
        Place(hero, ShelfPad, 50);
        var heroItem = new Switch2Focusable { Visual = hero, Activate = () => { if (_hero.Count > 0) Open(_hero[_heroIndex]); }, FocusScale = 1.01 };
        hero.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(hero).Properties.IsLeftButtonPressed)
                return;
            _inRail = false;
            _grid.FocusTo(heroItem);
            heroItem.Activate();
        };
        _heroItem = heroItem;
        var rowA = new List<Switch2Focusable> { heroItem };
        var promos = rest.Take(2).ToList();
        for (var i = 0; i < 2; i++)
        {
            var node = i < promos.Count ? promos[i] : new MenuNode { Name = i == 0 ? "Deals" : "Browse", Type = MenuNodeType.App };
            var tile = Wide(node, promoW, promoH, centerTitle: true);
            Place(tile, ShelfPad + heroW + 20, 50 + i * (promoH + 16));
            rowA.Add(i < promos.Count ? CardItem(node, tile) : new Switch2Focusable { Visual = tile, Activate = () => { }, FocusScale = 1.03 });
        }

        _grid.AddRow(rowA);
        ShowHero(animate: false);
        RestartHeroTimer();

        // row B: Refresh, two shortcuts and two wide cards
        const double rowY = 690;
        var rowB = new List<Switch2Focusable>();
        var spin = new PathIcon { Data = BuiltInIcons.GetGeometry("builtin:refresh"), Width = 64, Height = 64, Foreground = new SolidColorBrush(Switch2Tokens.TextPrimary), HorizontalAlignment = HorizontalAlignment.Center };
        _spinIcon = spin;
        var refreshTile = Switch2Ui.Smooth(new Border
        {
            Width = 250,
            Height = 250,
            CornerRadius = new CornerRadius(Switch2Tokens.TileRadius),
            Background = new SolidColorBrush(Switch2Tokens.Surface), BoxShadow = new BoxShadows(new BoxShadow { Blur = 16, OffsetY = 4, Color = Color.FromArgb(46, 0, 0, 0) }),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 14, Children = { spin, new TextBlock { Text = "REFRESH", FontSize = 26, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Switch2Tokens.TextPrimary), HorizontalAlignment = HorizontalAlignment.Center } } }
        }, _motion);
        AutomationProperties.SetName(refreshTile, "Refresh the Store");
        Place(refreshTile, ShelfPad, rowY);
        var refreshItem = new Switch2Focusable { Visual = refreshTile, Activate = () => RefreshRequested?.Invoke(), FocusScale = 1.03 };
        refreshTile.PointerPressed += (_, e) => { if (e.GetCurrentPoint(refreshTile).Properties.IsLeftButtonPressed) { _inRail = false; _grid.FocusTo(refreshItem); RefreshRequested?.Invoke(); } };
        rowB.Add(refreshItem);

        var shortcuts = new[] { (Name: "WISHLIST", Match: "wishlist", Icon: "builtin:heart"), (Name: "DEALS", Match: "deals", Icon: "builtin:award") };
        for (var i = 0; i < 2; i++)
        {
            var (name, match, icon) = shortcuts[i];
            var targetIndex = lists.FindIndex(l => l.Name.Contains(match, StringComparison.OrdinalIgnoreCase)) + 1;
            var line2 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0), Children = { new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = 34, Height = 34, Foreground = new SolidColorBrush(Switch2Tokens.TextPrimary) }, Switch2Ui.Text(name, 24, FontWeight.SemiBold, Switch2Tokens.TextSecondary) } };
            var tile = Switch2Ui.Smooth(new Border { Width = 250, Height = 117, CornerRadius = new CornerRadius(Switch2Tokens.TileRadius), Background = new SolidColorBrush(Switch2Tokens.Surface), BoxShadow = new BoxShadows(new BoxShadow { Blur = 16, OffsetY = 4, Color = Color.FromArgb(46, 0, 0, 0) }), Cursor = new Cursor(StandardCursorType.Hand), Opacity = targetIndex > 0 ? 1 : 0.5, Child = line2 }, _motion);
            AutomationProperties.SetName(tile, name);
            Place(tile, ShelfPad + 270, rowY + i * 133);
            var item = new Switch2Focusable { Visual = tile, Activate = () => { if (targetIndex > 0) SelectTab(targetIndex); }, FocusScale = 1.03 };
            tile.PointerPressed += (_, e) => { if (e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) { _inRail = false; _grid.FocusTo(item); item.Activate(); } };
            rowB.Add(item);
        }

        var wides = rest.Skip(2).Take(2).ToList();
        for (var i = 0; i < wides.Count; i++)
        {
            var tile = Wide(wides[i], 520, 250, centerTitle: false);
            Place(tile, ShelfPad + 540 + i * 540, rowY);
            rowB.Add(CardItem(wides[i], tile));
        }

        _grid.AddRow(rowB);
        return rowY + 250 + 60;
    }

    private void ShowHero(bool animate)
    {
        if (_heroArt is null || _heroTitle is null || _heroLine is null || _heroDots is null)
            return;
        if (_hero.Count == 0)
        {
            _heroTitle.Text = Loading ? string.Empty : "Store";
            _heroLine.Text = Loading ? string.Empty : "Prices and deals from gg.deals";
            _heroDots.Children.Clear();
            if (Loading && _heroFrame?.Child is Grid g && !g.Children.OfType<Border>().Any(b => b.Tag as string == "skeleton"))
            {
                var sk = Switch2Shimmer.Create(0, _motion);
                sk.Tag = "skeleton";
                g.Children.Add(sk);
                SkeletonCount++;
            }

            return;
        }

        var node = _hero[_heroIndex];
        _heroTitle.Text = node.Name;
        var bits = new List<string>();
        if (node.PriceBadge is { Length: > 0 } price) bits.Add(price);
        if (node.DiscountBadge is { Length: > 0 } disc) bits.Add(disc);
        if (node.HistoricalLow) bits.Add("Lowest price ever");
        _heroLine.Text = string.Join("  ·  ", bits);
        if (CoverArt.Load(node.CoverArtPath, 1920) is { } bmp)
            _heroArt.Source = bmp;
        _heroDots.Children.Clear();
        for (var i = 0; i < _hero.Count; i++)
            _heroDots.Children.Add(new Border { Width = i == _heroIndex ? 14 : 10, Height = i == _heroIndex ? 14 : 10, CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(i == _heroIndex ? Colors.White : Color.FromArgb(120, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center });
        _ = animate;
    }

    public void StepHero(int delta)
    {
        if (_hero.Count < 2)
            return;
        _heroIndex = (_heroIndex + delta + _hero.Count) % _hero.Count;
        ShowHero(animate: true);
        RestartHeroTimer();
    }

    private void RestartHeroTimer()
    {
        _heroTimer ??= new DispatcherTimer { Interval = HeroEvery };
        _heroTimer.Stop();
        _heroTimer.Tick -= HeroTick;
        _heroTimer.Tick += HeroTick;
        if (_hero.Count > 1)
            _heroTimer.Start();
    }

    private void HeroTick(object? sender, EventArgs e)
    {
        if (IsVisible && _hero.Count > 1)
            StepHero(1);
    }

    /// <summary>Turns the hero as the 7-second timer would (tests do not wait).</summary>
    public void AdvanceHeroNow() => StepHero(1);

    // ── shelves, grid ────────────────────────────────────────────────────────

    /// <summary>A poster tile (200x300) with its title and price underneath.</summary>
    private Border Poster(MenuNode node)
    {
        var cover = CoverArt.Has(node) && CoverArt.Load(node.CoverArtPath, 480) is { } bmp ? CoverArt.Sharp(new Image { Source = bmp, Stretch = Stretch.UniformToFill, IsHitTestVisible = false }) : null;
        var face = new Grid { IsHitTestVisible = false };
        if (cover is not null)
            face.Children.Add(cover);
        else
        {
            var path = node.IconPath is { Length: > 0 } ip && !ip.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) && File.Exists(ip) ? ip : null;
            Control icon = path is not null && CoverArt.Load(path, 256) is { } iconBmp
                ? CoverArt.Sharp(new Image { Source = iconBmp, Width = 110, Height = 110, Stretch = Stretch.Uniform })
                : new PathIcon { Data = BuiltInIcons.GetGeometry(string.IsNullOrWhiteSpace(node.IconPath) || !node.IconPath.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) ? "builtin:store" : node.IconPath), Width = 80, Height = 80, Foreground = Brushes.White };
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            face.Children.Add(icon);
        }

        if (CardLoading.IsLoading(node) || (Loading && cover is null))
        {
            face.Children.Add(Switch2Shimmer.Create(0, _motion));
            SkeletonCount++;
        }

        // the eShop card: the cover fills a rounded tile, a dark fade along its bottom carries the name, the price and an orange "-75%" chip
        face.Children.Add(new Border { VerticalAlignment = VerticalAlignment.Bottom, Height = PosterH * 0.42, IsHitTestVisible = false, Background = new LinearGradientBrush { StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(225, 0, 0, 0), 1) } } });
        var name = Switch2Ui.Text(node.Name, 22, FontWeight.SemiBold, Colors.White);
        name.TextWrapping = TextWrapping.NoWrap;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        if (node.DiscountBadge is { Length: > 0 } disc)
            line.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#F57C00")), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 2), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = disc, FontSize = 20, FontWeight = FontWeight.Bold, Foreground = Brushes.White } });
        if (!string.IsNullOrEmpty(node.PriceBadge))
            line.Children.Add(Switch2Ui.Text(node.PriceBadge, 24, FontWeight.SemiBold, Colors.White));
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(16, 0, 12, 14), Spacing = 2, IsHitTestVisible = false, Children = { name, line } };
        face.Children.Add(texts);
        var tile = Switch2Ui.Smooth(new Border
        {
            Width = PosterW,
            Height = PosterH,
            ClipToBounds = true,
            Background = new SolidColorBrush(Switch2Tokens.Light ? Color.Parse("#D9DCE2") : Switch2Tokens.Surface),
            CornerRadius = new CornerRadius(Switch2Tokens.CardRadius),
            BoxShadow = new BoxShadows(new BoxShadow { Blur = 16, OffsetY = 4, Color = Color.FromArgb(46, 0, 0, 0) }),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = face
        }, _motion);
        AutomationProperties.SetName(tile, node.Name + (node.PriceBadge is { Length: > 0 } p ? ", " + p : string.Empty));
        tile.Tag = tile;
        return tile;
    }

    private Switch2Focusable PosterItem(MenuNode node, Border tile)
    {
        var item = new Switch2Focusable { Visual = tile, Activate = () => Open(node), FocusScale = Switch2Tokens.FocusScale };
        tile.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
                return;
            _inRail = false;
            _grid.FocusTo(item);
            Open(node);
        };
        _nodeOf[item] = node;
        return item;
    }

    private double BuildShelf(string title, List<MenuNode> nodes, double y)
    {
        var heading = Switch2Ui.Text(title, 34, FontWeight.SemiBold);
        Place(heading, ShelfPad + 2, y);
        var shelf = new Canvas { Width = nodes.Count * (PosterW + PosterGap) + 2 * ShelfPad, Height = ShelfHeight };
        var strip = new Border { Width = Switch2Ui.DesignWidth - ContentX + ShelfPad, Height = ShelfHeight, ClipToBounds = true, Child = shelf };
        Place(strip, 0, y + 54);
        var items = new List<Switch2Focusable>();
        var x = ShelfPad;
        foreach (var node in nodes.Take(80))
        {
            var tile = Poster(node);
            Canvas.SetLeft(tile, x);
            Canvas.SetTop(tile, 16);
            shelf.Children.Add(tile);
            items.Add(PosterItem(node, tile));
            x += PosterW + PosterGap;
        }

        if (items.Count > 0)
        {
            _shelves[_grid.Rows.Count] = (shelf, 0);
            _tops[strip] = y + 54;
            foreach (var it in items)
                _tops[it.Visual] = y + 54 + 16;
            _grid.AddRow(items);
        }

        return y + ShelfHeight + 90;
    }

    private double BuildGrid(MenuNode list, double y)
    {
        const int columns = 7;
        var heading = Switch2Ui.Text(list.Name, 44, FontWeight.Normal);
        Place(heading, ShelfPad + 2, y - 10);
        y += 70;
        var sections = Sections(list);
        foreach (var (title, nodes) in sections)
        {
            if (sections.Count > 1 || title != list.Name)
            {
                var sub = Switch2Ui.Text(title, 30, FontWeight.SemiBold, Switch2Tokens.TextSecondary);
                Place(sub, ShelfPad + 2, y);
                y += 54;
            }

            for (var start = 0; start < nodes.Count; start += columns)
            {
                var items = new List<Switch2Focusable>();
                var x = ShelfPad;
                foreach (var node in nodes.Skip(start).Take(columns))
                {
                    var tile = Poster(node);
                    Place(tile, x, y);
                    items.Add(PosterItem(node, tile));
                    x += PosterW + PosterGap;
                }

                _grid.AddRow(items);
                y += PosterH + 120;
            }
        }

        return y;
    }

    private double BuildEmpty(double y)
    {
        if (Loading)
        {
            for (var shelf = 0; shelf < 2; shelf++)
            {
                var head = Switch2Shimmer.Create(6, _motion);
                head.Width = 260;
                head.Height = 32;
                Place(head, ShelfPad, y + 4);
                SkeletonCount++;
                var x = ShelfPad;
                for (var i = 0; i < 7; i++)
                {
                    var sk = new Border { Width = PosterW, Height = PosterH, ClipToBounds = true, CornerRadius = new CornerRadius(Switch2Tokens.TileRadius), Background = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)), Child = Switch2Shimmer.Create(0, _motion) };
                    SkeletonCount++;
                    Place(sk, x, y + 70);
                    x += PosterW + PosterGap;
                }

                y += ShelfHeight + 90;
            }

            return y;
        }

        var message = Switch2Ui.Text("Nothing to show yet. Add games to your wishlist or enter your gg.deals key in Settings, then press Refresh.", 28, color: Switch2Tokens.TextSecondary);
        message.TextWrapping = TextWrapping.Wrap;
        message.Width = 1100;
        Place(message, ShelfPad, y + 20);
        return y + 140;
    }

    // ── focus, scroll, spin ──────────────────────────────────────────────────

    private void OnRailFocus(Switch2Focusable? current)
    {
        RailLook();
        if (_inRail && current is not null)
            for (var i = 0; i < _tabs.Count; i++)
                if (ReferenceEquals(_tabs[i].Item, current) && _tabs[i].Name != "Refresh" && i != _tab)
                {
                    SelectTab(i);                                       // moving along the rail shows that page at once
                    return;
                }
    }

    private void OnContentFocus(Switch2Focusable? current)
    {
        ScrollShelf();
        UpdateScroll();
        if (!_inRail)
            RailLook();
    }

    private void ScrollShelf()
    {
        if (!_shelves.TryGetValue(_grid.Row, out var entry))
            return;
        var left = ShelfPad + _grid.Col * (PosterW + PosterGap);
        var view = Switch2Ui.DesignWidth - ContentX + ShelfPad;
        var scroll = entry.Scroll;
        if (left - 8 < scroll + ShelfPad)
            scroll = Math.Max(0, left - ShelfPad - 8);
        else if (left + PosterW + ShelfPad > scroll + view)
            scroll = left + PosterW + ShelfPad - view + 40;
        if (Math.Abs(scroll - entry.Scroll) < 0.5 && entry.Strip.RenderTransform is not null)
            return;
        _shelves[_grid.Row] = (entry.Strip, scroll);
        if (_motion && entry.Strip.Transitions is null)
            entry.Strip.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = Switch2Tokens.Move } };
        entry.Strip.RenderTransform = Switch2Ui.Translate(-scroll, 0);
    }

    /// <summary>Rows snap into view one at a time: the first two rows (hero, shortcuts) stay put, later ones come up under them.</summary>
    private void UpdateScroll()
    {
        double target = 0;
        if (!_inRail && _grid.Current is { } cur && _tops.TryGetValue(cur.Visual, out var top))
        {
            var snap = _tab == 0 ? 690 : 70;
            if (top > snap + 20)
                target = -(top - snap);
        }

        if (Math.Abs(target - _scroll) < 0.5 && _content.RenderTransform is not null)
            return;
        _scroll = target;
        if (_motion && _content.Transitions is null)
            _content.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = Switch2Tokens.Row, Easing = new Avalonia.Animation.Easings.CubicEaseOut() } };
        _content.RenderTransform = Switch2Ui.Translate(0, target);
    }

    private void UpdateSpin()
    {
        if (_spinIcon is null)
            return;
        _spinTimer?.Stop();
        _spinTimer = Switch2Animation.Spin(_spinIcon, _motion, () => Loading);     // turns while the Store loads, rests when it is done
    }

    // ── actions, input ───────────────────────────────────────────────────────

    private void Open(MenuNode node)
    {
        if (IsGame(node))
            DetailRequested?.Invoke(node);
        else if (node.Type == MenuNodeType.App && node.AppDetails is { Command.Length: > 0 } d)
            LinkRequested?.Invoke(d.Command);                     // a site: opens in the chosen browser
    }

    /// <summary>The game under the focus (a tile, or the hero), or null.</summary>
    public MenuNode? FocusedGame
    {
        get
        {
            if (_inRail || _grid.Current is not { } cur)
                return null;
            if (ReferenceEquals(cur, _heroItem) && _hero.Count > 0)
                return _hero[_heroIndex];
            return _nodeOf.TryGetValue(cur, out var n) ? n : null;
        }
    }

    private void StepTab(int delta)
    {
        var count = _tabs.Count(t => t.Name != "Refresh");
        var next = Math.Clamp(_tab + delta, 0, count - 1);
        if (next == _tab)
            return;
        _scroll = 0;
        Rebuild(next, 0, 0);
    }

    private void Move(int dx, int dy)
    {
        if (_inRail)
        {
            if (dx > 0)
            {
                _inRail = false;
                RailLook();
                _grid.Start(0, 0);
                return;
            }

            if (dy != 0)
                _railGrid.Move(0, dy);
            return;
        }

        if (dx < 0 && _grid.Col == 0)
        {
            _inRail = true;
            _railGrid.Start(Math.Min(_tab, _railItems.Count - 1));
            RailLook();
            return;
        }

        _grid.Move(dx, dy);
    }

    private void ActivateFocused()
    {
        if (_inRail)
            _railGrid.Activate();
        else
            _grid.Activate();
    }

    public void ShowBrowser(BrowserView view)
    {
        _browserLayer.Child = view;
        _browserLayer.IsVisible = true;
    }

    public void HideBrowser()
    {
        _browserLayer.IsVisible = false;
        _browserLayer.Child = null;
        Focus();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_browserLayer.IsVisible)
            return;
        var handled = true;
        switch (e.Key)
        {
            case Key.Left: Move(-1, 0); break;
            case Key.Right: Move(1, 0); break;
            case Key.Up: Move(0, -1); break;
            case Key.Down: Move(0, 1); break;
            case Key.Enter or Key.Space: ActivateFocused(); break;
            case Key.F5 or Key.R: RefreshRequested?.Invoke(); break;
            case Key.Tab: StepTab(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1); break;
            case Key.F3 or Key.Apps when FocusedGame is { } g: DetailRequested?.Invoke(g); break;
            case Key.PageUp: StepTab(-1); break;
            case Key.PageDown: StepTab(1); break;
            case Key.Escape or Key.Back: Close(); break;
            default: handled = false; break;
        }

        e.Handled = handled;
    }

    private bool HandleButton(string key)
    {
        switch (key)
        {
            case "DpadLeft": Move(-1, 0); return true;
            case "DpadRight": Move(1, 0); return true;
            case "DpadUp": Move(0, -1); return true;
            case "DpadDown": Move(0, 1); return true;
            case "LB": if (!_inRail && ReferenceEquals(_grid.Current, _heroItem)) StepHero(-1); else StepTab(-1); return true;
            case "RB": if (!_inRail && ReferenceEquals(_grid.Current, _heroItem)) StepHero(1); else StepTab(1); return true;
            case "FaceBottom": ActivateFocused(); return true;
            case "FaceLeft": if (FocusedGame is { } g) DetailRequested?.Invoke(g); return true;
            case "FaceTop": RefreshRequested?.Invoke(); return true;
            case "FaceRight" or "Back" or "Start": Close(); return true;
        }

        return false;
    }
}
