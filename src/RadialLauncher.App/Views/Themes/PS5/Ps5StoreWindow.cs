using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.PS5;

/// <summary>
/// PlayStation 5 Store: tabs along the top (Home and one per list - wishlist, most popular, best deals ...), a Refresh button, a hero banner that
/// changes by itself every 6 seconds (progress dots, the art drifts ±12 px with the focus), and shelves of 2:3 covers (220x330) with price and
/// discount. A card that is still being loaded shows a shimmering skeleton, so the page is never empty and never jumps. The data is the Store
/// of the shared menu (<see cref="RadialMenuViewModel.BuildStoreCategory"/>): prices, lists and covers are fetched when the Store is opened,
/// and the page redraws as they arrive.
/// </summary>
public class Ps5StoreWindow : Window, RadialLauncher.App.Services.Browser.IBrowserHost, IControllerPassThrough
{
    private static double CardW => Ps5Tokens.CardWidth;
    private static double CardH => Ps5Tokens.CardHeight;
    private const double CardGap = 28;
    private static double ShelfHeight => Ps5Tokens.CardHeight + 90;       // title + cards + space
    private const double ViewportTop = 150;
    private const int HeroCount = 5;
    private static TimeSpan HeroEvery => TimeSpan.FromSeconds(Ps5Tokens.Current.HeroSeconds);

    private readonly AppSettings _settings;
    private readonly Func<MenuNode> _data;
    private readonly bool _motion;

    private readonly Grid _design = new();
    private readonly StackPanel _tabsPanel = new() { Orientation = Orientation.Horizontal, Spacing = 46, VerticalAlignment = VerticalAlignment.Center };
    private readonly Canvas _content = new() { VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, Width = Ps5Ui.DesignWidth };
    private readonly Border _viewport = new() { ClipToBounds = true };
    private readonly Ps5FocusGrid _grid = new();
    private readonly List<(Ps5Focusable Item, MenuNode Category)> _tabs = new();
    private readonly Dictionary<Ps5Focusable, MenuNode> _nodeOf = new();
    private Ps5Focusable? _refresh;
    private Border? _refreshCircle;
    private PathIcon? _refreshIcon;
    private readonly Dictionary<Control, double> _tops = new();
    private readonly Dictionary<int, (Canvas Shelf, double Scroll)> _shelves = new();
    private int _tab;
    private double _scroll;
    private string _statusKey = string.Empty;

    // hero
    private readonly List<MenuNode> _hero = new();
    private int _heroIndex;
    private Border? _heroFrame;
    private Image? _heroArt;
    private TextBlock? _heroTitle;
    private TextBlock? _heroLine;
    private StackPanel? _heroDots;
    private DispatcherTimer? _heroTimer;
    private DispatcherTimer? _spinTimer;
    private DispatcherTimer? _redrawTimer;

    public event Action<MenuNode>? DetailRequested;
    public event Action<string>? LinkRequested;
    public event Action? RefreshRequested;

    public int TabIndex => _tab;
    public int HeroIndex => _heroIndex;
    public int HeroItems => _hero.Count;
    public int FocusedRow => _grid.Row;
    public int FocusedColumn => _grid.Col;
    public IReadOnlyList<string> TabNames => _tabs.Select(t => t.Category.Name).ToList();
    public int CardCount => _nodeOf.Count;
    public int SkeletonCount { get; private set; }

