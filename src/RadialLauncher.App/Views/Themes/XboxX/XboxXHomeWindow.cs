using System.ComponentModel;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.Services.Browser;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.XboxX;

/// <summary>
/// Xbox Series X|S home: the profile (picture and name) and the tabs on top, a big featured tile (about 1100x520) with a green Play button
/// and a Quick Resume column of the games that are running, then rows of tiles (the items of this folder, then one row per folder with its own
/// items and a "See all"), each row snapping into view as you move down. The Guide (Xbox button / View / G) slides in from the left.
/// All logic (the menu, navigation, launching, running programs, settings) is the shared one; this is the Xbox look.
/// </summary>
public sealed class XboxXHomeWindow : Window, IBrowserHost
{
    private const double Margin = 96;
    private const double HeroTop = 150;
    private const double RowsTop = 720;
    private const double RowStep = 250;
    private const double ShelfPad = 18;

    public MenuStyleMode Style => MenuStyleMode.XboxSeriesX;

    private readonly RadialMenuViewModel? _vm;
    private readonly ISoundFeedbackService? _soundFeedback;
    private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.Ordinal);
    private readonly bool _motion;

    private readonly Grid _layers = new();
    private readonly Border _bg = new();
    private readonly Image _backA = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, Opacity = 0, IsHitTestVisible = false });
    private readonly Image _backB = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, Opacity = 0, IsHitTestVisible = false });
    private readonly Border _shade = new() { IsHitTestVisible = false, Opacity = 0, Background = new SolidColorBrush(Color.FromArgb(128, 0, 0, 0)) };
    private readonly Grid _design = new() { Width = Ps5Ui.DesignWidth, Height = Ps5Ui.DesignHeight };
    private readonly Canvas _content = new() { Width = Ps5Ui.DesignWidth, Height = 4000, VerticalAlignment = VerticalAlignment.Top };
    private readonly Border _viewport = new() { ClipToBounds = true };
    private readonly Ps5FocusGrid _grid = new();
    private readonly Border _browserLayer = new() { IsVisible = false };
    private readonly Ps5HintsBar _hints = new() { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 28) };
    private readonly TextBlock _clock = Ps5Ui.Text(string.Empty, XboxXTokens.BodySize);
    private DispatcherTimer? _clockTimer;
    private DispatcherTimer? _runningTimer;

    private readonly List<MenuNode> _nodes = new();
    private readonly Dictionary<Ps5Focusable, MenuNode> _nodeOf = new();
    private readonly Dictionary<MenuNode, List<Border>> _badges = new();
    private readonly Dictionary<int, (Canvas Strip, double Scroll)> _strips = new();
    private readonly Dictionary<int, double> _rowTops = new();
    private readonly HashSet<int> _linkRows = new();
    private readonly List<(MenuNode Node, Ps5Focusable Item)> _tabs = new();

    // hero
    private Border? _hero;
    private TextBlock? _heroTitle;
    private TextBlock? _heroLine;
    private TextBlock? _heroKind;
    private Image? _heroArt;
    private Border? _heroPlay;
    private TextBlock? _heroPlayText;
    private MenuNode? _heroNode;
    private Ps5Focusable? _heroItem;
    private string? _backdropKey;
    private bool _backFlip;
    private double _scroll;
    private bool _isClosing;
    private int _lastDepth = -1;

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;
    public event Action? QuickSettingsRequested;
    public event Action<MenuNode>? NodeOptionsRequested;
    public event Action<string>? BrowserRequested;
    public event Action<MenuNode>? StoreRequested;
    public event Action<MenuNode>? DetailRequested;
    /// <summary>The Guide was asked for: 0 = Home, 1 = Notifications, 2 = Profile &amp; system.</summary>
    public event Action<int>? GuideRequested;

    public bool BrowserVisible => _browserLayer.IsVisible;
    public int FocusedRow => _grid.Row;
    public int FocusedColumn => _grid.Col;
    public int RowCount => _grid.Rows.Count;
    public IReadOnlyList<string> TabNames => _tabs.Select(t => t.Node.Name).ToList();
    public string? HeroTitle => _heroTitle?.Text;

    public XboxXHomeWindow(RadialMenuViewModel viewModel, ISoundFeedbackService? soundFeedback = null)
    {
        Ps5Tokens.Use(XboxXTokens.Theme);
        _vm = viewModel;
        _soundFeedback = soundFeedback;
        _motion = viewModel.Settings.ReduceAnimation != true;

        Title = "RadialLauncher — Xbox Series X|S";
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        ExtendClientAreaTitleBarHeightHint = -1;
        Background = new SolidColorBrush(Color.Parse("#101010"));        // fully opaque: nothing of the windows behind shows through
        Focusable = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily(XboxXTokens.FontFamilyName);

        foreach (var img in new[] { _backA, _backB })
            img.Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = XboxXTokens.Row, Easing = new CubicEaseOut() } };
        _shade.Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = XboxXTokens.Row } };

        _viewport.Margin = new Thickness(0, 0, 0, 90);
        _viewport.Child = _content;
        _hints.Ink = Brushes.White;
        _design.Children.Add(_viewport);
        _design.Children.Add(_hints);

        _layers.Children.Add(_bg);
        _layers.Children.Add(_backA);
        _layers.Children.Add(_backB);
        _layers.Children.Add(_shade);
        _layers.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = _design });
        _browserLayer.Bind(Border.BackgroundProperty, this.GetResourceObservable("ThemeSurfaceBrush"));
        _layers.Children.Add(_browserLayer);
        Content = _layers;

        AddHandler(KeyDownEvent, OnWindowKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _grid.FocusChanged += OnFocusChanged;
        PointerWheelChanged += (_, e) =>
        {
            if (Math.Abs(e.Delta.Y) > 0.01)
            {
                Move(0, e.Delta.Y < 0 ? 1 : -1);
                e.Handled = true;
            }
        };
    }

    // ── show / palette ───────────────────────────────────────────────────────

    public void PrepareAndShow()
    {
        _isClosing = false;
        _layers.Opacity = 1;
        if (_vm is null)
            return;

        Ps5Tokens.Use(XboxXTokens.Theme);
        if (!_vm.Settings.RememberLastFolder)
            _vm.ResetToRoot();

        WindowFocusHelper.PositionFullScreen(this, _vm.Settings);
        UiScale.Apply(this, _vm.Settings);
        ApplyPalette();
        _lastDepth = -1;
        _ringKey = string.Empty;
        Rebuild();
        WindowFocusHelper.ApplyHideShell(this, _vm.Settings);
        Show();
        WindowFocusHelper.BringToFront(this, this);
    }

    private static Color Parse(string? hex, Color fallback) => hex is not null && Color.TryParse(hex.Trim(), out var c) ? c : fallback;

    private void ApplyPalette()
    {
        if (_vm is null)
            return;
        var p = ProfilePalette.For(_vm.Settings, MenuStyleMode.XboxSeriesX);
        var opacity = 1.0;                                            // the Xbox home is never see-through
        Color A(Color c) => Color.FromArgb((byte)Math.Round(c.A * opacity), c.R, c.G, c.B);
        // dark gradient with a green glow in the top-left corner
        _bg.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.8, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(A(Color.FromArgb(255, (byte)(p.Top.R / 2 + p.Accent.R / 6), (byte)(p.Top.G / 2 + p.Accent.G / 6), (byte)(p.Top.B / 2 + p.Accent.B / 6))), 0), new GradientStop(A(Color.FromRgb(p.Top.R, p.Top.G, p.Top.B)), 0.35), new GradientStop(A(Color.FromRgb(p.Bottom.R, p.Bottom.G, p.Bottom.B)), 1) }
        };
        Foreground = new SolidColorBrush(p.Text);
        _clock.Foreground = new SolidColorBrush(p.Text);
    }

    // ── build ────────────────────────────────────────────────────────────────

    private static bool IsGame(MenuNode n) => n.Type == MenuNodeType.App && (n.StoreGame || GameInfoDisplay.IsGame(n));

    private void Rebuild()
    {
        if (_vm is null)
            return;

        var ringKey = string.Join("/", _vm.OpenRingCategories.Select(c => c.Name));
        var keepIndex = _vm.IsLiveRefresh || ringKey == _ringKey;      // the same folder drawn again (covers arrived, prices changed): the focus stays
        _ringKey = ringKey;
        var (savedRow, savedCol) = (_grid.Row, _grid.Col);

        _content.Children.Clear();
        _grid.Clear();
        _tabs.Clear();
        _nodeOf.Clear();
        _badges.Clear();
        _strips.Clear();
        _rowTops.Clear();
        _linkRows.Clear();
        _nodes.Clear();
        _nodes.AddRange(_vm.CurrentItems.Where(n => n.IsEnabled).Take(200));
        SlideIn();

        BuildTopBar();
        BuildHero();
        var y = RowsTop;
        // the first row: the items of this folder
        if (_nodes.Count > 0)
            y = BuildRow(_vm.OpenRingCategories.Count <= 1 ? "Home" : _vm.OpenRingCategories[^1].Name, null, _nodes, y);
        // then one row per folder, with its own items
        foreach (var folder in _nodes.Where(n => n.Type == MenuNodeType.Category && n.Children.Any(c => c.IsEnabled) && n.LoadKey != "store"))
            y = BuildRow(folder.Name, folder, folder.Children.Where(c => c.IsEnabled).Take(60).ToList(), y);
        if (_nodes.Count == 0)
        {
            var empty = Ps5Ui.Text("This folder is empty.", XboxXTokens.BodySize, color: XboxXTokens.TextSecondary);
            Canvas.SetLeft(empty, Margin);
            Canvas.SetTop(empty, RowsTop);
            _content.Children.Add(empty);
        }

        _content.Height = y + 300;
        RebuildHints();

        if (keepIndex)
            _grid.Start(Math.Min(savedRow, Math.Max(0, _grid.Rows.Count - 1)), savedCol);
        else
            _grid.Start(_grid.Rows.Count > 2 ? 2 : 1, 0);          // the first tile of the first row; the tabs and the hero are above it
        FocusNodeChanged();
        UpdateScroll(animate: false);
        _contentSignature = ContentSignature();
        _runningSignature = RunningSignature();
        _shownQuickResume = RunningQuickResume();
    }

    private void RebuildHints() => _hints.Set(
        new Ps5HintsBar.Hint("Select", "Enter", "FaceBottom"),
        new Ps5HintsBar.Hint("Back", "Esc", "FaceRight"),
        new Ps5HintsBar.Hint("Details", "F3", "FaceLeft"),
        new Ps5HintsBar.Hint("Options", "F2", "Start"),
        new Ps5HintsBar.Hint("Guide", "G", "Back"));

    // top bar: profile, tabs, clock
    private void BuildTopBar()
    {
        var items = new List<Ps5Focusable>();

        // profile picture and name: opens the Guide (Profile & system)
        var avatarBmp = HeaderActions.Avatar?.Invoke();
        var name = HeaderActions.UserName?.Invoke() is { Length: > 0 } n ? n : "Player";
        var avatar = Ps5Ui.Avatar(avatarBmp, name, 56);
        var profile = Ps5Ui.Smooth(new Border
        {
            Padding = new Thickness(8, 6, 22, 6),
            CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { avatar, Ps5Ui.Text(name, XboxXTokens.BodySize, FontWeight.SemiBold) } }
        }, _motion);
        Chrome(profile, "Profile", () => GuideRequested?.Invoke(2));
        PlaceTop(profile, Margin - 8, 34);
        var profileItem = Chromed(profile, () => GuideRequested?.Invoke(2));
        items.Add(profileItem);

        // tabs: Home, Store, Notifications, Settings
        var tabsPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        PlaceTop(tabsPanel, Margin + 360, 32);
        void Tab(string label, Action act, bool selected, MenuNode? node = null)
        {
            var text = Ps5Ui.Text(label, XboxXTokens.BodySize + 2, selected ? FontWeight.SemiBold : FontWeight.Normal, opacity: selected ? 1 : 0.7);
            var underline = new Border { Height = 4, Background = new SolidColorBrush(XboxXTokens.BrightGreen), Opacity = selected ? 1 : 0, Margin = new Thickness(0, 6, 0, 0) };
            var tab = Ps5Ui.Smooth(new Border
            {
                Padding = new Thickness(18, 10),
                CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new StackPanel { Children = { text, underline } }
            }, _motion);
            Chrome(tab, label, act);
            tabsPanel.Children.Add(tab);
            var item = Chromed(tab, act);
            items.Add(item);
            if (node is not null)
                _tabs.Add((node, item));
        }

        var storeNode = _nodes.FirstOrDefault(n => n.LoadKey == "store");
        Tab("Home", () => { _grid.Start(_grid.Rows.Count > 2 ? 2 : 1, 0); }, selected: true, new MenuNode { Name = "Home" });
        if (storeNode is not null)
            Tab("Store", () => Launch(storeNode), selected: false, new MenuNode { Name = "Store" });
        // icon buttons on the right of the tabs: Notifications (with the unread dot), Settings, then Task manager / Power as the Menu editor allows
        var icons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        PlaceTop(icons, Margin + 760, 32);
        void IconButton(string icon, string label, Action act, bool dot = false)
        {
            var glyph = new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = 34, Height = 34, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var inner = new Grid { Children = { glyph } };
            if (dot)
                inner.Children.Add(new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(XboxXTokens.BrightGreen), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -6, -8, 0) });
            var button = Ps5Ui.Smooth(new Border { Width = 68, Height = 60, CornerRadius = new CornerRadius(XboxXTokens.CardRadius), Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = inner }, _motion);
            Chrome(button, label, act);
            ToolTip.SetTip(button, label);
            icons.Children.Add(button);
            items.Add(Chromed(button, act));
        }

        IconButton("builtin:bell", "Notifications", () => GuideRequested?.Invoke(1), dot: NotificationHistory.UnreadCount > 0);
        IconButton("builtin:settings", "Settings", () => { PlayClick(); { if (QuickSettingsRequested is not null) QuickSettingsRequested.Invoke(); else AnimatedClose(() => SettingsRequested?.Invoke()); }; });
        foreach (var kind in HeaderActions.All.Where(k => k != HeaderActionKind.Profile && HeaderActions.Visible(_vm!.Settings, Style, k)))
        {
            var k = kind;
            IconButton(HeaderActions.Icon(k), HeaderActions.Title(k), () => { PlayClick(); HeaderActions.Invoke?.Invoke(k); });
        }

        // clock on the right; a red dot on the bell is the unread count of the Notifications tab
        _clock.HorizontalAlignment = HorizontalAlignment.Right;
        PlaceTop(_clock, Ps5Ui.DesignWidth - Margin - 260, 44);
        _clock.Width = 260;
        _clock.TextAlignment = TextAlignment.Right;
        _clockTimer?.Stop();
        _clockTimer = MenuClockHelper.AttachClock(_clock, null, _vm!.Settings.ShowDateAndTime, _vm.Settings.ClockScalePercent, XboxXTokens.BodySize, format: _vm.Settings.ClockFormat);

        _grid.AddRow(items);
    }

    private void PlaceTop(Control c, double x, double y)
    {
        Canvas.SetLeft(c, x);
        Canvas.SetTop(c, y);
        if (!_content.Children.Contains(c))
            _content.Children.Add(c);
    }

    private static void Chrome(Border b, string name, Action activate)
    {
        AutomationProperties.SetName(b, name);
        b.RenderTransformOrigin = RelativePoint.Center;
    }

    private Ps5Focusable Chromed(Border b, Action activate)
    {
        var item = new Ps5Focusable { Visual = b, Activate = activate, FocusScale = 1.04 };
        b.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            activate();
        };
        return item;
    }

    // hero: the featured tile and the Quick Resume column
    private void BuildHero()
    {
        var art = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, IsHitTestVisible = false });
        var shade = new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0.35, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(235, 0, 0, 0), 1) }
            }
        };
        var kind = Ps5Ui.Text(string.Empty, XboxXTokens.SmallSize, FontWeight.SemiBold, XboxXTokens.BrightGreen);
        kind.HorizontalAlignment = HorizontalAlignment.Left;
        var title = Ps5Ui.Text(string.Empty, XboxXTokens.TitleSize + 8, FontWeight.SemiBold);
        title.MaxWidth = 900;
        title.HorizontalAlignment = HorizontalAlignment.Left;
        var line = Ps5Ui.Text(string.Empty, XboxXTokens.BodySize, color: Color.Parse("#D0D0D0"));
        line.MaxWidth = 900;
        line.HorizontalAlignment = HorizontalAlignment.Left;
        var playText = Ps5Ui.Text("Play", XboxXTokens.BodySize, FontWeight.SemiBold);
        var play = new Border
        {
            Background = new SolidColorBrush(XboxXTokens.Green),
            CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
            Padding = new Thickness(40, 12),
            HorizontalAlignment = HorizontalAlignment.Left,
            IsHitTestVisible = false,
            Child = playText
        };
        var text = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(40, 0, 40, 36), Children = { kind, title, line, play } };
        var hero = Ps5Ui.Smooth(new Border
        {
            Width = XboxXTokens.HeroWidth,
            Height = XboxXTokens.HeroHeight,
            ClipToBounds = true,
            CornerRadius = new CornerRadius(XboxXTokens.TileRadius),
            Background = new SolidColorBrush(XboxXTokens.Surface),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Grid { Children = { art, shade, text } }
        }, _motion);
        AutomationProperties.SetName(hero, "Featured");
        _hero = hero;
        _heroArt = art;
        _heroTitle = title;
        _heroLine = line;
        _heroKind = kind;
        _heroPlay = play;
        _heroPlayText = playText;
        PlaceTop(hero, Margin, HeroTop);

        var heroItem = new Ps5Focusable { Visual = hero, Activate = () => { if (_heroNode is not null) Launch(_heroNode); }, FocusScale = 1.01 };
        hero.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(hero).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(heroItem);
            heroItem.Activate();
        };
        _heroItem = heroItem;
        var row = new List<Ps5Focusable> { heroItem };

        // Quick Resume: the games that are running, with a Resume badge
        var heading = Ps5Ui.Text("Quick Resume", XboxXTokens.BodySize + 2, FontWeight.SemiBold);
        PlaceTop(heading, Margin + XboxXTokens.HeroWidth + 40, HeroTop - 4);
        var running = EnumerateAll(_nodes, 2).Where(n => n.Type == MenuNodeType.App && RunningAppDetector.IsRunning(n)).Distinct().Take(3).ToList();
        if (running.Count == 0)
        {
            var hint = Ps5Ui.Text("Games you leave running appear here, so you can jump back in.", XboxXTokens.SmallSize, color: XboxXTokens.TextSecondary);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Width = 560;
            PlaceTop(hint, Margin + XboxXTokens.HeroWidth + 40, HeroTop + 54);
        }

        var ry = HeroTop + 54;
        foreach (var node in running)
        {
            var tile = BuildTile(node, 560, 150, resume: true);
            PlaceTop(tile, Margin + XboxXTokens.HeroWidth + 40, ry);
            row.Add(MakeItem(node, tile));
            ry += 170;
        }

        _grid.AddRow(row);
        _rowTops[1] = HeroTop;
    }

    private static IEnumerable<MenuNode> EnumerateAll(IEnumerable<MenuNode> nodes, int depth)
    {
        foreach (var n in nodes)
        {
            yield return n;
            if (depth > 0 && n.Type == MenuNodeType.Category)
                foreach (var c in EnumerateAll(n.Children.Where(x => x.IsEnabled), depth - 1))
                    yield return c;
        }
    }

    // rows of tiles with a title and "See all"
    private double BuildRow(string title, MenuNode? folder, List<MenuNode> nodes, double y)
    {
        var heading = Ps5Ui.Text(title, XboxXTokens.BodySize + 4, FontWeight.SemiBold);
        PlaceTop(heading, Margin, y);
        var rowIndex = _grid.Rows.Count;
        _rowTops[rowIndex] = y;

        var items = new List<Ps5Focusable>();
        if (folder is not null)
        {
            var seeAll = Ps5Ui.Text("See all", XboxXTokens.SmallSize + 2, color: XboxXTokens.BrightGreen);
            var link = Ps5Ui.Smooth(new Border { Padding = new Thickness(14, 6), CornerRadius = new CornerRadius(XboxXTokens.CardRadius), Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = seeAll }, _motion);
            AutomationProperties.SetName(link, "See all " + title);
            PlaceTop(link, Margin + 20 + title.Length * 18, y - 6);
            items.Add(Chromed(link, () => Launch(folder)));
            _nodeOf[items[0]] = folder;
            _linkRows.Add(rowIndex);
        }

        var strip = new Canvas { Width = nodes.Count * (XboxXTokens.TileWidth + XboxXTokens.TileGap) + 2 * ShelfPad, Height = XboxXTokens.TileHeight + 2 * ShelfPad, HorizontalAlignment = HorizontalAlignment.Left };
        var host = new Border { Width = Ps5Ui.DesignWidth - 2 * (Margin - ShelfPad), Height = XboxXTokens.TileHeight + 2 * ShelfPad, ClipToBounds = true, Child = strip };
        PlaceTop(host, Margin - ShelfPad, y + 52 - ShelfPad);
        var x = ShelfPad;
        foreach (var node in nodes)
        {
            var tile = BuildTile(node, XboxXTokens.TileWidth, XboxXTokens.TileHeight, resume: false);
            Canvas.SetLeft(tile, x);
            Canvas.SetTop(tile, ShelfPad);
            strip.Children.Add(tile);
            items.Add(MakeItem(node, tile));
            x += XboxXTokens.TileWidth + XboxXTokens.TileGap;
        }

        _strips[rowIndex] = (strip, 0);
        _grid.AddRow(items);
        return y + RowStep + 60;
    }

    private Ps5Focusable MakeItem(MenuNode node, Border tile)
    {
        var item = new Ps5Focusable { Visual = tile, Activate = () => Launch(node), FocusScale = XboxXTokens.FocusScale };
        tile.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
                return;
            if (ReferenceEquals(_grid.Current, item))
                Launch(node);
            else
            {
                _grid.FocusTo(item);
                PlayHover();
            }
        };
        _nodeOf[item] = node;
        return item;
    }

    private Border BuildTile(MenuNode node, double w, double h, bool resume)
    {
        var face = new Grid { IsHitTestVisible = false };
        var cover = CoverImage(node, 640);
        face.Children.Add(cover ?? IconFor(node, h));
        face.Children.Add(new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Height = h * 0.55,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(215, 0, 0, 0), 1) }
            }
        });
        var badge = RunningBadge(34);
        badge.HorizontalAlignment = HorizontalAlignment.Right;
        badge.VerticalAlignment = VerticalAlignment.Top;
        badge.Margin = new Thickness(0, 8, 8, 0);
        badge.IsVisible = RunningAppDetector.IsRunning(node);
        face.Children.Add(badge);
        if (!_badges.TryGetValue(node, out var list))
            _badges[node] = list = new List<Border>();
        list.Add(badge);

        var caption = resume ? new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16, 0, 16, 10),
            Children =
            {
                Ps5Ui.Text("RESUME", XboxXTokens.SmallSize - 2, FontWeight.Bold, XboxXTokens.BrightGreen),
                Ps5Ui.Text(node.Name, XboxXTokens.BodySize, FontWeight.SemiBold)
            }
        } : new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16, 0, 16, 10),
            Children = { Ps5Ui.Text(node.Name, XboxXTokens.BodySize, FontWeight.SemiBold) }
        };
        face.Children.Add(caption);
        if (node.PriceBadge is { Length: > 0 } price)
            face.Children.Add(new Border { Background = new SolidColorBrush(XboxXTokens.Green), CornerRadius = new CornerRadius(3), Padding = new Thickness(10, 3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8), Child = new TextBlock { Text = price, FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White } });

        var tile = Ps5Ui.Smooth(new Border
        {
            Width = w,
            Height = h,
            ClipToBounds = true,
            CornerRadius = new CornerRadius(XboxXTokens.TileRadius),
            Background = new SolidColorBrush(Color.FromArgb(255, XboxXTokens.Surface.R, XboxXTokens.Surface.G, XboxXTokens.Surface.B)),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = face
        }, _motion);
        AutomationProperties.SetName(tile, node.Name);
        return tile;
    }

    /// <summary>The "running" mark: a green disc with a white play triangle.</summary>
    private static Border RunningBadge(double size) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = new SolidColorBrush(XboxXTokens.BrightGreen),
        BorderBrush = new SolidColorBrush(Color.FromArgb(220, 0, 0, 0)),
        BorderThickness = new Thickness(2),
        IsHitTestVisible = false,
        IsVisible = false,
        Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M8 5V19L19 12Z"), Fill = Brushes.Black, Stretch = Stretch.Uniform, Width = size * 0.5, Height = size * 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
    };

    private Image? CoverImage(MenuNode node, int decode)
    {
        if (!CoverArt.Has(node) || CoverArt.Load(node.CoverArtPath, decode) is not { } bmp)
            return null;
        return CoverArt.Sharp(new Image { Source = bmp, Stretch = Stretch.UniformToFill, IsHitTestVisible = false });
    }

    private Control IconFor(MenuNode node, double size)
    {
        var bmp = GetCachedBitmap(node.IconPath);
        if (bmp is not null)
            return CoverArt.Sharp(new Image { Source = bmp, Width = size * 0.6, Height = size * 0.6, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        var key = node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : node.Type == MenuNodeType.Category ? "builtin:folder" : "ui:app";
        return new PathIcon { Data = BuiltInIcons.GetGeometry(key), Width = size * 0.42, Height = size * 0.42, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    }

    // ── focus, hero, scroll ──────────────────────────────────────────────────

    private MenuNode? FocusedNode() => _grid.Current is { } c && _nodeOf.TryGetValue(c, out var n) ? n : (ReferenceEquals(_grid.Current, _heroItem) ? _heroNode : null);

    private void OnFocusChanged(Ps5Focusable? current)
    {
        // the focused tab shows a white frame like everything; its row of tabs is above the content
        ScrollStrip();
        FocusNodeChanged();
        UpdateScroll(animate: true);
    }

    /// <summary>The featured tile follows the focus: its art, name and what the Play button does.</summary>
    private void FocusNodeChanged()
    {
        var node = _nodeOf.TryGetValue(_grid.Current ?? new Ps5Focusable { Visual = new Border(), Activate = () => { } }, out var n) && n.Type == MenuNodeType.App ? n
            : _heroNode ?? _nodes.FirstOrDefault(x => RunningAppDetector.IsRunning(x)) ?? _nodes.FirstOrDefault();
        if (node is null || _heroTitle is null || _heroLine is null || _heroKind is null || _heroArt is null || _heroPlayText is null)
            return;
        if (_grid.Current is { } cur && _nodeOf.TryGetValue(cur, out var focused))
            node = focused;
        _heroNode = node;
        var running = RunningAppDetector.IsRunning(node);
        _heroKind.Text = running ? "RUNNING NOW" : node.Type == MenuNodeType.Category ? "FOLDER" : IsGame(node) ? "GAME" : "APP";
        _heroTitle.Text = node.Name;
        _heroLine.Text = node.Type == MenuNodeType.Category
            ? $"{node.Children.Count(c => c.IsEnabled)} item(s)"
            : HeroFacts(node);
        _heroLine.TextWrapping = TextWrapping.Wrap;
        _heroLine.MaxLines = 5;
        _heroPlayText.Text = node.Type == MenuNodeType.Category ? "Open" : running ? "Resume" : node.AppDetails?.LaunchType == LaunchType.EndTask ? "Close" : "Play";
        if (CoverArt.Has(node) && CoverArt.Load(node.CoverArtPath, 1600) is { } bmp)
            _heroArt.Source = bmp;
        else
            _heroArt.Source = null;
        UpdateBackdrop(node);
    }

    /// <summary>What the game is, the numbers about it (year, genres, studio, Metacritic, rating, time to beat) and its short description, as white lines on the hero.</summary>
    private static string HeroFacts(MenuNode node)
    {
        var lines = new List<string>();
        if (GameInfoDisplay.Headline(node) is { } head)
            lines.Add(head);
        else
            lines.Add(node.PriceBadge is { Length: > 0 } price ? $"Best price now {price}" : "Ready to play");
        if (GameInfoDisplay.Detail(node) is { } detail)
            lines.AddRange(detail.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        if (GameInfoDisplay.Summary(node) is { } summary)
            lines.Add(summary);
        return string.Join("\n", lines);
    }

    private void UpdateBackdrop(MenuNode node)
    {
        var path = CoverArt.Has(node) ? node.CoverArtPath : null;
        if (path == _backdropKey)
            return;
        _backdropKey = path;
        var next = _backFlip ? _backA : _backB;
        var prev = _backFlip ? _backB : _backA;
        _backFlip = !_backFlip;
        prev.Opacity = 0;
        if (path is null || CoverArt.Load(path, 2560) is not { } bmp)
        {
            next.Opacity = 0;
            _shade.Opacity = 0;
            return;
        }

        next.Source = bmp;
        next.Opacity = 1;
        _shade.Opacity = 1;                     // the user's art with 50 % black over it
    }

    private void ScrollStrip()
    {
        if (!_strips.TryGetValue(_grid.Row, out var entry))
            return;
        // column 0 of a folder's row is its "See all" link, the tiles follow
        var hasLink = _linkRows.Contains(_grid.Row);
        var tileIndex = _grid.Col - (hasLink ? 1 : 0);
        if (tileIndex < 0)
            return;
        var left = ShelfPad + tileIndex * (XboxXTokens.TileWidth + XboxXTokens.TileGap);
        var view = Ps5Ui.DesignWidth - 2 * (Margin - ShelfPad);
        var scroll = entry.Scroll;
        if (left - 8 < scroll + ShelfPad)
            scroll = Math.Max(0, left - ShelfPad - 8);
        else if (left + XboxXTokens.TileWidth + ShelfPad > scroll + view)
            scroll = left + XboxXTokens.TileWidth + ShelfPad - view + 40;
        if (Math.Abs(scroll - entry.Scroll) < 0.5 && entry.Strip.RenderTransform is not null)
            return;
        _strips[_grid.Row] = (entry.Strip, scroll);
        if (_motion && entry.Strip.Transitions is null)
            entry.Strip.Transitions = new Transitions { new TransformOperationsTransition { Property = RenderTransformProperty, Duration = XboxXTokens.Page, Easing = new CubicEaseOut() } };
        entry.Strip.RenderTransform = Ps5Ui.Translate(-scroll, 0);
    }

    /// <summary>Rows snap into view one at a time (250 ms): the hero scrolls away when the focus goes down into the rows.</summary>
    private void UpdateScroll(bool animate)
    {
        double target = 0;
        // the first row of tiles sits under the hero without moving anything; each row after it snaps into that same place
        if (_grid.Row >= 2 && _rowTops.TryGetValue(_grid.Row, out var top))
            target = Math.Min(0, -(top - RowsTop));
        if (Math.Abs(target - _scroll) < 0.5 && _content.RenderTransform is not null)
            return;
        _scroll = target;
        if (_motion && animate && _content.Transitions is null)
            _content.Transitions = new Transitions { new TransformOperationsTransition { Property = RenderTransformProperty, Duration = XboxXTokens.Row, Easing = new CubicEaseOut() } };
        else if (!animate)
            _content.Transitions = null;
        _content.RenderTransform = Ps5Ui.Translate(0, target);
    }

    /// <summary>Opening a folder slides the new page in from the right, going back from the left.</summary>
    private void SlideIn()
    {
        if (_vm is null)
            return;
        var depth = _vm.OpenRingCategories.Count;
        var direction = _lastDepth < 0 ? 0 : depth >= _lastDepth ? 1 : -1;
        _lastDepth = depth;
        if (direction == 0 || !_motion || !IsVisible)
            return;
        _viewport.Transitions = null;
        _viewport.Opacity = 0;
        _viewport.RenderTransform = Ps5Ui.Translate(direction * 60, 0);
        Dispatcher.UIThread.Post(() =>
        {
            _viewport.Transitions = new Transitions
            {
                new DoubleTransition { Property = OpacityProperty, Duration = XboxXTokens.Page, Easing = new CubicEaseOut() },
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = XboxXTokens.Page, Easing = new CubicEaseOut() }
            };
            _viewport.Opacity = 1;
            _viewport.RenderTransform = Ps5Ui.Translate(0, 0);
        }, DispatcherPriority.Render);
    }

    // ── running programs ─────────────────────────────────────────────────────

    /// <summary>Shows or hides the running marks after the list of running programs changed (and the Quick Resume column on the next build).</summary>
    public void RefreshRunning()
    {
        foreach (var (node, badges) in _badges)
        {
            var on = RunningAppDetector.IsRunning(node);
            foreach (var b in badges)
                b.IsVisible = on;
        }

        FocusNodeChanged();
    }

    private void StartRunningWatch()
    {
        RunningAppDetector.Changed += OnRunningChanged;
        _runningTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _runningTimer.Tick -= RunningTick;
        _runningTimer.Tick += RunningTick;
        _runningTimer.Start();
        RunningTick(null, EventArgs.Empty);
    }

    private void RunningTick(object? sender, EventArgs e) => _ = RunningAppDetector.RefreshAsync();

    private void OnRunningChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (!IsVisible)
            return;
        // a program the page does not show started or ended: nothing to draw. Only when a game of the page started or ended is it drawn again.
        var signature = RunningSignature();
        if (signature == _runningSignature)
            return;
        _runningSignature = signature;
        RefreshRunning();                                          // the badges change in place
        var wanted = RunningQuickResume();
        if (wanted == _shownQuickResume)
            return;                                                // the Quick Resume column is the same: no redraw, no flicker
        var (row, col) = (_grid.Row, _grid.Col);
        Rebuild();
        _grid.Start(Math.Min(row, Math.Max(0, _grid.Rows.Count - 1)), col);
    });

    private string _ringKey = string.Empty;
    private string _runningSignature = string.Empty;
    private string _shownQuickResume = string.Empty;
    private string _contentSignature = string.Empty;

    /// <summary>The ids of the programs of this page that are running (not every process of the computer).</summary>
    private string RunningSignature() => string.Join("|", EnumerateAll(_nodes, 2).Where(n => n.Type == MenuNodeType.App && RunningAppDetector.IsRunning(n)).Select(n => n.Id.ToString()).Distinct().OrderBy(x => x, StringComparer.Ordinal));
    private string RunningQuickResume() => string.Join("|", EnumerateAll(_nodes, 2).Where(n => n.Type == MenuNodeType.App && RunningAppDetector.IsRunning(n)).Distinct().Take(3).Select(n => n.Id.ToString()));

    /// <summary>What the page shows: the names, ids and prices of its items. A live refresh that changed none of it does not redraw.</summary>
    private string ContentSignature() => _vm is null ? string.Empty : string.Join("|", _vm.CurrentItems.Where(n => n.IsEnabled).Take(200).Select(n => n.Id.ToString() + ":" + n.Name + ":" + n.PriceBadge + ":" + n.CoverArtPath + ":" + n.Children.Count));

    // ── actions ──────────────────────────────────────────────────────────────

    private void Launch(MenuNode node)
    {
        if (_vm is null || !_vm.IsNodeAvailable(node))
            return;
        PlayClick();
        if (node.Type == MenuNodeType.App && BrowserService.WantsEmbedded(node.AppDetails, _vm.Settings))
        {
            BrowserRequested?.Invoke(node.AppDetails!.Command);
            return;
        }

        if (node.Type == MenuNodeType.Category && node.LoadKey == "store" && StoreRequested is not null)
            StoreRequested.Invoke(node);                                // the Store is a page of its own
        else if (node.Type == MenuNodeType.Category)
            _vm.OpenCategory(node);
        else if (node.KeepsMenuOpen())
            AppLaunchRequested?.Invoke(node);
        else
            AnimatedClose(() => AppLaunchRequested?.Invoke(node));
    }

    /// <summary>The item the focus is on (a tile or the hero), or null on the tabs.</summary>
    public MenuNode? CurrentNode() => FocusedNode();

    /// <summary>Menu / Start / F2: the small options menu of the focused item. False when nothing is focused.</summary>
    public bool RequestNodeOptions()
    {
        if (FocusedNode() is not { } node)
            return false;
        PlayClick();
        NodeOptionsRequested?.Invoke(node);
        return true;
    }

    /// <summary>X / F3: the detail page of the focused game; false when the focus is not on a game.</summary>
    public bool RequestDetail()
    {
        if (FocusedNode() is not { } node || !(node.StoreGame || GameInfoDisplay.IsGame(node)))
            return false;
        PlayClick();
        DetailRequested?.Invoke(node);
        return true;
    }

    /// <summary>View / G / F1: the Guide slides in from the left.</summary>
    public bool RequestGuide(int tab = 0)
    {
        PlayClick();
        GuideRequested?.Invoke(tab);
        return true;
    }

    /// <summary>LB / RB and PageUp / PageDown: the previous / next row.</summary>
    public void StepCategory(int delta) => Move(0, delta);

    // ── input ────────────────────────────────────────────────────────────────

    private void Move(int dx, int dy)
    {
        if (_grid.Rows.Count == 0)
            return;
        // from the hero, down goes to the first row of tiles; up from there comes back to the hero
        if (dy < 0 && _grid.Row == 2)
        {
            _grid.Start(1, 0);
            Ps5Sounds.Moved();
            return;
        }

        _grid.Move(dx, dy);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (_browserLayer.IsVisible)
            return;                                  // the browser page has the keyboard

        if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.F3 && RequestDetail()) { e.Handled = true; return; }
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.F2 or Key.Apps && RequestNodeOptions()) { e.Handled = true; return; }
        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.G or Key.F1) { RequestGuide(); e.Handled = true; return; }
        if (e.Key is Key.PageUp or Key.PageDown && e.KeyModifiers == KeyModifiers.None)
        {
            StepCategory(e.Key == Key.PageDown ? 1 : -1);
            e.Handled = true;
            return;
        }

        var action = MenuNavigationKeyHelper.ResolveAction(e.Key, e.KeyModifiers, _vm?.Settings);
        if (action == MenuNavAction.Close || e.Key == Key.Escape)
        {
            e.Handled = true;
            AnimatedClose();
            return;
        }

        if (action == MenuNavAction.Back)
        {
            if (_grid.Row < 2 && _grid.Rows.Count > 2) { _grid.Start(2, 0); }
            else if (_vm?.CanGoBack == true) { PlayClick(); _vm.GoBack(); }
            else AnimatedClose();
            e.Handled = true;
            return;
        }

        switch (action)
        {
            case MenuNavAction.SwitchTab:
                Move(0, e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);       // Tab: the next row
                e.Handled = true;
                break;
            case MenuNavAction.Right: Move(1, 0); e.Handled = true; break;
            case MenuNavAction.Left: Move(-1, 0); e.Handled = true; break;
            case MenuNavAction.Up: Move(0, -1); e.Handled = true; break;
            case MenuNavAction.Down: Move(0, 1); e.Handled = true; break;
            case MenuNavAction.Confirm: PlayClick(); _grid.Activate(); e.Handled = true; break;
        }
    }

    // ── browser host, plumbing ───────────────────────────────────────────────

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

    public void OnViewModelChanged(string? propertyName)
    {
        if (propertyName != nameof(RadialMenuViewModel.VersionTick))
            return;
        var signature = ContentSignature();
        if (signature == _contentSignature)
            return;                                                // nothing visible changed: no redraw, the focus stays
        Rebuild();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_vm is not null)
            _vm.PropertyChanged += VmChanged;
        NotificationHistory.Changed += OnHistoryChanged;
        StartRunningWatch();
    }

    private void VmChanged(object? sender, PropertyChangedEventArgs e) => OnViewModelChanged(e.PropertyName);

    private void OnHistoryChanged() => Dispatcher.UIThread.Post(() => { });

    private async void AnimatedClose(Action? afterClose = null)
    {
        if (_isClosing)
            return;
        _isClosing = true;
        if (_motion)
        {
            for (var i = 7; i >= 0; i--)
            {
                _layers.Opacity = i / 8.0;
                await Task.Delay(14);
            }
        }

        Close();
        afterClose?.Invoke();
    }

    private void PlayHover()
    {
        if (_vm?.Settings.EnableSoundFeedback == true) _soundFeedback?.PlayHover();
    }

    private void PlayClick()
    {
        if (_vm?.Settings.EnableSoundFeedback == true) _soundFeedback?.PlayClick();
    }

    private Bitmap? GetCachedBitmap(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase))
            return null;
        if (_iconCache.TryGetValue(path, out var existing))
            return existing;
        Bitmap? loaded = null;
        try { if (File.Exists(path)) loaded = new Bitmap(path); } catch { loaded = null; }
        _iconCache[path] = loaded;
        return loaded;
    }

    protected override void OnClosed(EventArgs e)
    {
        _clockTimer?.Stop();
        _runningTimer?.Stop();
        RunningAppDetector.Changed -= OnRunningChanged;
        NotificationHistory.Changed -= OnHistoryChanged;
        if (_vm is not null)
            _vm.PropertyChanged -= VmChanged;
        foreach (var bmp in _iconCache.Values)
            bmp?.Dispose();
        _iconCache.Clear();
        base.OnClosed(e);
    }
}