    public Ps5StoreWindow(AppSettings settings, Func<MenuNode> data, ThemeTokens? tokens = null)
    {
        Ps5Tokens.Use(tokens ?? ThemeTokens.PlayStation5);
        _settings = settings;
        _data = data;
        _motion = !settings.ReduceAnimation;
        var palette = ProfilePalette.For(settings, Ps5Tokens.Style);

        Title = "RadialLauncher — Store";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(palette.Bottom);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        FontFamily = new FontFamily(Ps5Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        var tabsHost = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(96, 44, 96, 0), VerticalAlignment = VerticalAlignment.Top, Height = 72 };
        tabsHost.Children.Add(_tabsPanel);
        _viewport.Margin = new Thickness(0, ViewportTop, 0, 90);
        _viewport.Child = _content;
        _viewport.VerticalAlignment = VerticalAlignment.Stretch;

        var hints = new Ps5HintsBar { Ink = Brushes.White, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 30) };
        hints.Set(new Ps5HintsBar.Hint("Move", "Arrows", "Dpad"), new Ps5HintsBar.Hint("Details", "Enter", "FaceBottom"), new Ps5HintsBar.Hint("Refresh", "F5 / R", "FaceTop"), new Ps5HintsBar.Hint("Tabs", "Tab", "LB"), new Ps5HintsBar.Hint("Back", "Esc", "FaceRight"));
        _design.Children.Add(_viewport);
        _design.Children.Add(tabsHost);
        _design.Children.Add(hints);
        _headerHost = tabsHost;
        Content = new Grid { Children = { Ps5Ui.Shell(_design, palette.Top, palette.Bottom), _browserLayer } };

        _grid.FocusChanged += OnFocusChanged;
        Rebuild(0, 1, 0);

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

    private readonly Grid _headerHost;

    // ── data → page ──────────────────────────────────────────────────────────

    private static bool IsGame(MenuNode n) => n.Type == MenuNodeType.App && (n.StoreGame || GameInfoDisplay.IsGame(n));

    private bool Loading => CardLoading.IsLoading("store") || CardLoading.IsLoading("store:similar");

    private void OnLoadingChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (!IsVisible)
            return;
        // data arrives in bursts: redraw at most a few times a second, keeping the focus where it is
        _redrawTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _redrawTimer.Stop();
        _redrawTimer.Tick -= RedrawTick;
        _redrawTimer.Tick += RedrawTick;
        _redrawTimer.Start();
    });

    /// <summary>Draws the page again now, keeping the tab and the focus (what the loading changes do after a short pause).</summary>
    public void Redraw() => Rebuild(_tab, _grid.Row, _grid.Col);

    private void RedrawTick(object? sender, EventArgs e)
    {
        _redrawTimer?.Stop();
        if (IsVisible)
            Rebuild(_tab, _grid.Row, _grid.Col);
    }

    /// <summary>Draws the whole page again for the current data (tabs, hero, shelves) and puts the focus back.</summary>
    private void Rebuild(int tab, int focusRow, int focusCol)
    {
        var store = _data();
        // the Store page has no "Similar games" tab or shelf
        var lists = store.Children.Where(c => c.Type == MenuNodeType.Category && c.LoadKey != "store:similar" && !string.Equals(c.Name, "Similar games", StringComparison.OrdinalIgnoreCase)).ToList();
        _tab = Math.Clamp(tab, 0, lists.Count);          // 0 = Home, then one per list
        _grid.Clear();
        _tabs.Clear();
        _nodeOf.Clear();
        _tops.Clear();
        _shelves.Clear();
        _tabsPanel.Children.Clear();
        _content.Children.Clear();
        SkeletonCount = 0;

        // tabs (row 0): Home, the lists, then the Refresh button
        var home = new MenuNode { Name = "Home", Type = MenuNodeType.Category };
        var tabItems = new List<Ps5Focusable>();
        var all = new List<MenuNode> { home };
        all.AddRange(lists);
        for (var i = 0; i < all.Count; i++)
        {
            var item = MakeTab(all[i].Name, i);
            tabItems.Add(item);
            _tabs.Add((item, all[i]));
            _tabsPanel.Children.Add(item.Visual);
        }

        _refreshIcon = new PathIcon { Data = BuiltInIcons.GetGeometry("builtin:refresh"), Width = 30, Height = 30, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
        _refreshCircle = Ps5Ui.Smooth(new Border
        {
            Height = 60,
            Padding = new Thickness(22, 0),
            CornerRadius = new CornerRadius(30),
            Background = new SolidColorBrush(Ps5Tokens.Surface),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { _refreshIcon, Ps5Ui.Text("Refresh", 26, FontWeight.SemiBold) } }
        }, _motion);
        AutomationProperties.SetName(_refreshCircle, "Refresh the Store");
        ToolTip.SetTip(_refreshCircle, "Refresh the Store (F5 / R / Y)");
        _refresh = new Ps5Focusable { Visual = _refreshCircle, Activate = () => RefreshRequested?.Invoke(), FocusScale = 1.06 };
        _refreshCircle.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(_refreshCircle).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(_refresh);
            RefreshRequested?.Invoke();
        };
        if (!_headerHost.Children.OfType<Border>().Any(b => b.Tag as string == "refresh"))
        {
            _refreshCircle.Tag = "refresh";
            Grid.SetColumn(_refreshCircle, 1);
            _headerHost.Children.Add(_refreshCircle);
        }
        else
        {
            foreach (var old in _headerHost.Children.OfType<Border>().Where(b => b.Tag as string == "refresh").ToList())
                _headerHost.Children.Remove(old);
            _refreshCircle.Tag = "refresh";
            Grid.SetColumn(_refreshCircle, 1);
            _headerHost.Children.Add(_refreshCircle);
        }

        var row0 = new List<Ps5Focusable>(tabItems) { _refresh };
        _grid.AddRow(row0);
        UpdateSpin();

        // content
        double y = 0;
        var heroCandidates = new List<MenuNode>();
        if (_tab == 0)
        {
            foreach (var l in lists)
                foreach (var g in l.Children.Where(IsGame).Take(2))
                    if (CoverArt.Has(g) && heroCandidates.All(h => h.Id != g.Id))
                        heroCandidates.Add(g);
            _hero.Clear();
            _hero.AddRange(heroCandidates.Take(HeroCount));
            if (_hero.Count == 0 && lists.Count > 0)
                _hero.AddRange(lists.SelectMany(l => l.Children.Where(IsGame)).Take(1));
            _heroIndex = Math.Clamp(_heroIndex, 0, Math.Max(0, _hero.Count - 1));
            y = BuildHero(y);
            foreach (var list in lists)
                foreach (var (title, nodes) in Sections(list))
                    y = BuildShelf(title, nodes, y, limit: 80, null);
            if (lists.Count == 0)
                y = BuildEmpty(y);
        }
        else
        {
            _hero.Clear();
            _heroTimer?.Stop();
            y = BuildGrid(lists[_tab - 1], y);
        }

        _content.Height = y + 40;
        var row = Math.Clamp(focusRow, 0, Math.Max(0, _grid.Rows.Count - 1));
        var col = row == 0 ? Math.Clamp(focusCol, 0, _grid.Rows[0].Count - 1) : focusCol;
        _grid.Start(row, col);
        if (row == 0 && focusCol < tabItems.Count)
            _grid.Start(0, _tab);
        ApplyTabLook();
        UpdateScroll();
    }

    private Ps5Focusable MakeTab(string name, int index)
    {
        var label = Ps5Ui.Text(name, 30, index == _tab ? FontWeight.SemiBold : FontWeight.Normal, opacity: index == _tab ? 1 : 0.6);
        var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Opacity = index == _tab ? 1 : 0 };
        var border = Ps5Ui.Smooth(new Border
        {
            Padding = new Thickness(18, 8),
            CornerRadius = new CornerRadius(26),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { Spacing = 4, Children = { label, dot } }
        }, _motion);
        AutomationProperties.SetName(border, name);
        var item = new Ps5Focusable { Visual = border, Activate = () => SelectTab(index), FocusScale = 1.0 };
        border.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            SelectTab(index);
        };
        return item;
    }

    private void SelectTab(int index)
    {
        if (index == _tab)
            return;
        _scroll = 0;
        Rebuild(index, 0, index);
    }

    // ── hero ─────────────────────────────────────────────────────────────────

    private double BuildHero(double y)
    {
        const double w = 1728, h = 380;
        var frame = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(28), ClipToBounds = true, Background = new SolidColorBrush(Ps5Tokens.Surface), RenderTransformOrigin = RelativePoint.Center };
        var art = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, Width = w + 48, Height = h + 48, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false });
        art.Transitions = _motion ? new Avalonia.Animation.Transitions { new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(500), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }, new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = Ps5Tokens.Backdrop } } : null;
        var shade = new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(220, 0, 0, 0), 0), new GradientStop(Color.FromArgb(40, 0, 0, 0), 0.7), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) }
            }
        };
        var title = Ps5Ui.Text(string.Empty, 56, FontWeight.SemiBold);
        title.MaxWidth = 900;
        title.HorizontalAlignment = HorizontalAlignment.Left;
        var line = Ps5Ui.Text(string.Empty, 28, color: Ps5Tokens.TextSecondary);
        line.MaxWidth = 900;
        line.HorizontalAlignment = HorizontalAlignment.Left;
        var pill = Ps5Ui.Pill("View", primary: false);
        var ps = Ps5Tokens.Style == MenuStyleMode.PlayStation5;
        pill.Background = ps ? Brushes.White : new SolidColorBrush(Ps5Tokens.Accent);          // PlayStation: white; Xbox: the green primary button
        ((TextBlock)pill.Child!).Foreground = ps ? Brushes.Black : Brushes.White;
        pill.HorizontalAlignment = HorizontalAlignment.Left;
        pill.IsHitTestVisible = false;
        _heroPill = pill;
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        var text = new StackPanel { Spacing = 14, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(56, 0, 0, 46), Children = { title, line, pill, dots } };
        frame.Child = new Grid { Children = { art, shade, text } };
        _heroFrame = frame;
        _heroArt = art;
        _heroTitle = title;
        _heroLine = line;
        _heroDots = dots;

        Canvas.SetLeft(frame, 96);
        Canvas.SetTop(frame, y + 10);
        _content.Children.Add(frame);
        _tops[frame] = y + 10;

        var item = new Ps5Focusable { Visual = frame, Activate = () => { if (_hero.Count > 0) Open(_hero[_heroIndex]); }, FocusScale = 1.012 };
        frame.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(frame).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            item.Activate();
        };
        _grid.AddRow(new[] { item });
        _nodeOf[item] = _hero.Count > 0 ? _hero[0] : new MenuNode();
        _nodeOf.Remove(item);                       // the hero is not a card; it follows _heroIndex
        _heroItem = item;
        ShowHero(animate: false);
        RestartHeroTimer();
        return y + h + 60;
    }

    private Ps5Focusable? _heroItem;
    private Border? _heroPill;

    private void ShowHero(bool animate)
    {
        if (_heroArt is null || _heroTitle is null || _heroLine is null || _heroDots is null)
            return;
        if (_heroPill is not null)
            _heroPill.IsVisible = _hero.Count > 0;
        if (_hero.Count == 0)
        {
            _heroTitle.Text = Loading ? string.Empty : "Store";
            _heroLine.Text = Loading ? string.Empty : "Prices and deals from gg.deals";
            _heroDots.Children.Clear();
            if (Loading && _heroFrame?.Child is Grid g && !g.Children.OfType<Border>().Any(b => b.Tag as string == "hero-skeleton"))
            {
                var sk = Ps5Shimmer.Create(28, _motion);
                sk.Tag = "hero-skeleton";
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
        {
            if (animate && _motion)
            {
                _heroArt.Opacity = 0;
                _heroArt.Source = bmp;
                _heroArt.Opacity = 1;
            }
            else
                _heroArt.Source = bmp;
        }

        _heroDots.Children.Clear();
        for (var i = 0; i < _hero.Count; i++)
            _heroDots.Children.Add(new Border
            {
                Width = i == _heroIndex ? 40 : 12,
                Height = 12,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(i == _heroIndex ? Colors.White : Color.FromArgb(110, 255, 255, 255))
            });
        UpdateParallax();
    }

    /// <summary>The art drifts ±12 px (−12 at the first card of the shelf, +12 at the last) as the focus moves.</summary>
    private void UpdateParallax()
    {
        if (_heroArt is null)
            return;
        var shift = 0.0;
        if (_grid.Row > 1 && _grid.Current is not null && _grid.Row < _grid.Rows.Count)
        {
            var count = _grid.Rows[_grid.Row].Count;
            shift = count <= 1 ? 0 : ((_grid.Col / (double)(count - 1)) - 0.5) * 24;
        }

        _heroArt.RenderTransform = Ps5Ui.Translate(shift, 0);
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

    /// <summary>Advances the hero as the timer would (tests do not wait six seconds).</summary>
    public void AdvanceHeroNow() => StepHero(1);

    // ── shelves ──────────────────────────────────────────────────────────────

    private Border BuildCard(MenuNode node)
    {
        var face = new Grid { IsHitTestVisible = false };
        var cover = CoverArt.Has(node) && CoverArt.Load(node.CoverArtPath, 480) is { } bmp
            ? CoverArt.Sharp(new Image { Source = bmp, Stretch = Stretch.UniformToFill })
            : null;
        if (cover is not null)
            face.Children.Add(cover);
        else
        {
            var path = node.IconPath is { Length: > 0 } ip && !ip.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) && File.Exists(ip) ? ip : null;
            Control icon = path is not null && CoverArt.Load(path, 256) is { } iconBmp
                ? CoverArt.Sharp(new Image { Source = iconBmp, Width = 120, Height = 120, Stretch = Stretch.Uniform })
                : new PathIcon { Data = BuiltInIcons.GetGeometry(string.IsNullOrWhiteSpace(node.IconPath) || !node.IconPath.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) ? "builtin:store" : node.IconPath), Width = 90, Height = 90, Foreground = Brushes.White };
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 0, 50);
            face.Children.Add(icon);
        }

        face.Children.Add(new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Height = CardH * 0.55,
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(215, 0, 0, 0), 1) }
            }
        });
        var name = Ps5Ui.Text(node.Name, 24, FontWeight.SemiBold);
        name.TextWrapping = TextWrapping.Wrap;
        name.MaxLines = 2;
        name.VerticalAlignment = VerticalAlignment.Bottom;
        name.Margin = new Thickness(16, 0, 16, 16);
        face.Children.Add(name);

        if (node.PriceBadge is { Length: > 0 } price)
            face.Children.Add(Badge(price, Ps5Tokens.Accent, Colors.White, HorizontalAlignment.Left));
        if (node.DiscountBadge is { Length: > 0 } disc)
            face.Children.Add(Badge(disc, Color.Parse("#F5C542"), Colors.Black, HorizontalAlignment.Right));

        if (CardLoading.IsLoading(node) || (Loading && cover is null))          // being fetched, or waiting for its cover while the Store loads
        {
            var sk = Ps5Shimmer.Create(0, _motion);
            sk.Tag = "loading";
            face.Children.Add(sk);
            SkeletonCount++;
        }

        var card = Ps5Ui.Smooth(new Border
        {
            Width = CardW,
            Height = CardH,
            CornerRadius = new CornerRadius(Ps5Tokens.CardRadius),
            ClipToBounds = true,
            Background = new SolidColorBrush(Ps5Tokens.Surface),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = face
        }, _motion);
        AutomationProperties.SetName(card, node.Name + (node.PriceBadge is { Length: > 0 } p ? ", " + p : string.Empty));
        return card;
    }

    private static Border Badge(string text, Color back, Color fore, HorizontalAlignment side) => new()
    {
        Background = new SolidColorBrush(back),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(12, 4),
        HorizontalAlignment = side,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(12),
        IsHitTestVisible = false,
        Child = new TextBlock { Text = text, FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(fore) }
    };

    private Border SkeletonCard()
    {
        SkeletonCount++;
        return new Border { Width = CardW, Height = CardH, CornerRadius = new CornerRadius(Ps5Tokens.CardRadius), ClipToBounds = true, Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)), Child = Ps5Shimmer.Create(0, _motion) };
    }

    private Ps5Focusable MakeCardItem(MenuNode node, Border card)
    {
        var item = new Ps5Focusable { Visual = card, Activate = () => Open(node), FocusScale = 1.08 };
        card.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            Open(node);
        };
        _nodeOf[item] = node;
        return item;
    }

    private const double ShelfPad = 28;          // room around a shelf so a grown, glowing card is not cut off

    private double BuildShelf(string title, List<MenuNode> nodes, double y, int limit, MenuNode? _)
    {
        var heading = Ps5Ui.Text(title, 34, FontWeight.SemiBold);
        Canvas.SetLeft(heading, 96);
        Canvas.SetTop(heading, y);
        _content.Children.Add(heading);

        // the cards sit in a clipped strip that scrolls sideways with the focus, so a shelf of any length can be walked to its end
        var shelf = new Canvas { Width = nodes.Count * (CardW + CardGap) + 2 * ShelfPad, Height = CardH + 2 * ShelfPad, HorizontalAlignment = HorizontalAlignment.Left };
        var strip = new Border { Width = Ps5Ui.DesignWidth - 2 * (96 - ShelfPad), Height = CardH + 2 * ShelfPad, ClipToBounds = true, Child = shelf };
        Canvas.SetLeft(strip, 96 - ShelfPad);
        Canvas.SetTop(strip, y + 56 - ShelfPad);
        _content.Children.Add(strip);

        var items = new List<Ps5Focusable>();
        var x = ShelfPad;
        foreach (var node in nodes.Take(limit))
        {
            var card = BuildCard(node);
            Canvas.SetLeft(card, x);
            Canvas.SetTop(card, ShelfPad);
            shelf.Children.Add(card);
            _tops[card] = y + 56;
            items.Add(MakeCardItem(node, card));
            x += CardW + CardGap;
        }

        if (items.Count > 0)
        {
            _shelves[_grid.Rows.Count] = (shelf, 0);
            _grid.AddRow(items);
        }

        return y + ShelfHeight;
    }

    /// <summary>A list tab: every item of the list in a grid, eight to a row.</summary>
    /// <summary>
    /// The shelves a list shows. Most lists are one shelf of games; "Stores and sites" holds folders (Game stores, Deals ...) that are not
    /// cards you can open, so each folder becomes a shelf of its own and its sites are the cards.
    /// </summary>
    private static List<(string Title, List<MenuNode> Nodes)> Sections(MenuNode list)
    {
        var kids = list.Children.Where(c => c.IsEnabled).ToList();
        if (kids.Count > 0 && kids.All(c => c.Type == MenuNodeType.Category))
            return kids.Where(c => c.Children.Count > 0).Select(c => (c.Name, c.Children.Where(x => x.IsEnabled).ToList())).ToList();
        return new List<(string, List<MenuNode>)> { (list.Name, kids) };
    }

    /// <summary>A list tab: every item of the list in a grid, seven to a row (a heading for each folder of sites).</summary>
    private double BuildGrid(MenuNode list, double y)
    {
        const int columns = 7;
        var heading = Ps5Ui.Text(list.Name, 40, FontWeight.SemiBold);
        Canvas.SetLeft(heading, 96);
        Canvas.SetTop(heading, y + 4);
        _content.Children.Add(heading);
        y += 74;
        var sections = Sections(list);
        foreach (var (title, nodes) in sections)
        {
            if (sections.Count > 1 || title != list.Name)
            {
                var sub = Ps5Ui.Text(title, 30, FontWeight.SemiBold, Ps5Tokens.TextSecondary);
                Canvas.SetLeft(sub, 96);
                Canvas.SetTop(sub, y);
                _content.Children.Add(sub);
                y += 52;
            }

            for (var start = 0; start < nodes.Count; start += columns)
            {
                var items = new List<Ps5Focusable>();
                var x = 96.0;
                foreach (var node in nodes.Skip(start).Take(columns))
                {
                    var card = BuildCard(node);
                    Canvas.SetLeft(card, x);
                    Canvas.SetTop(card, y);
                    _content.Children.Add(card);
                    _tops[card] = y;
                    items.Add(MakeCardItem(node, card));
                    x += CardW + CardGap;
                }

                _grid.AddRow(items);
                y += CardH + 36;
            }
        }

        return y;
    }

    /// <summary>Nothing yet: skeleton shelves while the first fetch runs, otherwise a short explanation.</summary>
    private double BuildEmpty(double y)
    {
        if (Loading)
        {
            for (var shelf = 0; shelf < 2; shelf++)
            {
                var head = Shimmerbar(260, 34);
                Canvas.SetLeft(head, 96);
                Canvas.SetTop(head, y + 4);
                _content.Children.Add(head);
                var x = 96.0;
                for (var i = 0; i < 7; i++)
                {
                    var sk = SkeletonCard();
                    Canvas.SetLeft(sk, x);
                    Canvas.SetTop(sk, y + 56);
                    _content.Children.Add(sk);
                    x += CardW + CardGap;
                }

                y += ShelfHeight;
            }

            return y;
        }

        var message = Ps5Ui.Text("Nothing to show yet. Add games to your wishlist or enter your gg.deals key in Settings, then press Refresh.", 30, color: Ps5Tokens.TextSecondary);
        message.TextWrapping = TextWrapping.Wrap;
        message.Width = 1100;
        Canvas.SetLeft(message, 96);
        Canvas.SetTop(message, y + 20);
        _content.Children.Add(message);
        return y + 140;
    }

    private Border Shimmerbar(double w, double h)
    {
        SkeletonCount++;
        var host = new Border { Width = w, Height = h, ClipToBounds = true, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)) };
        host.Child = Ps5Shimmer.Create(8, _motion);
        return host;
    }

    // ── focus, scroll ────────────────────────────────────────────────────────

    /// <summary>Slides the strip of the focused shelf so the focused card is fully inside it.</summary>
    private void ScrollShelf()
    {
        if (!_shelves.TryGetValue(_grid.Row, out var entry))
            return;
        var left = ShelfPad + _grid.Col * (CardW + CardGap);
        var view = Ps5Ui.DesignWidth - 2 * (96 - ShelfPad);
        var scroll = entry.Scroll;
        if (left - 8 < scroll + ShelfPad)
            scroll = Math.Max(0, left - ShelfPad - 8);
        else if (left + CardW + ShelfPad > scroll + view)
            scroll = left + CardW + ShelfPad - view + 40;
        if (Math.Abs(scroll - entry.Scroll) < 0.5 && entry.Shelf.RenderTransform is not null)
            return;
        _shelves[_grid.Row] = (entry.Shelf, scroll);
        if (_motion && entry.Shelf.Transitions is null)
            entry.Shelf.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = Ps5Tokens.Move, Easing = new Avalonia.Animation.Easings.CubicEaseOut() } };
        entry.Shelf.RenderTransform = Ps5Ui.Translate(-scroll, 0);
    }

    private void OnFocusChanged(Ps5Focusable? current)
    {
        ScrollShelf();
        ApplyTabLook();
        UpdateParallax();
        UpdateScroll();
        // moving along the tabs shows that tab at once
        for (var i = 0; i < _tabs.Count; i++)
            if (ReferenceEquals(_tabs[i].Item, current) && i != _tab)
            {
                SelectTab(i);
                return;
            }
    }

    private void ApplyTabLook()
    {
        foreach (var (item, _) in _tabs)
        {
            var focused = ReferenceEquals(item, _grid.Current);
            item.Visual.BorderThickness = new Thickness(0);
            item.Visual.BoxShadow = default;
            item.Visual.Background = focused ? new SolidColorBrush(Ps5Tokens.SurfaceFocus) : Brushes.Transparent;
        }
    }

    private void UpdateScroll()
    {
        if (_grid.Current is not { } cur || _grid.Row == 0)
        {
            SetScroll(0);
            return;
        }

        var visual = cur.Visual;
        if (!_tops.TryGetValue(visual, out var top))
            top = Canvas.GetTop(visual);
        var bottom = top + visual.Height;
        if (double.IsNaN(top))
            return;
        var viewportHeight = Math.Max(300, (Bounds.Height > 0 ? Bounds.Height * (Ps5Ui.DesignHeight / Math.Max(1, Bounds.Height)) : Ps5Ui.DesignHeight) - ViewportTop - 90);
        var shown = -_scroll;
        if (top - 60 < shown)
            shown = Math.Max(0, top - 80);
        else if (bottom + 20 > shown + viewportHeight)
            shown = bottom + 40 - viewportHeight;
        SetScroll(-shown);
    }

    private void SetScroll(double value)
    {
        _scroll = value;
        _content.RenderTransform = Ps5Ui.Translate(0, value);
        if (_motion && _content.Transitions is null)
            _content.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = Ps5Tokens.Move, Easing = new Avalonia.Animation.Easings.CubicEaseOut() } };
    }

    private void UpdateSpin()
    {
        if (_refreshCircle is null)
            return;
        _spinTimer?.Stop();
        _refreshCircle.Opacity = Loading ? 0.6 : 1;
        if (_refreshIcon is not null)
            _spinTimer = Ps5Animation.Spin(_refreshIcon, _motion, () => Loading);
    }

    // ── actions, input ───────────────────────────────────────────────────────

    private void Open(MenuNode node)
    {
        if (IsGame(node))
            DetailRequested?.Invoke(node);
        else if (node.Type == MenuNodeType.App && node.AppDetails is { Command.Length: > 0 } d)
            LinkRequested?.Invoke(d.Command);                     // a site: opens in the chosen browser
    }

    /// <summary>The game under the focus (a card, or the hero), or null.</summary>
    public MenuNode? FocusedGame
    {
        get
        {
            if (_grid.Current is { } cur)
            {
                if (ReferenceEquals(cur, _heroItem) && _hero.Count > 0)
                    return _hero[_heroIndex];
                if (_nodeOf.TryGetValue(cur, out var n))
                    return n;
            }

            return null;
        }
    }

    private void StepTab(int delta)
    {
        var next = Math.Clamp(_tab + delta, 0, _tabs.Count - 1);
        if (next == _tab)
            return;
        _scroll = 0;
        Rebuild(next, 0, next);
    }

    private void Move(int dx, int dy)
    {
        // on the hero, left / right turns the pages
        if (dx != 0 && ReferenceEquals(_grid.Current, _heroItem))
        {
            StepHero(dx);
            return;
        }

        _grid.Move(dx, dy);
    }


    // ── the built-in browser opens on top of this page (not under it) ──
    private readonly Border _browserLayer = new() { IsVisible = false };
    public bool BrowserVisible => _browserLayer.IsVisible;
    public bool PassThrough => _browserLayer.IsVisible;

    public void ShowBrowser(RadialLauncher.App.Views.BrowserView view)
    {
        _browserLayer.Bind(Border.BackgroundProperty, this.GetResourceObservable("ThemeSurfaceBrush"));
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
            return;                                  // the browser page has the keyboard
        var handled = true;
        switch (e.Key)
        {
            case Key.Left: Move(-1, 0); break;
            case Key.Right: Move(1, 0); break;
            case Key.Up: Move(0, -1); break;
            case Key.Down: Move(0, 1); break;
            case Key.Enter or Key.Space: _grid.Activate(); break;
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
            case "LB": StepTab(-1); return true;
            case "RB": StepTab(1); return true;
            case "FaceBottom": _grid.Activate(); return true;
            case "FaceLeft": if (FocusedGame is { } g) DetailRequested?.Invoke(g); return true;
            case "FaceTop": RefreshRequested?.Invoke(); return true;
            case "FaceRight" or "Back" or "Start": Close(); return true;
        }

        return false;
    }
}
