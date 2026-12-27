using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Resources;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>
/// Every console / launcher style: PlayStation 5, 4, 3; Xbox One, 360; Xbox app, Steam Big Picture, Rockstar, GOG Galaxy,
/// Epic Games, Ubisoft Connect, EA app, Battle.net. One full-screen window (background and content cover the whole screen),
/// six layout families, and a palette per style (Settings → Themes) applied as theme resources so every child control follows it.
/// </summary>
public sealed class ConsoleMenuWindow : Window, RadialLauncher.App.Services.Browser.IBrowserHost
{
    private enum Family { Row, Mosaic, Bar, Blades, Sidebar, TopTabs }
    private enum Kind { Grid, Capsules, Hero, Store }
    private enum Zone { Nav, Hero, Content, Top }

    private sealed record Look(Family Family, Kind Content, string Brand, double SidebarWidth, bool SidebarLabels, string PlayText, bool UpperTabs, double Aspect);

    private static Look LookOf(MenuStyleMode style) => style switch
    {
        MenuStyleMode.PlayStation5 or MenuStyleMode.PlayStation4 or MenuStyleMode.NintendoSwitch2 or MenuStyleMode.NintendoSwitch => new(Family.Row, Kind.Capsules, "", 0, false, "Open", false, 1.0),
        MenuStyleMode.XboxOne => new(Family.Mosaic, Kind.Grid, "", 0, false, "Open", false, 1.0),
        MenuStyleMode.PlayStation3 => new(Family.Bar, Kind.Capsules, "", 0, false, "Open", false, 1.0),
        MenuStyleMode.Xbox360 => new(Family.TopTabs, Kind.Grid, "", 0, false, "Open", false, 0.75),
        MenuStyleMode.XboxApp => new(Family.Sidebar, Kind.Grid, "XBOX", 250, true, "Play", false, 1.5),
        MenuStyleMode.EpicGames => new(Family.Sidebar, Kind.Store, "EPIC GAMES", 240, true, "Launch", false, 1.4),
        MenuStyleMode.GogGalaxy => new(Family.Sidebar, Kind.Hero, "GOG GALAXY", 300, true, "Play", false, 1.0),
        MenuStyleMode.EaApp => new(Family.Sidebar, Kind.Hero, "EA", 110, false, "Play", false, 1.0),
        MenuStyleMode.BattleNet => new(Family.TopTabs, Kind.Hero, "BATTLE.NET", 0, false, "Play", false, 1.0),
        MenuStyleMode.SteamBigPicture => new(Family.TopTabs, Kind.Capsules, "STEAM", 0, false, "Play", false, 0.62),
        MenuStyleMode.RockstarLauncher => new(Family.TopTabs, Kind.Capsules, "ROCKSTAR GAMES", 0, false, "Play", true, 0.56),
        MenuStyleMode.UbisoftConnect => new(Family.TopTabs, Kind.Grid, "UBISOFT CONNECT", 0, false, "Play", false, 0.56),
        _ => new(Family.Row, Kind.Capsules, "", 0, false, "Open", false, 1.0)
    };

    private readonly Look _look;
    private readonly RadialMenuViewModel? _vm;
    private readonly ISoundFeedbackService? _soundFeedback;
    private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.Ordinal);

    // layers: background, decoration, stage (everything interactive), overlay (header + hints)
    private readonly Border _bg = new();
    private readonly Image _backA = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, Opacity = 0, IsHitTestVisible = false });
    private readonly Image _backB = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, Opacity = 0, IsHitTestVisible = false });
    private readonly Border _backShade = new() { IsHitTestVisible = false, Opacity = 0 };
    private bool _backFlip;
    private string? _backdropKey;
    private readonly Canvas _decor = new() { IsHitTestVisible = false };
    private readonly Canvas _stage = new() { Background = Brushes.Transparent };
    private readonly Grid _layers = new();
    private readonly TextBlock _brand = new() { FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    private readonly TextBlock _title = new() { FontWeight = FontWeight.Light };
    private readonly StackPanel _breadcrumb = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly Button _backButton;
    private readonly Border _clockBadge = new() { IsVisible = false };
    private StackPanel? _headerRight;
    private readonly TextBlock _clockText = new() { FontWeight = FontWeight.SemiBold };
    private readonly List<Button> _headerButtons;
    private DispatcherTimer? _clockTimer;

    private readonly List<MenuNode> _nodes = new();
    private readonly List<Control> _tiles = new();       // Row / Mosaic / Bar entries
    private readonly List<Border> _nav = new();          // sidebar items / tabs
    private readonly List<Control> _content = new();     // right-hand content tiles
    private readonly List<Rect> _rects = new();          // rectangles of Mosaic tiles or Grid content (stage coordinates)
    private readonly List<Control> _extras = new();      // things rebuilt with the content (titles, hero card ...)
    private StackPanel? _tabStrip;
    private Canvas? _tabClip;               // the tab strip scrolls inside this clipped box when there are more tabs than fit
    private double _tabScroll;
    private Grid? _navHost;                 // the sidebar's clipped list
    private StackPanel? _navList;
    private int _navFirst;                  // first sidebar row on screen
    private Canvas? _viewport;              // clipped box for the content tiles of a sidebar launcher (scrolls when there are many)
    private double _viewScroll;
    private int _bladeStart;                // first blade shown (Xbox 360) when there are more categories than fit
    private Border? _side;
    private Border? _panel;
    private readonly List<Control> _listRows = new();

    private ConsoleStyleSettings _p = new();
    private int _index;
    private int _cIndex;
    private Zone _zone = Zone.Nav;
    private bool _isClosing;
    private bool _animate;
    private int _lastDepth = -1;
    private string _contentKey = string.Empty;

    private sealed record TopItem(string Icon, string Label, Action Click, bool IsProfile = false, bool IsCorner = false);
    private readonly List<TopItem> _topItems = new();
    private readonly List<Border> _topControls = new();
    private readonly List<TextBlock> _topLabels = new();
    private int _topIndex;
    /// <summary>For tests: the index of the round icon that has the focus, or -1 while the focus is on the tiles.</summary>
    public int TopIconFocusedIndexForTests => _zone == Zone.Top ? _topIndex : -1;

    /// <summary>For tests: where the facts panel is, in window coordinates.</summary>
    public Avalonia.Rect InfoPanelBoundsForTests => _infoPanel.IsVisible && _infoPanel.TranslatePoint(new Point(0, 0), this) is { } p ? new Avalonia.Rect(p, _infoPanel.Bounds.Size) : default;

    /// <summary>For tests: the box round the round system icons (window coordinates).</summary>
    public Avalonia.Rect TopIconsBoundsForTests
    {
        get
        {
            var shown = _topControls.Where((c, i) => c.IsVisible && !_topItems[i].IsCorner).ToList();
            if (shown.Count == 0)
                return default;
            var top = shown.Min(c => c.TranslatePoint(new Point(0, 0), this)?.Y ?? double.MaxValue);
            return new Avalonia.Rect(0, top, Bounds.Width, shown[0].Bounds.Height);
        }
    }

    /// <summary>For tests: the facts are drawn in the theme's ink (not white over a light page).</summary>
    public bool InfoPanelInkIsReadableForTests => _infoTitle.Foreground is SolidColorBrush b && b.Color == ((SolidColorBrush)TextBrush).Color;

    private Point? _mosaicFacts;             // Xbox One: where the facts of the focused game start (under its tile), set by the layout
    private Point? _nintendoFacts;          // where the facts of the focused game start (under its tile), set by the Nintendo layout

    private bool IsNintendo => Style is MenuStyleMode.NintendoSwitch or MenuStyleMode.NintendoSwitch2;
    private bool HasTopMenu => _look.Family is Family.Row or Family.Mosaic or Family.Blades or Family.Bar;

    public MenuStyleMode Style { get; }

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;
    /// <summary>Xbox One only: the Settings button opens the quick settings page instead of the full Settings; the bell opens the notifications; a Store game opens its own detail page.</summary>
    public event Action? QuickSettingsRequested;
    public event Action? NotificationsRequested;
    public event Action<MenuNode>? DetailRequested;
    private bool XboxOneThemed => Style == MenuStyleMode.XboxOne;
    /// <summary>The themes whose Settings, Notifications, Store detail and running marks are their own pages (Xbox One, PlayStation 4).</summary>
    private bool ThemedPages => Style is MenuStyleMode.XboxOne or MenuStyleMode.PlayStation4 or MenuStyleMode.Xbox360 or MenuStyleMode.PlayStation3 or MenuStyleMode.NintendoSwitch2 or MenuStyleMode.NintendoSwitch;

    /// <summary>What the Settings button does: the quick settings in the Xbox One theme (the menu stays behind them), the full Settings elsewhere.</summary>
    private void OpenSettings()
    {
        PlayClick();
        if (ThemedPages && QuickSettingsRequested is not null)
            QuickSettingsRequested.Invoke();
        else
            AnimatedClose(() => SettingsRequested?.Invoke());
    }
    public event Action<MenuNode>? NodeOptionsRequested;
    /// <summary>X / F3 on a game: its "Read more" page.</summary>
    public event Action<MenuNode>? ReadMoreRequested;
    /// <summary>A link on the Read more sheet was chosen (the game's page, a shop, a similar game).</summary>
    public event Action<string>? ReadMoreLinkChosen;
    /// <summary>Y / F5 inside the Store: reload its prices, lists, covers and game information.</summary>
    public event Action? StoreRefreshRequested;
    private ReadMoreSheet? _readMore;
    public bool InfoPanelVisible => _infoPanel.IsVisible;
    public string? InfoPanelText => _infoPanel.IsVisible ? string.Join("\n", new[] { _infoTitle.Text, _infoHead.Text, _infoDetail.Text, _infoSummary.Text }.Where(t => !string.IsNullOrEmpty(t))) : null;
    public bool ReadMoreVisible => _readMore is { IsVisible: true };
    public ReadMoreSheet? ReadMoreSheetControl => _readMore;
    private InputHintsBar? _hintsBar;
    private readonly Border _infoPanel = new() { IsVisible = false, IsHitTestVisible = false, CornerRadius = new CornerRadius(14), Padding = new Thickness(20, 14), MaxWidth = 620, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock _infoTitle = new() { FontSize = 24, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _infoHead = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _infoDetail = new() { FontSize = 15, Opacity = 0.85, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _infoSummary = new() { FontSize = 14, Opacity = 0.8, TextWrapping = TextWrapping.Wrap, MaxLines = 4, TextTrimming = TextTrimming.CharacterEllipsis };
    /// <summary>A web address was chosen and the built-in browser is on: it opens as a page over this menu (no second window).</summary>
    public event Action<string>? BrowserRequested;

    private readonly Border _browserLayer = new() { IsVisible = false };
    public bool BrowserVisible => _browserLayer.IsVisible;

    public void ShowBrowser(BrowserView view)
    {
        // "Inside the menu": the browser is a framed card in the centre of the menu, in the theme's colours; the menu stays dimmed behind it
        if (_vm?.Settings.BrowserMode == BrowserMode.InMenu)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(16), ClipToBounds = true, BorderThickness = new Thickness(2),
                BoxShadow = new BoxShadows(new BoxShadow { Blur = 40, Color = Color.FromArgb(150, 0, 0, 0), OffsetY = 10 }),
                Child = view
            };
            card.Bind(Border.BackgroundProperty, this.GetResourceObservable("ThemeSurfaceBrush"));
            card.Bind(Border.BorderBrushProperty, this.GetResourceObservable("ThemeAccentBrush"));
            var frame = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("0.07*,0.86*,0.07*"),
                RowDefinitions = new RowDefinitions("0.08*,0.84*,0.08*")
            };
            Grid.SetColumn(card, 1);
            Grid.SetRow(card, 1);
            frame.Children.Add(card);
            _browserLayer.Margin = default;
            _browserLayer.CornerRadius = default;
            _browserLayer.Background = new SolidColorBrush(Color.FromArgb(170, 0, 0, 0));
            _browserLayer.Child = frame;
            _browserLayer.IsVisible = true;
            return;
        }

        _browserLayer.Margin = default;
        _browserLayer.CornerRadius = default;
        _browserLayer.Bind(Border.BackgroundProperty, this.GetResourceObservable("ThemeSurfaceBrush"));
        _browserLayer.Child = view;
        _browserLayer.IsVisible = true;
    }

    public void HideBrowser()
    {
        _browserLayer.IsVisible = false;
        _browserLayer.Child = null;
        _browserLayer.Margin = default;
        _browserLayer.Bind(Border.BackgroundProperty, this.GetResourceObservable("ThemeSurfaceBrush"));
        Focus();
    }

    /// <summary>The item the focus is on (a tile or card), or null on the round buttons.</summary>
    public MenuNode? FocusedNode()
    {
        if (_zone == Zone.Top)
            return null;
        if (_zone == Zone.Content || _look.Family == Family.Bar)        // the XMB list runs down from the category without leaving the bar
        {
            var items = ChildrenOfCurrent();
            if (items.Count > 0)
                return items[Math.Clamp(_cIndex, 0, items.Count - 1)];
        }

        return CurrentNav;
    }

    /// <summary>X / F3: asks for the "Read more" page of the focused item; false (nothing happens) unless it is a game.</summary>
    public bool RequestReadMore()
    {
        if (ReadMoreVisible)
        {
            HideReadMore();                         // X / F3 again closes the page
            return true;
        }

        if (FocusedNode() is not { } node || !GameInfoDisplay.IsGame(node))
            return false;
        PlayClick();
        ReadMoreRequested?.Invoke(node);
        return true;
    }

    private ReadMoreSheet EnsureReadMore()
    {
        if (_readMore is not null)
            return _readMore;
        var sheet = new ReadMoreSheet(Parse(_p.BackgroundBottom, Colors.Black), Parse(_p.Text, Colors.White), Parse(_p.Accent, Colors.White));
        sheet.LinkChosen += url => { HideReadMore(); ReadMoreLinkChosen?.Invoke(url); };
        sheet.CloseRequested += HideReadMore;
        _readMore = sheet;
        _layers.Children.Add(sheet);
        return sheet;
    }

    /// <summary>Opens the Read more sheet at the bottom of the screen (beside the sidebar of the launcher styles) with a loading ring.</summary>
    public void ShowReadMoreLoading(string name, GameInfo? info = null)
    {
        var sheet = EnsureReadMore();
        var left = _look.Family == Family.Sidebar ? _look.SidebarWidth + 20 : 20;
        sheet.Margin = new Thickness(left, 0, 20, 58);
        sheet.Height = Math.Max(300, Bounds.Height * 0.52);
        sheet.ShowLoading(name, info);
        _infoPanel.IsVisible = false;
        sheet.IsVisible = true;
        _ = SlideReadMoreAsync(sheet);
    }

    private async Task SlideReadMoreAsync(ReadMoreSheet sheet)
    {
        if (_vm?.Settings.ReduceAnimation == true)
            return;
        var h = sheet.Height;
        for (var i = 8; i >= 0; i--)
        {
            sheet.RenderTransform = new TranslateTransform(0, h * i * i / 64.0);
            await Task.Delay(14);
        }

        sheet.RenderTransform = null;
    }

    public void ShowReadMoreDetails(RadialLauncher.Core.Services.GameDetails details) => _readMore?.ShowDetails(details);
    public void ShowReadMoreMessage(string name, string message) => _readMore?.ShowMessage(name, message);

    public void HideReadMore()
    {
        if (_readMore is null || !_readMore.IsVisible)
            return;
        _readMore.IsVisible = false;
        UpdateInfoPanel();
        Focus();
    }

    /// <summary>Keys while the Read more sheet is open: Up/Down read and select, Enter opens the link, Back / Close / X / F3 closes.</summary>
    private bool HandleReadMoreKey(KeyEventArgs e)
    {
        if (_readMore is not { IsVisible: true } sheet)
            return false;
        var action = MenuNavigationKeyHelper.ResolveAction(e.Key, e.KeyModifiers, _vm?.Settings);
        if (e.Key == Key.PageDown) sheet.Move(1, 320);
        else if (e.Key == Key.PageUp) sheet.Move(-1, 320);
        else if (action == MenuNavAction.Down) sheet.Move(1);
        else if (action == MenuNavAction.Up) sheet.Move(-1);
        else if (action == MenuNavAction.Confirm) sheet.Activate();
        else if (e.Key is Key.Escape or Key.F3 || action is MenuNavAction.Back or MenuNavAction.Close) HideReadMore();
        return true;                                // nothing else moves behind the sheet
    }

    /// <summary>True while the focus is inside the Store (its folder or anything in it).</summary>
    public bool InStoreSection => !ReadMoreVisible && (FocusedNode()?.StoreSection == true || CurrentNav?.StoreSection == true);

    /// <summary>Y / F5: refresh the Store. False (nothing happens) outside the Store.</summary>
    public bool RequestStoreRefresh()
    {
        if (!InStoreSection)
            return false;
        PlayClick();
        StoreRefreshRequested?.Invoke();
        return true;
    }

    private void UpdateReadMoreHint()
    {
        if (_hintsBar is null)
            return;
        _hintsBar.ShowReadMoreHint = FocusedNode() is { } n && GameInfoDisplay.IsGame(n);
        _hintsBar.ShowRefreshHint = InStoreSection;
        UpdateInfoPanel();
    }

    /// <summary>
    /// Xbox One shows a game's facts only inside the folder the game lives in (a game is a tile of the main row there), under that tile - not on the home
    /// screen, not on a parent folder and not for the cards of a folder's contents.
    /// </summary>
    private bool XboxOneFactsHere => _vm is { CanGoBack: true } && _zone == Zone.Nav;

    /// <summary>Styles that already write a game's facts beside its tile (PS5, PS3, Steam).</summary>
    private bool StyleShowsFactsItself => Style is MenuStyleMode.PlayStation5 or MenuStyleMode.PlayStation3 or MenuStyleMode.SteamBigPicture;

    /// <summary>The RAWG facts of the focused game (year, genres, developer, Metacritic, rating, time to beat, a short description) on the screen
    /// itself - not only in a tooltip: bottom right, or top right in Xbox One whose tile row runs along the bottom.</summary>
    private void UpdateInfoPanel()
    {
        var node = ReadMoreVisible || StyleShowsFactsItself || (Style == MenuStyleMode.PlayStation4 && _zone == Zone.Content) || (Style == MenuStyleMode.XboxOne && !XboxOneFactsHere) ? null : FocusedNode();        // PlayStation 4: no facts over a folder's contents
        var head = node is null ? null : GameInfoDisplay.Headline(node);
        var detail = node is null ? null : GameInfoDisplay.Detail(node);
        var summary = node is null ? null : GameInfoDisplay.Summary(node);
        if (node is null || !GameInfoDisplay.IsGame(node) || (head is null && detail is null && summary is null))
        {
            _infoPanel.IsVisible = false;
            return;
        }

        _infoTitle.Text = node.Name;
        _infoHead.Text = head ?? string.Empty;
        _infoHead.IsVisible = head is not null;
        _infoDetail.Text = detail ?? string.Empty;
        _infoDetail.IsVisible = detail is not null;
        _infoSummary.Text = summary ?? string.Empty;
        _infoSummary.IsVisible = summary is not null;
        // white text only: no panel, no frame; a soft dark shadow keeps it readable over the picture behind
        _infoTitle.Foreground = _infoHead.Foreground = _infoDetail.Foreground = _infoSummary.Foreground = IsNintendo ? TextBrush : Brushes.White;       // Nintendo: the ink of the light or dark theme (never white on white)
        _infoDetail.Opacity = 0.92;
        _infoSummary.Opacity = 0.85;
        _infoPanel.Background = Brushes.Transparent;
        _infoPanel.BorderThickness = new Thickness(0);
        _infoPanel.CornerRadius = new CornerRadius(0);
        _infoPanel.Padding = new Thickness(0);
        if (_infoPanel.Child is Control plain && IsNintendo)
            plain.Effect = null;                                             // flat look: no shadow behind the text
        else if (_infoPanel.Child is Control content && content.Effect is null)
            content.Effect = new DropShadowEffect { BlurRadius = 10, OffsetX = 0, OffsetY = 1, Color = Colors.Black, Opacity = 0.95 };
        var left = _look.Family == Family.Sidebar ? _look.SidebarWidth + 44 : 44;
        _infoPanel.Width = Math.Clamp(Bounds.Width * 0.30, 340, 520);
        _infoPanel.HorizontalAlignment = HorizontalAlignment.Left;
        _infoPanel.VerticalAlignment = Style == MenuStyleMode.XboxOne ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        _infoPanel.Margin = Style == MenuStyleMode.XboxOne ? new Thickness(left, 110, 0, 0) : new Thickness(left, 0, 0, 140);
        if (Style == MenuStyleMode.PlayStation4)
        {
            PlaceInfoUnderCaption();                                         // under the name of the focused tile, clear of the hint bar and the folder row
            DispatcherTimer.RunOnce(PlaceInfoUnderCaption, TimeSpan.FromMilliseconds(320));
        }
        else if (Style is MenuStyleMode.Xbox360 or MenuStyleMode.BattleNet || IsNintendo)
        {
            if (IsNintendo)
            {
                _infoSummary.MaxLines = 2;
                _infoSummary.TextTrimming = TextTrimming.CharacterEllipsis;
                _infoDetail.MaxLines = 2;
                _infoDetail.TextTrimming = TextTrimming.CharacterEllipsis;
            }

            PlaceInfoUnderTile();                                            // under the focused tile, clear of the hint bar
            DispatcherTimer.RunOnce(PlaceInfoUnderTile, TimeSpan.FromMilliseconds(320));
        }
        else if (Style == MenuStyleMode.XboxOne)
        {
            PlaceInfoBesideTile();                                           // right next to the focused tile's logo ...
            DispatcherTimer.RunOnce(PlaceInfoBesideTile, TimeSpan.FromMilliseconds(320));      // ... and again when the row has finished sliding
        }

        _infoPanel.IsVisible = true;
    }

    /// <summary>PlayStation 4: the facts sit under the name of the focused tile (left aligned with it), in the free space above the folder row.</summary>
    private void PlaceInfoUnderCaption()
    {
        if (!_infoPanel.IsVisible || _caption is null)
            return;
        var x = Canvas.GetLeft(_caption);
        var y = Canvas.GetTop(_caption);
        if (double.IsNaN(x) || double.IsNaN(y))
            return;
        _infoPanel.HorizontalAlignment = HorizontalAlignment.Left;
        _infoPanel.VerticalAlignment = VerticalAlignment.Top;
        _infoPanel.Width = Math.Clamp(Bounds.Width * 0.34, 340, 560);
        _infoPanel.Margin = new Thickness(Math.Max(20, x), y + (_caption.FontSize * 1.9), 0, 0);
    }

    /// <summary>Xbox 360: the facts sit under the focused tile, left aligned with it, and never reach down to the hint bar.</summary>
    /// <summary>Where a control of the stage starts, in stage coordinates, from the Canvas positions the layout has just set (tiles of a scrolling grid sit in a canvas of their own).</summary>
    private Point StagePoint(Control c)
    {
        double x = 0, y = 0;
        for (Avalonia.StyledElement? e = c; e is Control ctl && !ReferenceEquals(ctl, _stage); e = e.Parent)
        {
            var l = Canvas.GetLeft(ctl);
            var t = Canvas.GetTop(ctl);
            x += double.IsNaN(l) ? 0 : l;
            y += double.IsNaN(t) ? 0 : t;
        }

        return new Point(x, y);
    }

    private void PlaceInfoUnderTile()
    {
        if (IsNintendo && _infoPanel.IsVisible && _nintendoFacts is { } at)
        {
            // Nintendo: the layout told where the focused tile ends, so this does not wait for the tile to be measured
            var wide = Math.Clamp(W * 0.5, 420, 900);
            _infoPanel.Width = wide;
            _infoPanel.HorizontalAlignment = HorizontalAlignment.Left;
            _infoPanel.VerticalAlignment = VerticalAlignment.Top;
            _infoPanel.Margin = new Thickness(Math.Max(20, at.X), at.Y, 0, 0);
            return;
        }

        if (Style == MenuStyleMode.Xbox360 && _infoPanel.IsVisible && _zone == Zone.Content && _cIndex >= 0 && _cIndex < _content.Count && _content[_cIndex] is Control card)
        {
            // Xbox 360: the facts stand to the right of the focused tile of the grid, level with its top (the free space of the screen), never over other tiles
            var origin = StagePoint(card);
            var left = origin.X;
            var cardTop = origin.Y;
            var cardW = double.IsNaN(card.Width) ? card.Bounds.Width : card.Width;
            if (!double.IsNaN(left) && !double.IsNaN(cardTop))
            {
                var sx = left + cardW + 28;
                var sw = Math.Clamp(W - sx - 40, 300, 720);
                if (sw >= 300 && sx + sw <= W - 20)
                {
                    _infoPanel.Width = sw;
                    _infoPanel.HorizontalAlignment = HorizontalAlignment.Left;
                    _infoPanel.VerticalAlignment = VerticalAlignment.Top;
                    _infoPanel.Margin = new Thickness(sx, Math.Max(20, cardTop), 0, 0);
                    FitInfoPanel(sw, (H - 110) - Math.Max(20, cardTop));
                    return;
                }
            }
        }

        if (Style == MenuStyleMode.BattleNet && _infoPanel.IsVisible && _content.Count > 0 && _content[Math.Clamp(_cIndex, 0, _content.Count - 1)] is Control first)
        {
            // Battle.net: the apps lie along the bottom-left under the big picture: the facts stand to the right of that strip, level with it
            var stripRight = _content.Where(c => c.IsVisible).Select(c => StagePoint(c).X + (double.IsNaN(c.Width) ? c.Bounds.Width : c.Width)).DefaultIfEmpty(0).Max();
            var bx = stripRight + 40;
            var bw = Math.Clamp(W - bx - 40, 360, 800);
            if (bx + bw <= W - 20)
            {
                // bottom aligned with the strip of apps (which ends a little above the hint bar)
                _infoPanel.Width = bw;
                _infoPanel.HorizontalAlignment = HorizontalAlignment.Left;
                _infoPanel.VerticalAlignment = VerticalAlignment.Bottom;
                _infoPanel.Margin = new Thickness(bx, 0, 0, H * 0.078);
                FitInfoPanel(bw, H * 0.2);
                return;
            }
        }

        if (!_infoPanel.IsVisible || _index < 0 || _index >= _tiles.Count || _tiles[_index] is not { IsVisible: true } tile)
            return;
        var bottomLeft = tile.TranslatePoint(new Point(0, tile.Bounds.Height), _layers);
        if (bottomLeft is null)
            return;
        var width = IsNintendo ? Math.Clamp(Bounds.Width * 0.5, 420, 900) : Math.Clamp(Bounds.Width * 0.34, 340, 560);
        _infoPanel.Width = width;
        _infoPanel.Measure(new Size(width, Bounds.Height));
        var height = _infoPanel.DesiredSize.Height;
        var y = bottomLeft.Value.Y + 24;
        var limit = IsNintendo ? (Bounds.Height * 0.80) - 60 : Bounds.Height - 150;      // the hint bar (the round icons on Nintendo) is below this line
        if (y + height > limit)
            y = Math.Max(20, limit - height);
        _infoPanel.HorizontalAlignment = HorizontalAlignment.Left;
        _infoPanel.VerticalAlignment = VerticalAlignment.Top;
        _infoPanel.Margin = new Thickness(Math.Max(20, bottomLeft.Value.X), y, 0, 0);
    }

    /// <summary>Xbox One: the facts stand to the right of the focused tile, level with its top, a short way from it.</summary>
    private void PlaceInfoBesideTile()
    {
        // Xbox One: right of the focused (enlarged) tile, level with its top (the layout says where the tile is); nothing lies there inside a folder
        if (!_infoPanel.IsVisible || _mosaicFacts is not { } at)
            return;
        var x = at.X;
        var width = Math.Clamp(W - x - 40, 300, 820);
        if (x + width > W - 20)
            x = Math.Max(20, W - 20 - width);
        var top = Math.Max(20, at.Y);
        _infoPanel.Width = width;
        _infoPanel.HorizontalAlignment = HorizontalAlignment.Left;
        _infoPanel.VerticalAlignment = VerticalAlignment.Top;
        _infoPanel.Margin = new Thickness(x, top, 0, 0);
        FitInfoPanel(width, (H - 110) - top);               // the description is cut to what fits above the hint bar
    }

    /// <summary>Shortens the description (then the details) of the facts panel until it is no taller than <paramref name="maxHeight"/>; the headline always stays.</summary>
    private void FitInfoPanel(double width, double maxHeight)
    {
        _infoSummary.TextTrimming = TextTrimming.CharacterEllipsis;
        _infoDetail.TextTrimming = TextTrimming.CharacterEllipsis;
        var hadSummary = !string.IsNullOrEmpty(_infoSummary.Text);
        foreach (var (summaryLines, detailLines) in new[] { (3, 2), (2, 2), (1, 2), (0, 2), (0, 1), (0, 0) })
        {
            _infoSummary.MaxLines = summaryLines;
            _infoSummary.IsVisible = hadSummary && summaryLines > 0;
            _infoDetail.MaxLines = detailLines;
            _infoDetail.IsVisible = detailLines > 0 && !string.IsNullOrEmpty(_infoDetail.Text);
            _infoPanel.Measure(new Size(width, double.PositiveInfinity));
            // DesiredSize includes the panel's own margin (its place on the screen): only the text counts
            if (_infoPanel.DesiredSize.Height - _infoPanel.Margin.Top - _infoPanel.Margin.Bottom <= maxHeight)
                return;
        }
    }

    /// <summary>Start / Menu key: asks for the small options menu of the focused item. False when nothing is focused.</summary>
    public bool RequestNodeOptions()
    {
        if (ReadMoreVisible)
            return true;                            // the Read more page has the buttons
        if (FocusedNode() is not { } node)
            return false;
        PlayClick();
        NodeOptionsRequested?.Invoke(node);
        return true;
    }


    public ConsoleMenuWindow(RadialMenuViewModel viewModel, MenuStyleMode style, ISoundFeedbackService? soundFeedback = null)
    {
        _vm = viewModel;
        Style = style;
        _look = LookOf(style);
        _soundFeedback = soundFeedback;

        Title = $"RadialLauncher — {ConsoleStyles.DisplayName(style)}";
        // the same font as the theme's own quick settings (the clock and date included: they are text in this window)
        if (style == MenuStyleMode.XboxOne)
            FontFamily = new FontFamily(RadialLauncher.App.Views.XboxOne.XboxOneTokens.FontFamilyName);
        else if (style == MenuStyleMode.PlayStation4)
            FontFamily = new FontFamily(RadialLauncher.App.Views.PS4.Ps4Tokens.FontFamilyName);
        else if (style == MenuStyleMode.Xbox360)
            FontFamily = new FontFamily(RadialLauncher.App.Views.Xbox360.Xbox360Tokens.FontFamilyName);
        else if (style == MenuStyleMode.PlayStation3)
            FontFamily = new FontFamily(RadialLauncher.App.Views.Ps3.Ps3Tokens.FontFamilyName);
        else if (style is MenuStyleMode.NintendoSwitch2 or MenuStyleMode.NintendoSwitch)
            FontFamily = new FontFamily(RadialLauncher.App.Views.Switch2.Switch2Tokens.FontFamilyName);
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        ExtendClientAreaTitleBarHeightHint = -1;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        Focusable = true;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _backButton = HeaderButton("ui:chevron_left", () => { PlayClick(); _vm.GoBack(); });
        var manage = HeaderButton("builtin:apps", () => { PlayClick(); AnimatedClose(() => ManageRequested?.Invoke()); });
        var settings = HeaderButton("builtin:settings", OpenSettings);
        // Manage, Settings, then Task manager and Power (there is no Close button: Esc / B closes the menu)
        _headerButtons = new List<Button> { manage, settings };
        foreach (var kind in VisibleHeaderActions())
            _headerButtons.Add(HeaderActionButton(kind));

        _clockBadge.Padding = new Thickness(14, 6);
        _clockBadge.CornerRadius = new CornerRadius(14);
        _clockBadge.Child = _clockText;

        var titleBlock = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { _title, _breadcrumb } };
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { _backButton, _cornerSpacer, _brand, titleBlock } };
        _leftCluster = left;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { _clockBadge } };
        foreach (var hb in _headerButtons)
            buttons.Children.Add(hb);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(_look.Family == Family.Sidebar ? _look.SidebarWidth + 44 : 44, 22, 44, 0), VerticalAlignment = VerticalAlignment.Top };
        _headerRight = buttons;
        Grid.SetColumn(buttons, 1);
        header.Children.Add(left);
        header.Children.Add(buttons);

        var hints = new InputHintsBar { Margin = new Thickness(44, 0, 44, 18), VerticalAlignment = VerticalAlignment.Bottom, ShowOptionsHint = true };
        _hintsBar = hints;
        _infoPanel.Child = new StackPanel { Spacing = 4, Children = { _infoTitle, _infoHead, _infoDetail, _infoSummary } };

        _layers.Children.Add(_bg);
        foreach (var img in new[] { _backA, _backB })
        {
            img.Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(520), Easing = new CubicEaseOut() } };
            _layers.Children.Add(img);
        }
        _backShade.Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(520) } };
        _backShade.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0.4, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 0.6, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(215, 0, 0, 0), 0), new GradientStop(Color.FromArgb(70, 0, 0, 0), 0.65), new GradientStop(Color.FromArgb(120, 0, 0, 0), 1) }
        };
        _layers.Children.Add(_backShade);
        _layers.Children.Add(_decor);
        _layers.Children.Add(_stage);
        _layers.Children.Add(header);
        _layers.Children.Add(hints);
        _layers.Children.Add(_infoPanel);
        _browserLayer.Bind(Border.BackgroundProperty, this.GetResourceObservable("ThemeSurfaceBrush"));
        _layers.Children.Add(_browserLayer);          // the built-in browser covers the menu while it is open
        Content = _layers;

        AddHandler(KeyDownEvent, OnWindowKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _stage.SizeChanged += (_, _) =>
        {
            LayoutDecor();
            Layout(animate: false);
        };
        PointerWheelChanged += (_, e) =>
        {
            if (Math.Abs(e.Delta.Y) > 0.01 || Math.Abs(e.Delta.X) > 0.01)
            {
                Dir(e.Delta.Y + e.Delta.X < 0 ? MenuNavAction.Right : MenuNavAction.Left);
                e.Handled = true;
            }
        };
    }

    // ── show / palette ───────────────────────────────────────────────────────

    public void PrepareAndShow()
    {
        _isClosing = false;
        if (_vm is null)
            return;

        if (!_vm.Settings.RememberLastFolder)
            _vm.ResetToRoot();

        WindowFocusHelper.PositionFullScreen(this, _vm.Settings);
        UiScale.Apply(this, _vm.Settings);
        ApplyPalette();
        _clockTimer?.Stop();
        _clockTimer = MenuClockHelper.AttachClock(_clockText, _clockBadge, _vm.Settings.ShowDateAndTime, _vm.Settings.ClockScalePercent, 18.0, format: _vm.Settings.ClockFormat);

        _lastDepth = -1;
        _stage.Opacity = 1;
        _stage.RenderTransform = null;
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

        var def = ConsoleStyles.Default(Style);
        _p = _vm.Settings.ConsoleStyleFor(Style);
        var top = Parse(_p.BackgroundTop, Parse(def.BackgroundTop, Colors.Black));
        var bottom = Parse(_p.BackgroundBottom, Parse(def.BackgroundBottom, Colors.Black));
        var accent = Parse(_p.Accent, Parse(def.Accent, Colors.White));
        var card = Parse(_p.Card, Parse(def.Card, Colors.Gray));
        var text = Parse(_p.Text, Parse(def.Text, Colors.White));
        if (IsNintendo)
        {
            // light or dark (the Dark / Light setting, or the ink that suits a colour preset)
            var sw = ProfilePalette.For(_vm.Settings, Style);
            (top, bottom, accent, card, text) = (sw.Top, sw.Bottom, sw.Accent, sw.Card, sw.Text);
        }

        var opacity = Math.Clamp(_vm.Settings.OpacityPercent / 100.0, 0.3, 1.0);
        Color WithAlpha(Color c) => Color.FromArgb((byte)Math.Round(c.A * opacity), c.R, c.G, c.B);
        _bg.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(WithAlpha(top), 0), new GradientStop(WithAlpha(bottom), 1) }
        };

        Color Alpha(Color c, double a) => Color.FromArgb((byte)Math.Round(255 * a), c.R, c.G, c.B);
        void Set(string key, Color c)
        {
            _layers.Resources[key + "Brush"] = new SolidColorBrush(c);
            _layers.Resources[key + "Color"] = c;
        }

        Set("ThemeAccent", accent);
        Set("ThemeText", text);
        Set("ThemeCard", card);
        Set("ThemeSurface", Alpha(top, 0.92));
        Set("ThemeMutedText", Alpha(text, 0.7));
        Set("ThemeBorder", Alpha(text, 0.35));

        Foreground = new SolidColorBrush(text);
        _title.Foreground = new SolidColorBrush(text);
        _clockText.Foreground = new SolidColorBrush(text);
        _clockBadge.Background = new SolidColorBrush(Alpha(card.A == 255 ? card : text, card.A == 255 ? 1 : 0.18));
        if (_look.Family == Family.Bar)
        {
            // PS3 clock box: a thin outlined, see-through panel.
            _clockBadge.Background = new SolidColorBrush(Alpha(text, 0.1));
            _clockBadge.BorderBrush = new SolidColorBrush(Alpha(text, 0.45));
            _clockBadge.BorderThickness = new Thickness(1);
            _clockBadge.CornerRadius = new CornerRadius(2);
        }
        else if (_look.Family is Family.Row or Family.Mosaic or Family.Blades)
        {
            _clockBadge.Background = Brushes.Transparent;
        }
        _brand.Foreground = new SolidColorBrush(accent);
        _brand.FontSize = 18;
        _brand.Text = _look.Brand;
        _brand.IsVisible = false;           // the launcher's name is not written in front of the menu title
        _title.FontSize = Style == MenuStyleMode.PlayStation5 ? 30 : 24;
    }

    private IBrush Accent => new SolidColorBrush(AccentColor);
    private IBrush TextBrush => new SolidColorBrush(IsNintendo && _vm is not null ? ProfilePalette.For(_vm.Settings, Style).Text : Parse(_p.Text, Colors.White));
    private IBrush CardBrush => new SolidColorBrush(IsNintendo && _vm is not null ? ProfilePalette.For(_vm.Settings, Style).Card : Parse(_p.Card, Colors.Gray));
    private Color AccentColor => IsNintendo && _vm is not null ? ProfilePalette.For(_vm.Settings, Style).Accent : Parse(_p.Accent, Colors.White);
    private double Radius => Math.Clamp(_p.CornerRadiusPx, 0, 40);
    private int Tile => Style == MenuStyleMode.PlayStation4 ? (int)Math.Clamp(_p.TileSizePx * 1.55, 100, 400) : Math.Clamp(_p.TileSizePx, 72, 280);        // PlayStation 4: bigger tiles
    private double W => _stage.Bounds.Width > 10 ? _stage.Bounds.Width : Math.Max(800, ClientSize.Width);
    private double H => _stage.Bounds.Height > 10 ? _stage.Bounds.Height : Math.Max(600, ClientSize.Height);

    private IEnumerable<HeaderActionKind> VisibleHeaderActions()
    {
        var settings = _vm?.Settings;
        // the Profile button is not here: it sits in the top-left corner of every menu except Radial and Dock
        return settings is null ? Enumerable.Empty<HeaderActionKind>() : HeaderActions.All.Where(k => k != HeaderActionKind.Profile && HeaderActions.Visible(settings, Style, k)).ToList();
    }

    private StackPanel? _leftCluster;
    private readonly Border _cornerSpacer = new() { Width = 0, Height = 1 };

    private bool ProfileVisible => _vm?.Settings is { } s && HeaderActions.Visible(s, Style, HeaderActionKind.Profile);

    /// <summary>Task manager / Profile / Power: next to Manage and Settings.</summary>
    private Button HeaderActionButton(HeaderActionKind kind)
    {
        var b = HeaderButton(HeaderActions.Icon(kind), () => { PlayClick(); HeaderActions.Invoke?.Invoke(kind); });
        if (kind == HeaderActionKind.Profile && HeaderActions.Avatar?.Invoke() is { } picture)
            b.Content = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), ClipToBounds = true, Child = new Image { Source = picture, Stretch = Stretch.UniformToFill } };
        ToolTip.SetTip(b, HeaderActions.Title(kind));
        return b;
    }

    private Button HeaderButton(string iconKey, Action click)
    {
        var b = new Button
        {
            Content = new PathIcon { Data = BuiltInIcons.GetGeometry(iconKey), Width = 16, Height = 16 },
            MinWidth = 44,
            MinHeight = 44,
            CornerRadius = new CornerRadius(22),
            Focusable = false,
            Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255))
        };
        b.Click += (_, _) => click();
        return b;
    }

    // ── decoration (full-bleed, behind everything) ───────────────────────────

    private readonly List<Avalonia.Controls.Shapes.Path> _waves = new();
    private Border? _glow;
    private double _decorW, _decorH;

    private void LayoutDecor()
    {
        var w = _stage.Bounds.Width;
        var h = _stage.Bounds.Height;
        if (w < 10 || h < 10 || (Math.Abs(w - _decorW) < 1 && Math.Abs(h - _decorH) < 1 && _decor.Children.Count > 0))
            return;

        _decorW = w;
        _decorH = h;
        _decor.Children.Clear();
        _waves.Clear();

        Avalonia.Controls.Shapes.Path Band(IBrush fill, Func<StreamGeometryContext, Task>? _ = null) =>
            new() { Fill = fill, IsHitTestVisible = false, Stretch = Stretch.None };

        switch (Style)
        {
            case MenuStyleMode.PlayStation3:
            {
                // XMB silk: several translucent ribbons that cross the lower half of the screen.
                for (var i = 0; i < 5; i++)
                {
                    var baseY = h * (0.58 + (i * 0.055));
                    var amp = h * (0.05 + (i * 0.008));
                    var thick = h * (0.05 - (i * 0.006));
                    var g = new StreamGeometry();
                    using (var ctx = g.Open())
                    {
                        ctx.BeginFigure(new Point(0, baseY), true);
                        for (double x = 0; x <= w; x += 24)
                            ctx.LineTo(new Point(x, baseY + (Math.Sin((x / w * Math.PI * 1.6) + (i * 0.9)) * amp) - (Math.Sin((x / w) * Math.PI) * thick)));
                        for (double x = w; x >= 0; x -= 24)
                            ctx.LineTo(new Point(x, baseY + (Math.Sin((x / w * Math.PI * 1.6) + (i * 0.9)) * amp) + (Math.Sin((x / w) * Math.PI) * thick * 0.4)));
                        ctx.EndFigure(true);
                    }

                    var brush = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(0, 255, 255, 255), 0),
                            new GradientStop(Color.FromArgb((byte)(55 - (i * 7)), 255, 255, 255), 0.45),
                            new GradientStop(Color.FromArgb((byte)(30 - (i * 4)), 255, 255, 255), 0.8),
                            new GradientStop(Color.FromArgb(0, 255, 255, 255), 1)
                        }
                    };
                    var path = new Avalonia.Controls.Shapes.Path { Data = g, Fill = brush, IsHitTestVisible = false };
                    _waves.Add(path);
                    _decor.Children.Add(path);
                }
                break;
            }

            case MenuStyleMode.PlayStation5:
            {
                // Soft light behind the home screen so it is not a flat dark slab.
                _decor.Children.Add(new Border
                {
                    Width = w,
                    Height = h,
                    IsHitTestVisible = false,
                    Background = new RadialGradientBrush
                    {
                        Center = new RelativePoint(0.28, 0.12, RelativeUnit.Relative),
                        GradientOrigin = new RelativePoint(0.28, 0.12, RelativeUnit.Relative),
                        RadiusX = RelativeScalar.Parse("70%"),
                        RadiusY = RelativeScalar.Parse("80%"),
                        GradientStops = { new GradientStop(Color.FromArgb(95, 120, 170, 255), 0), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) }
                    }
                });
                break;
            }

            case MenuStyleMode.PlayStation4:
            {
                // Big soft swooshes in the lower right, like the PS4 dynamic theme.
                for (var i = 0; i < 3; i++)
                {
                    var g = new StreamGeometry();
                    using (var ctx = g.Open())
                    {
                        var y0 = h * (0.62 + (i * 0.1));
                        ctx.BeginFigure(new Point(w * (0.25 + (i * 0.08)), h), true);
                        ctx.CubicBezierTo(new Point(w * (0.45 + (i * 0.05)), y0 + (h * 0.25)), new Point(w * 0.8, y0 + (h * 0.05)), new Point(w, y0 - (h * 0.2)));
                        ctx.LineTo(new Point(w, h));
                        ctx.EndFigure(true);
                    }
                    _decor.Children.Add(new Avalonia.Controls.Shapes.Path { Data = g, Fill = new SolidColorBrush(Color.FromArgb((byte)(26 - (i * 6)), 120, 190, 255)), IsHitTestVisible = false });
                }
                break;
            }

            case MenuStyleMode.XboxOne:
            {
                // Dark "space" backdrop: a soft glow behind the tiles and a few stars.
                _decor.Children.Add(new Border
                {
                    Width = w,
                    Height = h,
                    IsHitTestVisible = false,
                    Background = new RadialGradientBrush
                    {
                        Center = new RelativePoint(0.5, 0.35, RelativeUnit.Relative),
                        GradientOrigin = new RelativePoint(0.5, 0.35, RelativeUnit.Relative),
                        RadiusX = RelativeScalar.Parse("55%"),
                        RadiusY = RelativeScalar.Parse("65%"),
                        GradientStops = { new GradientStop(Color.FromArgb(70, 120, 160, 210), 0), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) }
                    }
                });
                var rnd = new Random(7);
                for (var i = 0; i < 70; i++)
                {
                    var r = 0.6 + (rnd.NextDouble() * 1.4);
                    var star = new Avalonia.Controls.Shapes.Ellipse { Width = r * 2, Height = r * 2, Fill = new SolidColorBrush(Color.FromArgb((byte)(60 + rnd.Next(150)), 255, 255, 255)), IsHitTestVisible = false };
                    Canvas.SetLeft(star, rnd.NextDouble() * w);
                    Canvas.SetTop(star, rnd.NextDouble() * h * 0.7);
                    _decor.Children.Add(star);
                }
                break;
            }

            case MenuStyleMode.RockstarLauncher:
            {
                // black stage with a tilted yellow slab and a thin yellow line under the header, as on the launcher's banners
                var accent = Color.TryParse(_p.Accent, out var ac) ? ac : Color.Parse("#FCAF17");
                _decor.Children.Add(new Border { Width = w * 0.34, Height = h * 1.6, Background = new SolidColorBrush(Color.FromArgb(26, accent.R, accent.G, accent.B)), RenderTransform = new RotateTransform(14), RenderTransformOrigin = RelativePoint.TopLeft, IsHitTestVisible = false });
                Canvas.SetLeft(_decor.Children[^1], w * 0.72);
                Canvas.SetTop(_decor.Children[^1], -h * 0.2);
                var line = new Border { Width = w, Height = 3, Background = new SolidColorBrush(accent), IsHitTestVisible = false };
                Canvas.SetTop(line, 88);
                _decor.Children.Add(line);
                break;
            }

            case MenuStyleMode.Xbox360:
            {
                // A soft green glow behind the blades, then a dark vignette round the edges.
                _decor.Children.Add(new Border
                {
                    Width = w,
                    Height = h,
                    IsHitTestVisible = false,
                    Background = new RadialGradientBrush
                    {
                        Center = new RelativePoint(0.28, 0.55, RelativeUnit.Relative),
                        GradientOrigin = new RelativePoint(0.28, 0.55, RelativeUnit.Relative),
                        RadiusX = RelativeScalar.Parse("60%"),
                        RadiusY = RelativeScalar.Parse("70%"),
                        GradientStops = { new GradientStop(Color.FromArgb(55, 255, 255, 255), 0), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) }
                    }
                });
                _decor.Children.Add(new Border
                {
                    Width = w,
                    Height = h,
                    IsHitTestVisible = false,
                    Background = new RadialGradientBrush
                    {
                        Center = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                        GradientOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                        RadiusX = RelativeScalar.Parse("75%"),
                        RadiusY = RelativeScalar.Parse("75%"),
                        GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.55), new GradientStop(Color.FromArgb(90, 0, 0, 0), 1) }
                    }
                });
                break;
            }
        }
    }

    // ── building ─────────────────────────────────────────────────────────────

    private void Rebuild()
    {
        if (_vm is null)
            return;

        _runningBadges.Clear();
        var keepIndex = _vm.IsLiveRefresh;
        var (savedIndex, savedC, savedZone) = (_index, _cIndex, _zone);

        _backButton.IsEnabled = _vm.CanGoBack;
        var current = _vm.OpenRingCategories.Count > 0 ? _vm.OpenRingCategories[^1] : null;
        _title.Text = _vm.OpenRingCategories.Count <= 1 || current is null || string.IsNullOrWhiteSpace(current.Name) ? AppStrings.HomeTitle : current.Name;

        _breadcrumb.Children.Clear();
        for (var i = 0; i < _vm.OpenRingCategories.Count; i++)
        {
            var cat = _vm.OpenRingCategories[i];
            if (i > 0)
                _breadcrumb.Children.Add(new TextBlock { Text = "/", Opacity = 0.55, VerticalAlignment = VerticalAlignment.Center, Foreground = TextBrush });
            var btn = new Button
            {
                Content = i == 0 ? AppStrings.HomeTitle : cat.Name,
                Padding = new Thickness(8, 3),
                CornerRadius = new CornerRadius(4),
                FontSize = 12,
                Focusable = false,
                FontWeight = i == _vm.OpenRingCategories.Count - 1 ? FontWeight.SemiBold : FontWeight.Normal,
                Background = Brushes.Transparent,
                Foreground = TextBrush
            };
            btn.Click += (_, _) => { PlayClick(); _vm.NavigateToBreadcrumb(cat); };
            _breadcrumb.Children.Add(btn);
        }

        SlideStageIn();

        _stage.Children.Clear();
        _tiles.Clear();
        _nav.Clear();
        _content.Clear();
        _extras.Clear();
        _rects.Clear();
        _listRows.Clear();
        _topControls.Clear();
        _topItems.Clear();
        _topLabels.Clear();
        _tabStrip = null;
        _side = null;
        _panel = null;
        _caption = null;
        _captionSub = null;
        _rockPlay = null;
        _rockPlayText = null;
        _pill = null;
        _heroKind = _heroTitle = _heroDesc = _heroSummary = null;
        _xmbKey = string.Empty;
        _contentKey = string.Empty;
        _nodes.Clear();
        _nodes.AddRange(_vm.CurrentItems.Where(n => n.IsEnabled).Take(200));
        _index = 0;
        _cIndex = 0;
        _topIndex = 0;
        _zone = Zone.Nav;
        _animate = false;

        foreach (var b in _headerButtons)
            b.IsVisible = false;            // the round buttons of the top row replace them in every style
        _title.IsVisible = _breadcrumb.IsVisible = _look.Family is not (Family.Bar or Family.Blades) && Style is not (MenuStyleMode.PlayStation4 or MenuStyleMode.Xbox360 or MenuStyleMode.NintendoSwitch2 or MenuStyleMode.NintendoSwitch);
        // Back first, then the user's picture; there is no Back button on the Home screen
        _backButton.IsVisible = _vm.CanGoBack && !HasTopMenu;
        _cornerSpacer.Width = (ProfileVisible ? 70 : 0) + (HasTopMenu && _vm.CanGoBack ? 62 : 0);
        BuildTopMenu();

        switch (_look.Family)
        {
            case Family.Row:
            case Family.Mosaic:
            case Family.Bar:
                for (var i = 0; i < _nodes.Count; i++)
                {
                    var tile = _look.Family == Family.Bar ? BuildBarEntry(_nodes[i]) : BuildTile(_nodes[i]);
                    var captured = i;
                    tile.PointerPressed += (_, e) =>
                    {
                        if (!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
                            return;
                        if (captured == _index && _zone != Zone.Top)
                            ActivateCurrent();
                        else
                        {
                            _index = captured;
                            _zone = Zone.Content;
                            _cIndex = 0;
                            PlayHover();
                            Layout(animate: true);
                        }
                    };
                    tile.IsVisible = false;
                    HoverFocus(tile, () => FocusNav(captured));
                    _stage.Children.Add(tile);
                    _tiles.Add(tile);
                }
                break;
            case Family.Blades:
                BuildTabStrip(blade: true);
                break;
            case Family.TopTabs:
                BuildTabStrip(blade: false);
                break;
            case Family.Sidebar:
                BuildSidebar();
                break;
        }

        if (keepIndex)
        {
            _index = Math.Clamp(savedIndex, 0, Math.Max(0, _nodes.Count - 1));
            _cIndex = Math.Max(0, savedC);
            _zone = savedZone;
        }

        Layout(animate: false);
    }

    private void BuildTabStrip(bool blade)
    {
        if (!blade)
            _tabStrip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        for (var i = 0; i < _nodes.Count; i++)
        {
            var metro = Style == MenuStyleMode.Xbox360;      // the 2012 dashboard: big light lower-case names across the top
            var name = blade || metro ? _nodes[i].Name.ToLowerInvariant() : (_look.UpperTabs ? _nodes[i].Name.ToUpperInvariant() : _nodes[i].Name);
            var text = new TextBlock
            {
                Text = name,
                FontSize = blade ? 40 : metro ? Math.Clamp(H * 0.058, 30, 62) : 20,
                FontWeight = blade || metro ? FontWeight.Light : FontWeight.Medium,
                Foreground = TextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var tab = new Border
            {
                Padding = blade ? new Thickness(0) : metro ? new Thickness(18, 4) : new Thickness(14, 8),
                BorderThickness = blade || metro ? new Thickness(0) : new Thickness(0, 0, 0, 3),
                BorderBrush = Brushes.Transparent,
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                IsEnabled = _vm?.IsNodeAvailable(_nodes[i]) ?? true,
                Child = text
            };
            var captured = i;
            tab.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(tab).Properties.IsLeftButtonPressed)
                    return;
                _index = captured;
                _cIndex = 0;
                _zone = Zone.Nav;
                PlayHover();
                Layout(animate: true);
            };
            HoverFocus(tab, () => FocusNav(captured));
            _nav.Add(tab);
            if (blade)
                _stage.Children.Add(tab);
            else
                _tabStrip!.Children.Add(tab);
        }

        if (!blade)
        {
            _tabClip = new Canvas { ClipToBounds = true, Height = 54 };
            _tabClip.Children.Add(_tabStrip!);
            _tabScroll = 0;
            _stage.Children.Add(_tabClip);
        }
    }

    private void BuildSidebar()
    {
        _side = new Border { Width = _look.SidebarWidth, Background = new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)), IsHitTestVisible = true };
        var list = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Top };
        _navList = list;
        _navFirst = 0;
        for (var i = 0; i < _nodes.Count; i++)
        {
            var node = _nodes[i];
            var icon = IconFor(node, 28);
            var row = new Grid { ColumnDefinitions = _look.SidebarLabels ? new ColumnDefinitions("Auto,*") : new ColumnDefinitions("*"), ColumnSpacing = 14 };
            icon.HorizontalAlignment = _look.SidebarLabels ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            row.Children.Add(icon);
            if (_look.SidebarLabels)
            {
                var label = new TextBlock { Text = node.Name, FontSize = 17, Foreground = TextBrush, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                Grid.SetColumn(label, 1);
                row.Children.Add(label);
            }

            var item = new Border
            {
                Height = 54,
                Padding = new Thickness(_look.SidebarLabels ? 22 : 0, 0, 12, 0),
                BorderThickness = new Thickness(4, 0, 0, 0),
                BorderBrush = Brushes.Transparent,
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                IsEnabled = _vm?.IsNodeAvailable(node) ?? true,
                Child = row
            };
            ToolTip.SetTip(item, node.Name);
            var captured = i;
            item.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(item).Properties.IsLeftButtonPressed)
                    return;
                _index = captured;
                _cIndex = 0;
                _zone = Zone.Nav;
                PlayHover();
                Layout(animate: true);
            };
            HoverFocus(item, () => FocusNav(captured));
            _nav.Add(item);
            list.Children.Add(item);
        }

        // the list scrolls inside a clipped box (a few dozen categories do not fit under each other)
        _navHost = new Grid { Margin = new Thickness(0, 120, 0, 70), ClipToBounds = true };
        _navHost.Children.Add(list);
        _side.Child = _navHost;
        _stage.Children.Add(_side);
    }

    /// <summary>
    /// An icon that always fits its tile: it is stretched into the middle of whatever space it gets (with an even margin), so it can
    /// never spill out of a tile, stays crisp when the tile grows, and uses high-quality scaling for picture icons.
    /// </summary>
    private Control ProportionalIcon(MenuNode node, double fill = 0.6)
    {
        var bmp = GetCachedBitmap(node.IconPath);
        Control inner;
        if (bmp is not null)
        {
            inner = CoverArt.Sharp(new Image { Source = bmp, Stretch = Stretch.Uniform });
        }
        else
        {
            var key = node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true
                ? node.IconPath
                : node.Type == MenuNodeType.Category ? "builtin:folder" : "ui:app";
            inner = new PathIcon { Data = BuiltInIcons.GetGeometry(key), Width = 100, Height = 100, Foreground = TextBrush };
        }

        var pad = ((1 - fill) / 2).ToString(CultureInfo.InvariantCulture);
        var mid = fill.ToString(CultureInfo.InvariantCulture);
        var grid = new Grid
        {
            RowDefinitions = new RowDefinitions($"{pad}*,{mid}*,{pad}*"),
            ColumnDefinitions = new ColumnDefinitions($"{pad}*,{mid}*,{pad}*"),
            IsHitTestVisible = false
        };
        var box = new Viewbox { Stretch = Stretch.Uniform, Child = inner };
        Grid.SetRow(box, 1);
        Grid.SetColumn(box, 1);
        grid.Children.Add(box);
        return grid;
    }

    private Control IconFor(MenuNode node, double size)
    {
        var bmp = GetCachedBitmap(node.IconPath);
        if (bmp is not null)
            return CoverArt.Sharp(new Image { Source = bmp, Width = size, Height = size, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });

        // no icon of its own but a saved cover (SteamGridDB): the cover stands in for the icon
        if (node.Type == MenuNodeType.App && !string.IsNullOrWhiteSpace(node.CoverArtPath) && File.Exists(node.CoverArtPath) && CoverArt.Load(node.CoverArtPath, 256) is { } coverBmp)
            return CoverArt.Sharp(new Image { Source = coverBmp, Width = size, Height = size, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });

        var key = node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true
            ? node.IconPath
            : node.Type == MenuNodeType.Category ? "builtin:folder" : "ui:app";
        return new PathIcon
        {
            Data = BuiltInIcons.GetGeometry(key),
            Width = size * 0.62,
            Height = size * 0.62,
            Foreground = TextBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    /// <summary>Label of the main action: "Open" for folders, "Close" for a task in the task manager, otherwise Play / Launch.</summary>
    private static string ActionText(MenuNode node, string play) =>
        node.Type == MenuNodeType.Category ? "Open"
        : node.AppDetails?.LaunchType == LaunchType.EndTask ? (string.IsNullOrEmpty(node.AppDetails.Command) ? "Total" : "Close")
        : play;

    private static readonly IBrush DangerBrush = new SolidColorBrush(Color.Parse("#E5393F"));

    /// <summary>Accent colour of the main action button; "Close" (end a task) is red whatever the theme's accent is.</summary>
    private IBrush ActionBrush(MenuNode node) => node.AppDetails is { LaunchType: LaunchType.EndTask, Command.Length: > 0 } ? DangerBrush : Accent;

    private Color TileColor(MenuNode node)
    {
        if (!string.IsNullOrWhiteSpace(node.CustomColorHex) && Color.TryParse(node.CustomColorHex.Trim(), out var custom))
            return custom;
        if (IsNintendo && _vm is not null)
            return ProfilePalette.For(_vm.Settings, Style).Card;          // white tiles on Basic White, grey on Basic Black
        return Parse(_p.Card, Colors.Gray);
    }

    /// <summary>Tile with an icon (and a label when asked), used for rows, the mosaic and content grids.</summary>
    /// <summary>The item's cover art as a filled image that fades and settles in, or null when it has none.</summary>
    private Image? CoverImage(MenuNode node)
    {
        if (!CoverArt.Supports(Style) || !CoverArt.Has(node))
            return null;
        var bmp = CoverArt.Load(node.CoverArtPath, 1600);
        if (bmp is null)
            return null;
        var image = CoverArt.Sharp(new Image { Source = bmp, Stretch = Stretch.UniformToFill, IsHitTestVisible = false });
        CoverArt.FadeIn(image);
        return image;
    }

    private Point _lastHover;

    /// <summary>Mouse hover moves the focus like the arrow keys do. Only a real mouse movement counts, so tiles sliding under a resting cursor do not steal the focus.</summary>
    private void HoverFocus(Control c, Action focus)
    {
        c.PointerMoved += (_, e) =>
        {
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - _lastHover.X) + Math.Abs(p.Y - _lastHover.Y) < 3)
                return;
            _lastHover = p;
            focus();
        };
    }

    private void FocusContent(int index)
    {
        if (_zone == Zone.Content && _cIndex == index)
            return;
        _zone = Zone.Content;
        _cIndex = index;
        PlayHover();
        Layout(animate: false);
    }

    private void FocusNav(int index)
    {
        if (_zone == Zone.Nav && _index == index)
            return;
        _zone = Zone.Nav;
        if (_index != index)
            _cIndex = 0;
        _index = index;
        PlayHover();
        Layout(animate: true);
    }

    /// <summary>
    /// A "cover slot": shows the item's cover art, or - when it has none - a plain tinted placeholder carrying its name. The icon is a
    /// different thing: it is only a small badge in the corner, never enlarged to stand in for the cover.
    /// </summary>
    private Control CoverSurface(MenuNode node, double w, double h, bool nameStrip, double fontSize)
    {
        var layers = new Grid();
        var cover = CoverImage(node);
        var tint = TileColor(node);
        if (cover is not null)
            layers.Children.Add(cover);
        else
        {
            layers.Children.Add(new Border
            {
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(255, tint.R, tint.G, tint.B), 0),
                        new GradientStop(Color.FromArgb(255, (byte)(tint.R * 0.55), (byte)(tint.G * 0.55), (byte)(tint.B * 0.55)), 1)
                    }
                }
            });
            layers.Children.Add(new TextBlock
            {
                Text = node.Name,
                FontSize = Math.Clamp(Math.Min(w, h) / 7.5, 13, 30),
                FontWeight = FontWeight.Bold,
                Foreground = TextBrush,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                MaxLines = 3,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(14),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.95
            });
        }

        // a logo picked from SteamGridDB stands in for the name (no logo = the default look)
        var logoBmp = string.IsNullOrWhiteSpace(node.LogoPath) || !File.Exists(node.LogoPath) ? null : GetCachedBitmap(node.LogoPath);
        if (logoBmp is not null)
        {
            if (cover is null)
                layers.Children.RemoveAt(layers.Children.Count - 1);          // the plain name text gives way to the logo
            layers.Children.Add(new Image
            {
                Source = logoBmp,
                Stretch = Stretch.Uniform,
                MaxWidth = w * 0.78,
                MaxHeight = h * 0.34,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = cover is null ? VerticalAlignment.Center : VerticalAlignment.Bottom,
                Margin = new Thickness(10, 10, 10, cover is null ? 10 : 18),
                IsHitTestVisible = false
            });
        }

        var badgeSize = Math.Clamp(Math.Min(w, h) * 0.17, 22, 34);
        layers.Children.Add(new Border
        {
            Width = badgeSize,
            Height = badgeSize,
            CornerRadius = new CornerRadius(badgeSize / 2),
            Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8),
            Child = IconFor(node, badgeSize * 0.9)
        });

        if (nameStrip && cover is not null && logoBmp is null)
        {
            layers.Children.Add(new Border
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),
                Padding = new Thickness(10, 7),
                Child = new TextBlock
                {
                    Text = node.Name,
                    FontSize = fontSize > 0 ? fontSize : Math.Clamp(Math.Min(w, h) / 10.0, 12, 22),
                    FontWeight = FontWeight.SemiBold,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = Brushes.White
                }
            });
        }

        return layers;
    }

    // ── running programs (Xbox One): a green "playing" mark on the tile of a program that is running ──
    private readonly Dictionary<MenuNode, List<Border>> _runningBadges = new();
    private readonly Dictionary<MenuNode, Border> _xmbRunning = new();
    private DispatcherTimer? _runningTimer;

    /// <summary>The mark: a green disc with a black play triangle, top right of the tile. Shown only while the program is running.</summary>
    private void AddRunningBadge(Border tile, MenuNode node, double size)
    {
        if (!ThemedPages || node.Type != MenuNodeType.App || tile.Child is null)
            return;
        var badge = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = new SolidColorBrush(Style == MenuStyleMode.PlayStation4 ? Color.Parse("#2D8CFF") : Style == MenuStyleMode.Xbox360 ? Color.Parse("#3C8E1E") : Color.Parse("#107C10")),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 6, 6, 0),
            IsHitTestVisible = false,
            IsVisible = RunningAppDetector.IsRunning(node),
            Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M8 5V19L19 12Z"), Fill = Brushes.White, Stretch = Stretch.Uniform, Width = size * 0.5, Height = size * 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        ToolTip.SetTip(badge, "Running");
        if (tile.Child is Grid grid)
            grid.Children.Add(badge);
        else
        {
            var old = tile.Child;
            tile.Child = null;
            tile.Child = new Grid { Children = { old, badge } };
        }

        if (!_runningBadges.TryGetValue(node, out var list))
            _runningBadges[node] = list = new List<Border>();
        list.Add(badge);
    }

    private void RefreshRunningBadges()
    {
        foreach (var (node, mark) in _xmbRunning)
            mark.IsVisible = RunningAppDetector.IsRunning(node);
        foreach (var (node, badges) in _runningBadges)
        {
            var on = RunningAppDetector.IsRunning(node);
            foreach (var b in badges)
                b.IsVisible = on;
        }
    }

    private void StartRunningWatch()
    {
        if (!ThemedPages)
            return;
        RunningAppDetector.Changed += OnRunningChanged;
        _runningTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _runningTimer.Tick += (_, _) => { if (IsVisible) _ = RunningAppDetector.RefreshAsync(); };
        _runningTimer.Start();
        _ = RunningAppDetector.RefreshAsync();
    }

    /// <summary>The name under the focused tile; a running program has a play mark in front of it.</summary>
    private string CaptionOf(MenuNode node) => ThemedPages && node.Type == MenuNodeType.App && RunningAppDetector.IsRunning(node) ? "▶  " + node.Name : node.Name;

    private void OnRunningChanged() => Dispatcher.UIThread.Post(() =>
    {
        RefreshRunningBadges();
        if (Style == MenuStyleMode.PlayStation4 && _caption is not null && CurrentNav is { } nav)
            _caption.Text = CaptionOf(nav);
    });

    private Border MakeTile(MenuNode node, double w, double h, bool label, double fontSize = 0, bool coverSlot = false)
    {
        var tile = MakeTileCore(node, w, h, label, fontSize, coverSlot);
        ProtonBadge.AddTo(tile, node, _vm?.Settings, Math.Clamp(Math.Min(w, h) / 160.0, 0.8, 1.3));
        AddRunningBadge(tile, node, Math.Clamp(Math.Min(w, h) / 5.5, 26, 40));
        if (GameInfoDisplay.Both(node) is { } tip)
            ToolTip.SetTip(tile, node.Name + "\n" + tip + (GameInfoDisplay.Summary(node) is { } sum ? "\n\n" + sum : string.Empty));
        return tile;
    }

    private Border MakeTileCore(MenuNode node, double w, double h, bool label, double fontSize = 0, bool coverSlot = false)
    {
        if (coverSlot && CoverArt.Supports(Style))
        {
            return new Border
            {
                Width = w,
                Height = h,
                ClipToBounds = true,
                CornerRadius = new CornerRadius(Radius),
                Background = new SolidColorBrush(TileColor(node)),
                BorderBrush = Accent,
                BorderThickness = new Thickness(0),
                RenderTransformOrigin = RelativePoint.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
                IsEnabled = _vm?.IsNodeAvailable(node) ?? true,
                Child = CoverSurface(node, w, h, label, fontSize)
            };
        }

        var content = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        content.Children.Add(ProportionalIcon(node));
        if (label)
        {
            var text = new TextBlock
            {
                Text = node.Name,
                FontSize = fontSize > 0 ? fontSize : Math.Clamp(Math.Min(w, h) / 10.0, 12, 22),
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = TextBrush,
                Margin = new Thickness(4, 0, 4, 2)
            };
            Grid.SetRow(text, 1);
            content.Children.Add(text);
        }

        return new Border
        {
            Width = w,
            Height = h,
            Padding = new Thickness(10),
            CornerRadius = new CornerRadius(Radius),
            Background = new SolidColorBrush(TileColor(node)),
            BorderBrush = Accent,
            BorderThickness = new Thickness(0),
            RenderTransformOrigin = RelativePoint.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            IsEnabled = _vm?.IsNodeAvailable(node) ?? true,
            Child = content
        };
    }

    // The tiles of the home row (PS5, PS4, Xbox One) always show the icon; the cover goes to the backdrop and the cards.
    private Border BuildTile(MenuNode node) => MakeTile(node, Tile, Tile, label: false, coverSlot: Style is MenuStyleMode.PlayStation4 || IsNintendo);

    private Border BuildBarEntry(MenuNode node)
    {
        var size = Tile * 0.85;
        return new Border
        {
            Width = size,
            Height = size + 40,
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            RenderTransformOrigin = RelativePoint.Center,
            IsEnabled = _vm?.IsNodeAvailable(node) ?? true,
            Child = new StackPanel
            {
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Center,
                Children =
                {
                    IconFor(node, size * 0.7),
                    new TextBlock { Text = node.Name, FontSize = 14, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = size + 30, HorizontalAlignment = HorizontalAlignment.Center, Foreground = TextBrush }
                }
            }
        };
    }

    // ── top menu (PS5 / PS4 / Xbox One) ──────────────────────────────────────

    private void BuildTopMenu()
    {
        if (_vm is null)
            return;

        // top-left corner, in this order: Back (not on the Home screen), then the user's picture
        if (HasTopMenu && _vm.CanGoBack)
            _topItems.Add(new TopItem("ui:chevron_left", "Back", () => { PlayClick(); _vm.GoBack(); }, IsCorner: true));
        if (ProfileVisible)
            _topItems.Add(new TopItem("builtin:user", "Switch profile", () => { PlayClick(); HeaderActions.Invoke?.Invoke(HeaderActionKind.Profile); }, IsProfile: true, IsCorner: true));

        // Manage, Settings, Task manager and Power: a row of round buttons in every style, reachable with mouse, keyboard and controller
        _topItems.Add(new TopItem("builtin:apps", "Manage", () => { PlayClick(); AnimatedClose(() => ManageRequested?.Invoke()); }));
        _topItems.Add(new TopItem("builtin:settings", "Settings", OpenSettings));
        if (ThemedPages && NotificationsRequested is not null)
            _topItems.Add(new TopItem("builtin:bell", "Notifications", () => { PlayClick(); NotificationsRequested.Invoke(); }));
        foreach (var kind in VisibleHeaderActions())            // Task manager and Power come after Manage and Settings; no Close button
        {
            var k = kind;
            _topItems.Add(new TopItem(HeaderActions.Icon(k), HeaderActions.Title(k), () => { PlayClick(); HeaderActions.Invoke?.Invoke(k); }));
        }

        if (_topItems.Count == 0)
            return;

        var size = Style switch { MenuStyleMode.XboxOne => 48.0, MenuStyleMode.PlayStation4 => 42.0, MenuStyleMode.NintendoSwitch2 => 64.0, MenuStyleMode.NintendoSwitch => 84.0, _ => 44.0 };
        for (var i = 0; i < _topItems.Count; i++)
        {
            var item = _topItems[i];
            var circle = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(size / 2.0),
                Background = Style == MenuStyleMode.PlayStation4 ? Brushes.Transparent : IsNintendo ? Switch2Circle(false) : new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)),
                BorderBrush = IsNintendo ? Accent : Brushes.White,
                BorderThickness = new Thickness(0),
                RenderTransformOrigin = RelativePoint.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new PathIcon { Data = BuiltInIcons.GetGeometry(item.Icon), Width = size * 0.42, Height = size * 0.42, Foreground = TextBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                ClipToBounds = true
            };
            if (item.IsProfile && HeaderActions.Avatar?.Invoke() is { } avatar)
                circle.Child = new Image { Source = avatar, Stretch = Stretch.UniformToFill };
            ToolTip.SetTip(circle, item.Label);
            var captured = i;
            circle.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(circle).Properties.IsLeftButtonPressed)
                    _topItems[captured].Click();
            };
            HoverFocus(circle, () =>
            {
                if (_zone == Zone.Top && _topIndex == captured)
                    return;
                _zone = Zone.Top;
                _topIndex = captured;
                PlayHover();
                Layout(animate: false);
            });
            circle.IsVisible = false;
            _topControls.Add(circle);
            _stage.Children.Add(circle);
        }
    }

    /// <summary>The round system icons of the Switch 2 home: a soft tint of the ink on the light theme, of white on the dark one.</summary>
    private IBrush Switch2Circle(bool focused)
    {
        var light = _vm is not null && (Style == MenuStyleMode.NintendoSwitch ? RadialLauncher.App.Views.Switch.SwitchTokens.IsLight(_vm.Settings) : RadialLauncher.App.Views.Switch2.Switch2Tokens.IsLight(_vm.Settings));
        var a = (byte)(focused ? 60 : 34);
        return new SolidColorBrush(light ? Color.FromArgb(a, 30, 30, 36) : Color.FromArgb(a, 120, 150, 210));
    }

    /// <summary>PS5: right, before the clock. PS4: left, like its status bar. Xbox One: centred at the top.</summary>
    private void LayoutTopMenu()
    {
        if (_topControls.Count == 0)
            return;

        foreach (var l in _topLabels)
            _stage.Children.Remove(l);
        _topLabels.Clear();

        var w = W;
        var size = _topControls[0].Width;
        var gap = Style == MenuStyleMode.XboxOne ? 26.0 : IsNintendo ? 28.0 : 18.0;
        var others = _topItems.Count(t => !t.IsCorner);
        var corner = _topItems.Count(t => t.IsCorner);
        var total = (others * size) + (Math.Max(0, others - 1) * gap);
        var x = Style switch
        {
            MenuStyleMode.XboxOne or MenuStyleMode.NintendoSwitch2 or MenuStyleMode.NintendoSwitch => (w - total) / 2.0,
            MenuStyleMode.PlayStation4 => Math.Max(120, 44 + (corner * (size + gap)) + 30),
            // everywhere else: Manage, Settings, Task manager, Power sit at the right edge and the date / time comes before them
            _ => w - 44 - total
        };
        if (_headerRight is not null)
            _headerRight.Margin = Style is not (MenuStyleMode.XboxOne or MenuStyleMode.PlayStation4 or MenuStyleMode.NintendoSwitch2 or MenuStyleMode.NintendoSwitch) && others > 0 ? new Thickness(0, 0, total + 28, 0) : default;
        var y = 44 - (size / 2.0);
        var cornerSlot = 0;

        for (var i = 0; i < _topControls.Count; i++)
        {
            var c = _topControls[i];
            var focused = _zone == Zone.Top && i == _topIndex;
            c.BorderThickness = new Thickness(focused ? 3 : 0);
            c.Background = IsNintendo ? Switch2Circle(focused) : focused ? new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)) : (Style == MenuStyleMode.PlayStation4 ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)));
            c.ZIndex = focused ? 5 : 0;
            var isProfile = _topItems[i].IsProfile;
            var isCorner = _topItems[i].IsCorner;
            var origin = _look.Family == Family.Sidebar ? _look.SidebarWidth + 44 : 44;
            // Back (when there is one) then the picture, from the corner; on sidebar / tab launchers the Back button is in the header, so the picture follows it
            var cx = isCorner ? origin + (cornerSlot * (size + 14)) : x;
            if (isProfile && !HasTopMenu && _vm?.CanGoBack == true)
                cx = origin + size + 14;
            var cy = IsNintendo && !isCorner ? (H * 0.80) - (size / 2.0) : y;       // Switch 2: the system icons sit in a row under the tiles
            Place(c, cx, cy, focused ? 1.15 : 1.0, 1.0);
            if (isCorner)
                cornerSlot++;

            if (isProfile)
            {
                // the profile's name is always shown under its picture
                var nameLabel = new TextBlock { Text = HeaderActions.UserName?.Invoke() ?? string.Empty, FontSize = 13, FontWeight = focused ? FontWeight.SemiBold : FontWeight.Normal, Foreground = TextBrush, IsHitTestVisible = false, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis };
                nameLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(nameLabel, cx + (size / 2) - (Math.Min(nameLabel.DesiredSize.Width, 140) / 2));
                Canvas.SetTop(nameLabel, y + size + 6);
                _stage.Children.Add(nameLabel);
                _topLabels.Add(nameLabel);
            }
            else if (focused)
            {
                var label = new TextBlock { Text = _topItems[i].Label, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = TextBrush, IsHitTestVisible = false };
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(label, cx + (size / 2) - (label.DesiredSize.Width / 2));
                Canvas.SetTop(label, cy + size + 8);           // under its own icon (on Nintendo the icons are at the bottom, not in the top row)
                _stage.Children.Add(label);
                _topLabels.Add(label);
            }

            if (!isCorner)
                x += size + gap;
        }
    }

    // ── animation helpers ────────────────────────────────────────────────────

    private static readonly TimeSpan MoveTime = TimeSpan.FromMilliseconds(240);

    private static Transitions MakeTransitions() => new()
    {
        new DoubleTransition { Property = Canvas.LeftProperty, Duration = MoveTime, Easing = new CubicEaseOut() },
        new DoubleTransition { Property = Canvas.TopProperty, Duration = MoveTime, Easing = new CubicEaseOut() },
        new DoubleTransition { Property = OpacityProperty, Duration = MoveTime, Easing = new CubicEaseOut() },
        new TransformOperationsTransition { Property = RenderTransformProperty, Duration = MoveTime, Easing = new CubicEaseOut() }
    };

    private static TransformOperations Scale(double s) =>
        TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"scale({s:0.####})"));

    /// <summary>
    /// Moves a control to its place. Controls glide there (position, size and fade ease over ~240 ms) when they were already on
    /// screen and the layout is animated; a hidden control, or the very first layout, jumps there so nothing flies in from an old spot.
    /// </summary>
    private void Place(Control c, double x, double y, double scale = 1.0, double opacity = 1.0)
    {
        var jump = !_animate || !c.IsVisible;
        if (jump)
            c.Transitions = null;
        else if (c.Transitions is null)
            c.Transitions = MakeTransitions();

        c.IsVisible = true;
        Canvas.SetLeft(c, x);
        Canvas.SetTop(c, y);
        c.Opacity = opacity;
        c.RenderTransform = Scale(scale);

        if (jump)
            Dispatcher.UIThread.Post(() => c.Transitions = MakeTransitions(), DispatcherPriority.Render);
    }

    /// <summary>Fades and slides a freshly built control in.</summary>
    private static void Appear(Control c, double finalOpacity = 1.0, double fromY = 14, double fromX = 0)
    {
        c.Transitions = null;
        c.Opacity = 0;
        c.RenderTransform = TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"translate({fromX}px,{fromY}px)"));
        Dispatcher.UIThread.Post(() =>
        {
            c.Transitions = new Transitions
            {
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(240), Easing = new CubicEaseOut() },
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(240), Easing = new CubicEaseOut() }
            };
            c.Opacity = finalOpacity;
            c.RenderTransform = TransformOperations.Parse("translate(0px,0px)");
        }, DispatcherPriority.Render);
    }

    /// <summary>Opening a folder slides the new content in from the right, going back from the left.</summary>
    private void SlideStageIn()
    {
        if (_vm is null)
            return;

        var depth = _vm.OpenRingCategories.Count;
        var direction = _lastDepth < 0 ? 0 : depth >= _lastDepth ? 1 : -1;
        _lastDepth = depth;
        if (direction == 0 || _vm.Settings.ReduceAnimation || !IsVisible)
            return;

        _stage.Transitions = null;
        _stage.Opacity = 0;
        _stage.RenderTransform = TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"translate({direction * 70}px,0px)"));
        Dispatcher.UIThread.Post(() =>
        {
            _stage.Transitions = new Transitions
            {
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = new CubicEaseOut() },
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = new CubicEaseOut() }
            };
            _stage.Opacity = 1;
            _stage.RenderTransform = TransformOperations.Parse("translate(0px,0px)");
        }, DispatcherPriority.Render);
    }

    private void Select(Border tile, bool selected, double thickness, bool glow = false)
    {
        tile.BorderThickness = new Thickness(selected ? thickness : 0);
        tile.BoxShadow = selected && glow
            ? new BoxShadows(new BoxShadow { Blur = 28, Color = AccentColor, OffsetX = 0, OffsetY = 0 })
            : default;
    }

    // ── layout dispatch ──────────────────────────────────────────────────────

    private void Layout(bool animate)
    {
        if (_vm is null || _stage.Bounds.Width < 10)
            return;

        _animate = animate;
        UpdateBackdrop();
        UpdateReadMoreHint();
        switch (_look.Family)
        {
            case Family.Row: if (IsNintendo) LayoutSwitch2(); else LayoutRow(); break;
            case Family.Mosaic: LayoutMosaic(); break;
            case Family.Bar: LayoutXmb(); break;
            case Family.Blades: LayoutBlades(); break;
            case Family.Sidebar: LayoutSidebar(); break;
            default: LayoutTopTabs(); break;
        }

        if (!HasTopMenu)
            LayoutTopMenu();          // sidebar / tab launchers: only the user's picture lives in the top row

        if (_infoPanel.IsVisible && Style is MenuStyleMode.Xbox360 or MenuStyleMode.BattleNet)
            PlaceInfoUnderTile();     // the grid has just been placed: the facts follow the focused tile at once
    }

    /// <summary>
    /// A full-screen picture behind the menu: the cover art of whatever is focused (PS5, Xbox One, Steam, Rockstar, Ubisoft),
    /// cross-fading when the focus moves. Falls back to the parent folder's cover, and to nothing when there is none.
    /// </summary>
    private void UpdateBackdrop()
    {
        string? path = null;
        var uses = CoverArt.Supports(Style) && ((_look.Family is Family.Row && Style == MenuStyleMode.PlayStation5) || _look.Family is Family.Mosaic or Family.TopTabs);
        if (uses)
        {
            var items = ChildrenOfCurrent();
            var focus = _zone == Zone.Content && _cIndex >= 0 && _cIndex < items.Count ? items[_cIndex] : CurrentNav;
            if (focus is not null && CoverArt.Has(focus))
                path = focus.CoverArtPath;
            else if (CurrentNav is { } nav && CoverArt.Has(nav))
                path = nav.CoverArtPath;
        }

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
            _backShade.Opacity = 0;
            return;
        }

        next.Source = bmp;
        next.Opacity = 0.9;
        _backShade.Opacity = 1;
    }

    private List<MenuNode> ChildrenOfCurrent()
    {
        if (_nodes.Count == 0)
            return new List<MenuNode>();
        var node = _nodes[Math.Clamp(_index, 0, _nodes.Count - 1)];
        return node.Type == MenuNodeType.Category
            ? node.Children.Where(c => c.IsEnabled).Take(60).ToList()
            : new List<MenuNode> { node };
    }

    private MenuNode? CurrentNav => _nodes.Count == 0 ? null : _nodes[Math.Clamp(_index, 0, _nodes.Count - 1)];

    // ── shared pieces for the console home screens ──────────────────────────

    private Border? _rockPlay;
    private TextBlock? _rockPlayText;
    private TextBlock? _caption;       // PS5 label under the focused tile / PS4 title next to it
    private TextBlock? _captionSub;
    private Border? _pill;             // Xbox One label strip on the focused tile
    private TextBlock? _heroKind, _heroTitle, _heroDesc, _heroSummary;

    private TextBlock Line(ref TextBlock? field, double size, FontWeight weight, double opacity)
    {
        if (field is null)
            field = new TextBlock { IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };
        if (!_stage.Children.Contains(field))
            _stage.Children.Add(field);
        field.FontSize = size;
        field.FontWeight = weight;
        field.Foreground = TextBrush;
        field.Tag = opacity;
        return field;
    }

    /// <summary>Puts text at a place; when it changed (and the layout is animated) it fades / slides in.</summary>
    private void PutText(TextBlock tb, string text, double x, double y, double maxWidth)
    {
        var opacity = tb.Tag is double d ? d : 1.0;
        var changed = tb.Text != text;
        tb.Text = text;
        tb.MaxWidth = Math.Max(40, maxWidth);
        Canvas.SetLeft(tb, x);
        Canvas.SetTop(tb, y);
        if (changed && _animate)
            Appear(tb, opacity, 10);
        else if (changed || tb.Opacity < 0.01)
            tb.Opacity = opacity;
    }

    private void HideText(TextBlock? tb)
    {
        if (tb is not null)
            tb.Text = string.Empty;
    }

    private Border MakeCard(MenuNode node, double w, double h)
    {
        var card = MakeCardCore(node, w, h);
        ProtonBadge.AddTo(card, node, _vm?.Settings, Math.Clamp(h / 150.0, 0.8, 1.3));
        AddRunningBadge(card, node, Math.Clamp(h / 5.0, 26, 40));
        if (GameInfoDisplay.Both(node) is { } tip)
            ToolTip.SetTip(card, node.Name + "\n" + tip + (GameInfoDisplay.Summary(node) is { } sum ? "\n\n" + sum : string.Empty));
        return card;
    }

    private Border MakeCardCore(MenuNode node, double w, double h)
    {
        Control body;
        if (CoverArt.Supports(Style))
        {
            body = CoverSurface(node, w, h, nameStrip: true, fontSize: Math.Clamp(h * 0.095, 12, 20));
        }
        else
        {
            // PS4 / PS3 have no cover art: the card is just the icon with the name.
            var icon = IconFor(node, h * 0.5);
            icon.VerticalAlignment = VerticalAlignment.Center;
            body = new Grid
            {
                Children =
                {
                    icon,
                    new Border
                    {
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)),
                        Padding = new Thickness(12, 7),
                        Child = new TextBlock { Text = node.Name, FontSize = Math.Clamp(h * 0.095, 12, 20), Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis }
                    }
                }
            };
        }

        return new Border
        {
            Width = w,
            Height = h,
            CornerRadius = new CornerRadius(Math.Min(Radius, 8)),
            ClipToBounds = true,
            Background = new SolidColorBrush(TileColor(node)),
            BorderBrush = Accent,
            BorderThickness = new Thickness(0),
            RenderTransformOrigin = RelativePoint.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            IsEnabled = _vm?.IsNodeAvailable(node) ?? true,
            Child = body
        };
    }

    /// <summary>Wide / square cards under the tile row: the contents of the focused folder. Rebuilt only when the focus moves to another entry.</summary>
    private void LayoutCards(double x0, double y, double h, double gap, double aspect)
    {
        var key = $"{_index}|{_vm?.OpenRingCategories.Count}|{_nodes.Count}|{(int)W}x{(int)H}";
        if (key != _contentKey)
        {
            ClearContent();
            _contentKey = key;
            if (CurrentNav is { Type: MenuNodeType.Category } node)
            {
                var items = node.Children.Where(c => c.IsEnabled).Take(40).ToList();
                var cw = h * aspect;
                for (var i = 0; i < items.Count; i++)
                {
                    var card = MakeCard(items[i], cw, h);
                    var r = new Rect(x0 + (i * (cw + gap)), y, cw, h);
                    _rects.Add(r);
                    Canvas.SetTop(card, r.Y);
                    var captured = i;
                    card.PointerPressed += (_, e) => ContentClicked(card, captured, e);
                    HoverFocus(card, () => FocusContent(captured));
                    _stage.Children.Add(card);
                    _content.Add(card);
                    Appear(card, 1.0, 16);
                }
            }
        }

        _cIndex = Math.Clamp(_cIndex, 0, Math.Max(0, _content.Count - 1));
        var scroll = _cIndex < _rects.Count ? Math.Max(0, _rects[_cIndex].Right + (W * 0.04) - W) : 0;
        for (var i = 0; i < _content.Count; i++)
        {
            var card = (Border)_content[i];
            var sel = _zone == Zone.Content && i == _cIndex;
            Canvas.SetLeft(card, _rects[i].X - scroll);
            card.IsVisible = _rects[i].Right - scroll > -20 && _rects[i].X - scroll < W;
            Select(card, sel, 3);
            card.ZIndex = sel ? 5 : 0;
            card.RenderTransform = Scale(sel ? 1.04 : 1.0);
        }
    }

    private static string KindOf(MenuNode n) => n.Type == MenuNodeType.Category ? $"Folder · {n.Children.Count(c => c.IsEnabled)} item(s)" : GameInfoDisplay.Headline(n) ?? (n.PriceBadge is { Length: > 0 } price ? $"Best price now {price}" : "Ready to launch");

    private static string DescOf(MenuNode n) =>
        n.Type == MenuNodeType.Category
            ? string.Join(" · ", n.Children.Where(c => c.IsEnabled).Take(4).Select(c => c.Name))
            : n.AppDetails?.LaunchType == LaunchType.EndTask ? "Close this program" : GameInfoDisplay.Detail(n) ?? "Press to open";

    // ── PS5 / PS4 ────────────────────────────────────────────────────────────

    private void LayoutRow()
    {
        var w = W;
        var h = H;
        var ps5 = Style == MenuStyleMode.PlayStation5;
        // Every size follows the window height (the UI scale shrinks the window in DIPs), so rows never run into each other.
        var ku = Math.Clamp(h / 900.0, 0.45, 2.2);
        var t = Tile * ku;
        var s = ps5 ? t * 0.58 : t * 0.74;          // normal tile
        var k = ps5 ? 1.7 : 1.0;                    // the focused PS5 tile is much bigger
        var gap = (ps5 ? 9.0 : 8.0) * ku;
        var half = s * (k - 1) / 2;
        var anchor = (w * (ps5 ? 0.075 : 0.05)) + half;
        var rowY = h * (ps5 ? 0.13 : 0.2);

        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = (Border)_tiles[i];
            tile.Width = s;
            tile.Height = s;
            var offset = i - _index;
            double x;
            if (offset == 0) x = anchor;
            else if (offset > 0) x = anchor + s + half + gap + ((offset - 1) * (s + gap));
            else x = anchor - half - gap - s - ((-offset - 1) * (s + gap));

            if (x < -s * 1.5 || x > w + s)
            {
                tile.IsVisible = false;
                continue;
            }

            var sel = offset == 0;
            var focused = sel && _zone != Zone.Top;
            Select(tile, focused, ps5 ? 3 : 3);
            tile.BorderBrush = Brushes.White;
            tile.ZIndex = sel ? 10 : 0;
            var y = sel ? rowY + half : rowY;
            Place(tile, x, y, sel ? k : 1.0, _zone == Zone.Top ? 0.5 : (offset < 0 ? 0.45 : 1.0));
        }

        LayoutTopMenu();

        var node = CurrentNav;
        if (node is null)
            return;

        if (ps5)
        {
            // Name under the focused tile, then the big headline and the cards of the focused folder.
            PutText(Line(ref _caption, 19 * ku, FontWeight.Normal, 1.0), node.Name, anchor - half, rowY + (s * k) + (8 * ku), w * 0.3);
            var hx = w * 0.075;
            var shown = _zone == Zone.Content ? FocusedNode() ?? node : node;       // browsing the cards: the headline is about the focused one
            PutText(Line(ref _heroKind, 16 * ku, FontWeight.Normal, 0.8), KindOf(shown), hx, h * 0.43, w * 0.7);
            PutText(Line(ref _heroTitle, 44 * ku, FontWeight.Light, 1.0), shown.Name, hx, h * 0.43 + (30 * ku), w * 0.8);
            PutText(Line(ref _heroDesc, 20 * ku, FontWeight.Light, 0.6), DescOf(shown), hx, h * 0.43 + (100 * ku), w * 0.7);
            var summaryLine = Line(ref _heroSummary, 15 * ku, FontWeight.Normal, 0.55);
            summaryLine.TextWrapping = TextWrapping.Wrap;
            summaryLine.MaxLines = 2;
            PutText(summaryLine, GameInfoDisplay.Summary(shown) ?? string.Empty, hx, h * 0.43 + (132 * ku), w * 0.62);
            LayoutCards(w * 0.075, h * 0.71, h * 0.16, w * 0.014, 1.78);
        }
        else
        {
            // PS4: title right of the focused tile, a second row of squares (the folder's contents) below.
            PutText(Line(ref _caption, 32 * ku, FontWeight.Light, 1.0), CaptionOf(node), anchor, rowY + s + (12 * ku), w * 0.5);
            HideText(_captionSub);
            LayoutCards(w * 0.05, h * 0.62, Math.Min(s * 0.96, h * 0.24), 12 * ku, 1.0);
        }
    }

    // ── Switch 2 ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Switch 2 HOME: tall game tiles in a row (the focused one framed in the accent, lifted and named above it), the round system icons in a row
    /// under them and the user's picture top-left; the clock sits top-right. The look follows the light / dark palette.
    /// </summary>
    private void LayoutSwitch2()
    {
        var w = W;
        var h = H;
        var ku = Math.Clamp(h / 900.0, 0.45, 2.2);
        var square = Style == MenuStyleMode.NintendoSwitch;
        var th = h * (square ? 0.27 : 0.34);         // tile height
        var tw = square ? th : th * 0.74;            // Switch: square tiles with a tiny radius; Switch 2: tall, like a game box
        var gap = 26 * ku;
        var anchor = w * 0.16;
        // the tiles stand in the middle of the space above the round icons (which are at 80 % of the height); the facts of the game go under them
        var iconSize = Style == MenuStyleMode.NintendoSwitch ? 84.0 : 64.0;
        var dockTop = (h * 0.80) - (iconSize / 2.0);
        var rowY = Math.Max(70 * ku, (dockTop * 0.47) - (th / 2.0));
        var accent = AccentColor;

        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = (Border)_tiles[i];
            tile.Width = tw;
            tile.Height = th;
            var offset = i - _index;
            var x = anchor + (offset * (tw + gap));
            if (x < -tw * 1.5 || x > w + tw)
            {
                tile.IsVisible = false;
                continue;
            }

            var sel = offset == 0;
            var focused = sel && _zone != Zone.Top;
            Select(tile, focused, 5);
            tile.BorderBrush = new SolidColorBrush(accent);
            tile.BoxShadow = focused
                ? new BoxShadows(new BoxShadow { Blur = 28, Color = Color.FromArgb(150, accent.R, accent.G, accent.B) })
                : new BoxShadows(new BoxShadow { Blur = 16, OffsetY = 4, Color = Color.FromArgb(46, 0, 0, 0) });       // soft shadow, blur 16, y 4
            tile.ZIndex = sel ? 10 : 0;
            Place(tile, x, sel ? rowY - (6 * ku) : rowY, sel ? 1.08 : 0.96, _zone == Zone.Top ? 0.55 : 1.0);
        }

        LayoutTopMenu();

        if (CurrentNav is not { } node)
            return;
        var name = Line(ref _caption, 30 * ku, FontWeight.Normal, 1.0);
        name.Foreground = new SolidColorBrush(accent);
        PutText(name, CaptionOf(node), anchor, rowY - (58 * ku), w * 0.5);
        HideText(_captionSub);
        // the folders' contents are not drawn here: A / Enter opens a folder like any other tile
        _content.Clear();
        _nintendoFacts = new Point(anchor, rowY + th + (th * 0.04) + (28 * ku));
        if (_infoPanel.IsVisible)
            PlaceInfoUnderTile();
    }

    // ── Xbox One ─────────────────────────────────────────────────────────────

    private void LayoutMosaic()
    {
        var w = W;
        var h = H;
        var ku = Math.Clamp(h / 900.0, 0.45, 2.2);
        var s = Tile * 0.8 * ku;
        var k = 1.65;
        var gap = 10.0 * ku;
        var half = s * (k - 1) / 2;
        var anchor = (w * 0.053) + half;
        var rowBottom = h * 0.735;

        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = (Border)_tiles[i];
            tile.Width = s;
            tile.Height = s;
            var offset = i - _index;
            double x;
            if (offset == 0) x = anchor;
            else if (offset > 0) x = anchor + s + half + gap + ((offset - 1) * (s + gap));
            else x = anchor - half - gap - s - ((-offset - 1) * (s + gap));

            if (x < -s * 1.5 || x > w + s)
            {
                tile.IsVisible = false;
                continue;
            }

            var sel = offset == 0;
            Select(tile, sel && _zone != Zone.Top, 4);
            tile.ZIndex = sel ? 10 : 0;
            var y = sel ? rowBottom - s - half : rowBottom - s;
            Place(tile, x, y, sel ? k : 1.0, _zone == Zone.Top ? 0.5 : (offset < 0 ? 0.4 : 1.0));
        }

        LayoutTopMenu();

        var node = CurrentNav;
        if (node is null)
            return;

        // Name strip on the focused tile.
        if (_pill is null)
        {
            _pill = new Border { IsHitTestVisible = false, Padding = new Thickness(14, 8), Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)) };
            _pill.Child = new TextBlock { Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
        }
        if (!_stage.Children.Contains(_pill))
            _stage.Children.Add(_pill);
        var width = s * k;
        _pill.Width = width - 8;
        if (_pill.Child is TextBlock pillText)
            pillText.FontSize = 22 * ku;
        _pill.ZIndex = 20;
        _pill.IsVisible = _zone != Zone.Top;
        if (_pill.Child is TextBlock pt && pt.Text != node.Name)
        {
            pt.Text = node.Name;
            if (_animate) Appear(_pill, 1.0, 6);
        }
        Canvas.SetLeft(_pill, anchor - half + 4);
        Canvas.SetTop(_pill, rowBottom - (54 * ku));

        LayoutCards(w * 0.053, h * 0.75, h * 0.155, w * 0.0085, 1.9);
        _mosaicFacts = new Point(anchor + (s * (1 + k) / 2) + (28 * ku), rowBottom - (s * k));          // right of the enlarged tile, level with its top
        if (_infoPanel.IsVisible)
            PlaceInfoBesideTile();
    }

    // ── PS3 XMB ──────────────────────────────────────────────────────────────

    private void LayoutXmb()
    {
        var w = W;
        var h = H;
        var small = Tile * 0.85;
        var anchor = w * 0.29;
        var spacing = Math.Max(w * 0.095, 100);
        var barCenter = h * 0.27;

        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = _tiles[i];
            var offset = i - _index;
            var selected = offset == 0;
            // Entries are laid out around their centre; the focused one is larger and the only one with a name.
            var x = anchor + (offset * spacing) - (tile.Width / 2);
            if (x < -tile.Width || x > w)
            {
                tile.IsVisible = false;
                continue;
            }

            if (tile is Border b && b.Child is StackPanel sp && sp.Children.Count > 1)
                sp.Children[1].IsVisible = selected;
            tile.ZIndex = selected ? 10 : 0;
            Place(tile, x, barCenter - (small * 0.9), selected ? 1.3 : 0.85, selected ? 1.0 : 0.55);
        }

        LayoutTopMenu();
        RebuildXmbList(anchor, h);
    }

    private string _xmbKey = string.Empty;

    private void RebuildXmbList(double anchor, double h)
    {
        foreach (var row in _listRows)
            _stage.Children.Remove(row);
        _listRows.Clear();
        _xmbRunning.Clear();

        var items = ChildrenOfCurrent();
        _cIndex = Math.Clamp(_cIndex, 0, Math.Max(0, items.Count - 1));
        var focusChanged = _xmbKey != $"{_index}|{_vm?.OpenRingCategories.Count}";
        _xmbKey = $"{_index}|{_vm?.OpenRingCategories.Count}";

        var selY = h * 0.47;
        var step = h * 0.074;
        for (var i = 0; i < items.Count; i++)
        {
            var d = i - _cIndex;
            var y = d == 0 ? selY : d > 0 ? selY + (h * 0.164) + ((d - 1) * step) : selY - (h * 0.356) - ((-d - 1) * step);
            if (y < -step || y > h - (step * 0.4))
                continue;

            var item = items[i];
            var sel = d == 0;
            var isSelfApp = ReferenceEquals(item, CurrentNav);
            var title = new TextBlock
            {
                Text = isSelfApp ? $"Start {item.Name}" : item.Name,
                FontSize = sel ? Math.Clamp(h * 0.034, 20, 34) : Math.Clamp(h * 0.028, 16, 28),
                FontWeight = sel ? FontWeight.SemiBold : FontWeight.Normal,
                Foreground = TextBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { title } };
            if (ThemedPages && item.Type == MenuNodeType.App)
            {
                // a program that is running has a play mark in front of its name
                var mark = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Background = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false,
                    IsVisible = RunningAppDetector.IsRunning(item),
                    Child = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M8 5V19L19 12Z"), Fill = Brushes.Black, Stretch = Stretch.Uniform, Width = 11, Height = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                ToolTip.SetTip(mark, "Running");
                titleRow.Children.Insert(0, mark);
                _xmbRunning[item] = mark;
            }

            if (ProtonBadge.For(item, _vm?.Settings, 0.8) is { } xmbBadge)
            {
                xmbBadge.Margin = new Thickness(0);
                xmbBadge.VerticalAlignment = VerticalAlignment.Center;
                titleRow.Children.Add(xmbBadge);
            }

            if (ProtonBadge.PriceTag(item, 0.85) is { } xmbPrice)
            {
                xmbPrice.Margin = new Thickness(0);
                xmbPrice.VerticalAlignment = VerticalAlignment.Center;
                xmbPrice.HorizontalAlignment = HorizontalAlignment.Left;
                titleRow.Children.Add(xmbPrice);
            }

            var stack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { titleRow } };
            if (sel)
                stack.Children.Add(new TextBlock { Text = item.Type == MenuNodeType.Category ? $"{item.Children.Count(c => c.IsEnabled)} item(s)" : DescOf(item), FontSize = 13, Opacity = 0.75, Foreground = TextBrush });

            var iconSize = sel ? Math.Clamp(h * 0.09, 56, 90) : Math.Clamp(h * 0.052, 34, 50);
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{(int)(iconSize + 16)},*"), VerticalAlignment = VerticalAlignment.Center };
            var icon = IconFor(item, iconSize);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            grid.Children.Add(icon);
            Grid.SetColumn(stack, 1);
            grid.Children.Add(stack);

            var row = new Border
            {
                Width = Math.Min(w1(), 720),
                Height = iconSize + 10,
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                IsEnabled = _vm?.IsNodeAvailable(item) ?? true,
                Child = grid
            };
            var captured = i;
            row.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
                    return;
                if (captured == _cIndex)
                    ActivateCurrent();
                else
                {
                    _cIndex = captured;
                    PlayHover();
                    Layout(animate: false);
                }
            };
            Canvas.SetLeft(row, anchor - ((iconSize + 16) / 2));
            Canvas.SetTop(row, y - ((iconSize + 10) / 2));
            _stage.Children.Add(row);
            _listRows.Add(row);
            var final = sel ? 1.0 : Math.Max(0.25, 0.62 - (Math.Abs(d) * 0.08));
            if (focusChanged && _animate)
                Appear(row, final, 10);
            else
                row.Opacity = final;
        }

        double w1() => W - anchor - 40;
    }

    // ── Xbox 360 ─────────────────────────────────────────────────────────────

    // ── Xbox 360: the blades dashboard ───────────────────────────────────────

    private int _bladeFirst;
    private string _bladeKey = string.Empty;

    /// <summary>
    /// The classic Xbox 360 "blades" look: tall glossy green blades side by side, each named by a vertical lower-case label; the focused blade
    /// opens into a light panel with a list of its entries (icon + name), the highlighted entry in green with white text.
    /// Left / right changes blade, up / down moves in the list.
    /// </summary>
    private void LayoutBlades()
    {
        var w = W;
        var h = H;
        var n = _nodes.Count;
        if (n == 0)
            return;

        var top = h * 0.11;
        var bladeH = h * 0.80;
        var gap = 5.0;
        var activeW = Math.Min(w * 0.46, 780);
        // more categories than fit: only a window of blades around the open one is shown (the window slides with the selection)
        var avail = w - activeW - (w * 0.08);
        var maxBlades = Math.Max(2, 1 + (int)Math.Floor(avail / (42 + gap)));
        if (_index < _bladeStart) _bladeStart = _index;
        if (_index >= _bladeStart + maxBlades) _bladeStart = _index - maxBlades + 1;
        _bladeStart = Math.Max(0, Math.Min(_bladeStart, Math.Max(0, n - maxBlades)));
        var shown = Math.Min(n, maxBlades);
        var slim = Math.Clamp((w - activeW - (w * 0.08) - (shown * gap)) / Math.Max(1, shown - 1), 42, 108);
        var green = Parse(_p.Card, Color.Parse("#0E8A14"));
        Color Mix(Color c, double t) => Color.FromRgb((byte)Math.Clamp(c.R + ((255 - c.R) * t), 0, 255), (byte)Math.Clamp(c.G + ((255 - c.G) * t), 0, 255), (byte)Math.Clamp(c.B + ((255 - c.B) * t), 0, 255));
        Color Dark(Color c, double t) => Color.FromRgb((byte)(c.R * (1 - t)), (byte)(c.G * (1 - t)), (byte)(c.B * (1 - t)));

        var x = w * 0.04;
        var activeX = x;
        for (var i = 0; i < n; i++)
        {
            var blade = _nav[i];
            if (i < _bladeStart || i >= _bladeStart + shown)
            {
                blade.IsVisible = false;
                continue;
            }

            blade.IsVisible = true;
            var active = i == _index;
            var bw = active ? activeW : slim;
            blade.Width = bw;
            blade.Height = bladeH;
            blade.Padding = new Thickness(0);
            blade.ClipToBounds = true;
            blade.CornerRadius = new CornerRadius(22, 22, 0, 0);
            blade.BorderBrush = Brushes.White;
            blade.BorderThickness = new Thickness(active && _zone == Zone.Nav ? 3 : 0);
            blade.BoxShadow = new BoxShadows(new BoxShadow { Blur = active ? 34 : 14, Color = Color.FromArgb(active ? (byte)110 : (byte)70, 0, 0, 0), OffsetX = 0, OffsetY = 6 });
            blade.Background = active
                ? new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(Color.FromRgb(246, 248, 246), 0), new GradientStop(Color.FromRgb(206, 212, 206), 1) }
                }
                : new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(Mix(green, 0.28), 0), new GradientStop(green, 0.45), new GradientStop(Dark(green, 0.4), 1) }
                };

            var name = _nodes[i].Name.ToLowerInvariant();
            if (active)
            {
                activeX = x;
                blade.Child = new Grid
                {
                    Children =
                    {
                        new TextBlock { Text = name, FontSize = Math.Clamp(h * 0.046, 26, 46), FontWeight = FontWeight.Light, Foreground = new SolidColorBrush(Color.FromRgb(58, 64, 58)), Margin = new Thickness(26, 14, 0, 0), VerticalAlignment = VerticalAlignment.Top, TextTrimming = TextTrimming.CharacterEllipsis },
                        new Border { Height = 2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(22, h * 0.095, 22, 0), Background = new SolidColorBrush(Color.FromArgb(70, 40, 60, 40)) }
                    }
                };
            }
            else
            {
                blade.Child = new LayoutTransformControl
                {
                    LayoutTransform = new RotateTransform(90),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness((bw / 2) + (Math.Clamp(h * 0.03, 18, 30) / 2.0), 18, 0, 0),
                    Child = new TextBlock { Text = name, FontSize = Math.Clamp(h * 0.03, 18, 30), FontWeight = FontWeight.Light, Foreground = Brushes.White, Opacity = 0.92, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = bladeH * 0.8 }
                };
            }

            blade.ZIndex = active ? 2 : 1;
            Place(blade, x, top, 1.0, 1.0);
            blade.IsEnabled = _vm?.IsNodeAvailable(_nodes[i]) ?? true;
            x += bw + gap;
        }

        // the entries of the open blade
        var rowH = Math.Clamp(h * 0.072, 44, 68);
        var listTop = top + (h * 0.115);
        var listH = bladeH - (h * 0.115) - 20;
        var visible = Math.Max(1, (int)(listH / rowH));
        var key = $"{_index}|{_vm?.OpenRingCategories.Count}|{_nodes.Count}|{(int)w}x{(int)h}";
        if (key != _bladeKey)
        {
            _bladeKey = key;
            ClearContent();
            _contentKey = key;
            _bladeFirst = 0;
            var items = ChildrenOfCurrent();
            for (var i = 0; i < items.Count && i < 80; i++)
            {
                var r = new Rect(activeX + 14, listTop + (i * rowH), activeW - 28, rowH - 4);
                var row = MakeBladeRow(items[i], r.Width, r.Height);
                _rects.Add(r);
                var captured = i;
                row.PointerPressed += (_, e) => ContentClicked(row, captured, e);
                HoverFocus(row, () => FocusContent(captured));
                _stage.Children.Add(row);
                _content.Add(row);
            }

            if (items.Count == 0 && CurrentNav is { } leaf)
            {
                var hint = new TextBlock { Text = ActionText(leaf, _look.PlayText), FontSize = 22, FontWeight = FontWeight.Light, Foreground = new SolidColorBrush(Color.FromRgb(70, 78, 70)), IsHitTestVisible = false };
                Canvas.SetLeft(hint, activeX + 28);
                Canvas.SetTop(hint, listTop + 8);
                _stage.Children.Add(hint);
                _extras.Add(hint);
            }
        }

        if (_content.Count == 0)
            _zone = _zone == Zone.Top ? Zone.Top : Zone.Nav;
        _cIndex = Math.Clamp(_cIndex, 0, Math.Max(0, _content.Count - 1));
        if (_cIndex < _bladeFirst)
            _bladeFirst = _cIndex;
        else if (_cIndex >= _bladeFirst + visible)
            _bladeFirst = _cIndex - visible + 1;
        _bladeFirst = Math.Clamp(_bladeFirst, 0, Math.Max(0, _content.Count - visible));

        for (var i = 0; i < _content.Count; i++)
        {
            var row = (Border)_content[i];
            var sel = _zone == Zone.Content && i == _cIndex;
            StyleBladeRow(row, sel, green);
            var inWindow = i >= _bladeFirst && i < _bladeFirst + visible;
            row.IsVisible = inWindow;
            Canvas.SetLeft(row, _rects[i].X);
            Canvas.SetTop(row, _rects[i].Y - (_bladeFirst * rowH));
            row.ZIndex = 3;
        }

        LayoutTopMenu();
    }

    private Border MakeBladeRow(MenuNode node, double w, double h)
    {
        var text = new TextBlock
        {
            Text = node.Name,
            FontSize = Math.Clamp(h * 0.4, 15, 26),
            FontWeight = FontWeight.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var icon = ProportionalIcon(node, 0.78);
        icon.Width = icon.Height = h - 8;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 14, Margin = new Thickness(10, 0, 10, 0) };
        grid.Children.Add(icon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        if (node.Type == MenuNodeType.Category)
        {
            var chevron = new PathIcon { Data = BuiltInIcons.GetGeometry("ui:chevron_right"), Width = 14, Height = 14, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(chevron, 2);
            grid.Children.Add(chevron);
        }

        return new Border
        {
            Width = w,
            Height = h,
            CornerRadius = new CornerRadius(3),
            Cursor = new Cursor(StandardCursorType.Hand),
            IsEnabled = _vm?.IsNodeAvailable(node) ?? true,
            Tag = grid,
            Child = grid
        };
    }

    private static void StyleBladeRow(Border row, bool selected, Color green)
    {
        row.Background = selected
            ? new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromRgb((byte)Math.Min(255, green.R + 60), (byte)Math.Min(255, green.G + 60), (byte)Math.Min(255, green.B + 60)), 0),
                    new GradientStop(green, 0.5),
                    new GradientStop(Color.FromRgb((byte)(green.R * 0.7), (byte)(green.G * 0.7), (byte)(green.B * 0.7)), 1)
                }
            }
            : Brushes.Transparent;
        if (row.Tag is Grid g)
        {
            IBrush ink = selected ? Brushes.White : new SolidColorBrush(Color.FromRgb(52, 58, 52));
            foreach (var t in g.Children.OfType<TextBlock>()) t.Foreground = ink;
            foreach (var pi in g.Children.OfType<PathIcon>()) pi.Foreground = ink;
        }
    }

    // ── Sidebar launchers ────────────────────────────────────────────────────

    private void StyleNavItems()
    {
        for (var i = 0; i < _nav.Count; i++)
        {
            var selected = i == _index;
            var item = _nav[i];
            var emphasis = selected && _zone == Zone.Nav;
            item.Background = selected ? new SolidColorBrush(Color.FromArgb((byte)(emphasis ? 70 : 38), 255, 255, 255)) : Brushes.Transparent;
            item.BorderBrush = selected ? Accent : Brushes.Transparent;
            item.Opacity = selected ? 1.0 : 0.72;
        }
    }

    private void LayoutSidebar()
    {
        var sideW = _look.SidebarWidth;
        if (_side is not null)
        {
            _side.Height = H;
            Canvas.SetLeft(_side, 0);
            Canvas.SetTop(_side, 0);
        }

        StyleNavItems();
        if (_navList is not null)
        {
            const double rowStep = 58;          // 54 high + 4 spacing
            var room = Math.Max(rowStep, H - 120 - 70);
            var visibleRows = Math.Max(1, (int)Math.Floor(room / rowStep));
            if (_index < _navFirst) _navFirst = _index;
            if (_index >= _navFirst + visibleRows) _navFirst = _index - visibleRows + 1;
            _navFirst = Math.Max(0, Math.Min(_navFirst, Math.Max(0, _nav.Count - visibleRows)));
            _navList.Margin = new Thickness(0, -_navFirst * rowStep, 0, 0);
        }

        var x0 = sideW + 56;
        RebuildSidebarContent(x0);
    }

    private void RebuildSidebarContent(double x0)
    {
        var key = $"{_index}|{_vm?.OpenRingCategories.Count}|{_nodes.Count}|{(int)W}x{(int)H}";
        var keep = key == _contentKey;
        if (!keep)
            ClearContent();
        _contentKey = key;

        var node = CurrentNav;
        if (node is null)
            return;

        var items = ChildrenOfCurrent();
        _cIndex = Math.Clamp(_cIndex, 0, Math.Max(0, items.Count - 1));
        var width = W - x0 - 56;

        if (_look.Content == Kind.Grid)
        {
            if (!keep)
            {
                var title = new TextBlock { Text = node.Name, FontSize = 30, FontWeight = FontWeight.SemiBold, Foreground = TextBrush, IsHitTestVisible = false };
                Canvas.SetLeft(title, x0);
                Canvas.SetTop(title, 112);
                _stage.Children.Add(title);
                _extras.Add(title);
                Appear(title, 1.0, 8);

                var kh = Math.Clamp(H / 900.0, 0.45, 2.2);
                var pw = Tile * kh;
                var ph = Tile * kh * _look.Aspect;
                var gap = 18.0;
                BuildTileGrid(items, x0 - 12, 150, width + 24, Math.Max(120, H - 150 - 70), pw, ph, gap);
            }

            for (var i = 0; i < _content.Count; i++)
            {
                var sel = _zone == Zone.Content && i == _cIndex;
                Select((Border)_content[i], sel, 3);
                _content[i].ZIndex = sel ? 5 : 0;
            }

            ScrollViewportToSelection(horizontal: false);
        }
        else if (_look.Content == Kind.Store)
        {
            // Epic: a wide featured banner for the focused entry, and its apps as portrait posters in rows under it
            if (!keep)
            {
                BuildHero(node, items, x0, width, HeroMode.Banner);
                var bannerH = Math.Min(H * 0.30, 240);
                var kh = Math.Clamp(H / 900.0, 0.45, 2.2);
                var pw = Math.Max(110, Tile * 0.78 * kh);
                var ph = pw * _look.Aspect;
                var vpY = 110 + bannerH + 18;
                BuildTileGrid(items, x0 - 12, vpY, width + 24, Math.Max(120, H - vpY - 66), pw, ph, 16);
            }

            for (var i = 0; i < _content.Count; i++)
            {
                var sel = _zone == Zone.Content && i == _cIndex;
                Select((Border)_content[i], sel, 3);
                _content[i].ZIndex = sel ? 5 : 0;
            }

            if (_heroButton is not null)
            {
                var on = _zone == Zone.Hero;
                _heroButton.BorderBrush = Brushes.White;
                _heroButton.BorderThickness = new Thickness(on ? 3 : 0);
                _heroButton.RenderTransform = Scale(on ? 1.06 : 1.0);
            }

            ScrollViewportToSelection(horizontal: false);
        }
        else
        {
            // Hero card for the focused entry, plus a row of its children.
            if (!keep)
                BuildHero(node, items, x0, width);

            for (var i = 0; i < _content.Count; i++)
            {
                var sel = _zone == Zone.Content && i == _cIndex && items.Count > 0 && !ReferenceEquals(items[0], node);
                Select((Border)_content[i], sel, 3);
            }

            if (_heroButton is not null)
            {
                var on = _zone == Zone.Hero;
                _heroButton.BorderBrush = Brushes.White;
                _heroButton.BorderThickness = new Thickness(on ? 3 : 0);
                _heroButton.RenderTransform = Scale(on ? 1.06 : 1.0);
            }

            ScrollViewportToSelection(horizontal: true);
        }
    }

    /// <summary>A clipped box with the tiles of a folder in rows and columns; it scrolls with the selection (see <see cref="ScrollViewportToSelection"/>).</summary>
    private void BuildTileGrid(List<MenuNode> items, double vpX, double vpY, double vpW, double vpH, double pw, double ph, double gap, bool wideLabels = false)
    {
        var cols = Math.Max(1, (int)Math.Floor((vpW - 24 + gap) / (pw + gap)));
        _rects.Clear();
        _viewport = new Canvas { Width = vpW, Height = vpH, ClipToBounds = true };
        Canvas.SetLeft(_viewport, vpX);
        Canvas.SetTop(_viewport, vpY);
        _stage.Children.Add(_viewport);
        _extras.Add(_viewport);
        for (var i = 0; i < items.Count; i++)
        {
            var tile = MakeTile(items[i], pw, ph, label: true, fontSize: wideLabels ? 16 : 14, coverSlot: true);
            var r = new Rect(12 + ((i % cols) * (pw + gap)), 20 + ((i / cols) * (ph + gap + 6)), pw, ph);
            _rects.Add(r);
            Canvas.SetLeft(tile, r.X);
            Canvas.SetTop(tile, r.Y);
            var captured = i;
            tile.PointerPressed += (_, e) => ContentClicked(tile, captured, e);
            HoverFocus(tile, () => FocusContent(captured));
            _viewport.Children.Add(tile);
            _content.Add(tile);
            Appear(tile, 1.0, 16);
        }
    }

    /// <summary>Slides the content box (vertical grid or horizontal row) so the chosen tile is always fully on screen.</summary>
    private void ScrollViewportToSelection(bool horizontal)
    {
        if (_viewport is null || _rects.Count != _content.Count || _rects.Count == 0)
            return;
        var extent = horizontal ? _viewport.Width : _viewport.Height;
        if (_zone == Zone.Content && _cIndex >= 0 && _cIndex < _rects.Count)
        {
            var r = _rects[_cIndex];
            var lo = horizontal ? r.Left : r.Top;
            var hi = horizontal ? r.Right : r.Bottom;
            if (hi - _viewScroll > extent - 12) _viewScroll = hi - extent + 12;
            if (lo - _viewScroll < 12) _viewScroll = lo - 12;
        }

        var maxScroll = Math.Max(0, (horizontal ? _rects.Max(r => r.Right) : _rects.Max(r => r.Bottom)) + 12 - extent);
        _viewScroll = Math.Max(0, Math.Min(_viewScroll, maxScroll));
        for (var i = 0; i < _content.Count; i++)
        {
            Canvas.SetLeft(_content[i], _rects[i].X - (horizontal ? _viewScroll : 0));
            Canvas.SetTop(_content[i], _rects[i].Y - (horizontal ? 0 : _viewScroll));
        }
    }

    private Border? _heroButton;

    private enum HeroMode { Card, Banner, FullBleed }

    private void BuildHero(MenuNode node, List<MenuNode> items, double x0, double width, HeroMode mode = HeroMode.Card, double top = 110)
    {
        var heroH = mode switch
        {
            HeroMode.Banner => Math.Min(H * 0.30, 240),
            HeroMode.FullBleed => Math.Max(240, H - top - 70),
            _ => Math.Min(H * 0.5, 440)
        };
        var accent = AccentColor;
        var hero = new Border
        {
            Width = width,
            Height = heroH,
            CornerRadius = mode == HeroMode.FullBleed ? new CornerRadius(0) : new CornerRadius(Radius + 2),
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(255, TileColor(node).R, TileColor(node).G, TileColor(node).B), 0),
                    new GradientStop(Color.FromArgb(255, (byte)(accent.R * 0.45), (byte)(accent.G * 0.45), (byte)(accent.B * 0.45)), 1)
                }
            },
            IsHitTestVisible = true
        };

        var heroCover = CoverImage(node);
        // The hero shows the cover art; without one it is plain colour. The icon is only a small badge, never a stand-in for the cover.
        Control icon = heroCover is null ? new Border() : new Border();
        var heroBadge = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(20),
            Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(22),
            Child = IconFor(node, 34)
        };

        _heroButton = new Border
        {
            Padding = new Thickness(44, 14),
            CornerRadius = new CornerRadius(Math.Max(2, Radius)),
            Background = ActionBrush(node),
            BorderBrush = Brushes.White,
            RenderTransformOrigin = RelativePoint.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = ActionText(node, _look.PlayText),
                FontSize = 22,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White
            }
        };
        _heroButton.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_heroButton).Properties.IsLeftButtonPressed)
                ActivateNav();
        };

        var info = new StackPanel
        {
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(40, 0, 40, mode == HeroMode.FullBleed ? Math.Min(Tile, 190) + 84 : 36),
            Children =
            {
                new TextBlock { Text = node.Name, FontSize = mode == HeroMode.Banner ? 34 : 44, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = node.Type == MenuNodeType.Category ? $"{node.Children.Count} item(s)" : GameInfoDisplay.Both(node) ?? "Ready to launch", FontSize = 16, Opacity = 0.85, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = GameInfoDisplay.Summary(node) ?? string.Empty, IsVisible = GameInfoDisplay.Summary(node) is not null && mode != HeroMode.Banner, FontSize = 14, Opacity = 0.75, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 3, MaxWidth = 760, TextTrimming = TextTrimming.CharacterEllipsis },
                _heroButton
            }
        };

        var heroGrid = new Grid();
        if (heroCover is not null)
        {
            hero.ClipToBounds = true;
            heroGrid.Children.Add(heroCover);
            heroGrid.Children.Add(new Border
            {
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                    EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.35), new GradientStop(Color.FromArgb(200, 0, 0, 0), 1) }
                }
            });
        }
        heroGrid.Children.Add(heroBadge);
        heroGrid.Children.Add(info);
        hero.Child = heroGrid;
        ProtonBadge.AddTo(hero, node, _vm?.Settings, 1.4);
        Canvas.SetLeft(hero, x0);
        Canvas.SetTop(hero, top);
        _stage.Children.Add(hero);
        _extras.Add(hero);
        Appear(hero, 1.0, 12);

        if (mode == HeroMode.Banner)
            return;                      // the banner stands alone: the apps are a grid under it

        if (mode == HeroMode.FullBleed && node.Type == MenuNodeType.Category && items.Count > 0)
        {
            // the apps as a row of tiles lying over the bottom of the picture
            var tsf = Math.Min(Tile, 190);
            _rects.Clear();
            _viewport = new Canvas { Width = width, Height = tsf + 30, ClipToBounds = true };
            Canvas.SetLeft(_viewport, x0);
            Canvas.SetTop(_viewport, top + heroH - tsf - 40);
            _stage.Children.Add(_viewport);
            _extras.Add(_viewport);
            for (var i = 0; i < items.Count; i++)
            {
                var tile = MakeTile(items[i], tsf, tsf, label: true, fontSize: 13);
                var r = new Rect(40 + (i * (tsf + 14)), 14, tsf, tsf);
                _rects.Add(r);
                Canvas.SetLeft(tile, r.X);
                Canvas.SetTop(tile, r.Y);
                var captured = i;
                tile.PointerPressed += (_, e) => ContentClicked(tile, captured, e);
                HoverFocus(tile, () => FocusContent(captured));
                _viewport.Children.Add(tile);
                _content.Add(tile);
                Appear(tile, 1.0, 12);
            }

            return;
        }

        if (node.Type == MenuNodeType.Category && items.Count > 0)
        {
            var label = new TextBlock { Text = "In this folder", FontSize = 16, FontWeight = FontWeight.SemiBold, Opacity = 0.8, Foreground = TextBrush };
            Canvas.SetLeft(label, x0);
            Canvas.SetTop(label, 110 + heroH + 20);
            _stage.Children.Add(label);
            _extras.Add(label);

            var ts = Math.Min(Tile, Math.Max(80, H - (110 + heroH + 90) - 90));
            var gap = 14.0;
            _rects.Clear();
            // a clipped row: many apps slide sideways instead of running off the right edge
            _viewport = new Canvas { Width = width + 24, Height = ts + 30, ClipToBounds = true };
            Canvas.SetLeft(_viewport, x0 - 12);
            Canvas.SetTop(_viewport, 110 + heroH + 52 - 14);
            _stage.Children.Add(_viewport);
            _extras.Add(_viewport);
            for (var i = 0; i < items.Count; i++)
            {
                var tile = MakeTile(items[i], ts, ts, label: true, fontSize: 13);
                var r = new Rect(12 + (i * (ts + gap)), 14, ts, ts);
                _rects.Add(r);
                Canvas.SetLeft(tile, r.X);
                Canvas.SetTop(tile, r.Y);
                var captured = i;
                tile.PointerPressed += (_, e) => ContentClicked(tile, captured, e);
                HoverFocus(tile, () => FocusContent(captured));
                _viewport.Children.Add(tile);
                _content.Add(tile);
                Appear(tile, 1.0, 12);
            }
        }
    }

    private void ContentClicked(Border tile, int index, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
            return;
        if (_zone == Zone.Content && index == _cIndex)
        {
            ActivateCurrent();
            return;
        }

        _zone = Zone.Content;
        _cIndex = index;
        PlayHover();
        Layout(animate: false);
    }

    private void ClearContent()
    {
        foreach (var c in _content.Concat(_extras))
            (c.Parent as Panel)?.Children.Remove(c);
        _viewport = null;
        _viewScroll = 0;
        _content.Clear();
        _extras.Clear();
        _rects.Clear();
        _heroButton = null;
    }

    // ── Steam / Rockstar / Ubisoft / Battle.net (tabs + capsules / cards / picture) ───────────
    /// <summary>
    /// Xbox 360 (2012 dashboard): the category names large across the top, and the open category as a mosaic of flat tiles - small
    /// ones around a big featured one - that slides sideways. The chosen tile gets a white frame.
    /// </summary>
    private void LayoutMetro(double left, double stripY)
    {
        var key = $"{_index}|{_vm?.OpenRingCategories.Count}|{_nodes.Count}|{(int)W}x{(int)H}";
        var keep = key == _contentKey;
        if (!keep)
            ClearContent();
        _contentKey = key;

        var items = ChildrenOfCurrent();
        _cIndex = Math.Clamp(_cIndex, 0, Math.Max(0, items.Count - 1));
        if (!keep)
        {
            var vpY = stripY + Math.Clamp(H * 0.058, 30, 62) * 1.7 + 10;
            var vpH = Math.Max(200, H - vpY - 84);
            var cellH = (vpH - 44) / 3.0;
            var cellW = cellH * 1.3;
            BuildMetroMosaic(items, left - 14, vpY, W - left + 14, vpH, cellW, cellH, 8);
        }

        for (var i = 0; i < _content.Count; i++)
        {
            var sel = _zone == Zone.Content && i == _cIndex;
            Select((Border)_content[i], sel, 4);
            _content[i].ZIndex = sel ? 5 : 0;
        }

        ScrollViewportToSelection(horizontal: true);
    }

    // one "page" of the mosaic: column, row, columns wide, rows high (4 columns x 3 rows, nine tiles)
    private static readonly (int C, int R, int W, int H)[] MetroPage =
    {
        (0, 0, 1, 1), (0, 1, 1, 1), (0, 2, 1, 1),      // left column
        (1, 0, 2, 2),                                  // the big featured tile
        (3, 0, 1, 1), (3, 1, 1, 1),                    // right column
        (1, 2, 1, 1), (2, 2, 1, 1), (3, 2, 1, 1)       // bottom row
    };

    private void BuildMetroMosaic(List<MenuNode> items, double vpX, double vpY, double vpW, double vpH, double cw, double ch, double gap)
    {
        _rects.Clear();
        _viewport = new Canvas { Width = vpW, Height = vpH, ClipToBounds = true };
        Canvas.SetLeft(_viewport, vpX);
        Canvas.SetTop(_viewport, vpY);
        _stage.Children.Add(_viewport);
        _extras.Add(_viewport);
        var pageW = (4 * cw) + (4 * gap) + (cw * 0.15);
        for (var i = 0; i < items.Count; i++)
        {
            var page = i / MetroPage.Length;
            var (c, r, cs, rs) = MetroPage[i % MetroPage.Length];
            var rect = new Rect(14 + (page * pageW) + (c * (cw + gap)), 22 + (r * (ch + gap)), (cs * cw) + ((cs - 1) * gap), (rs * ch) + ((rs - 1) * gap));
            var big = cs > 1;
            var tile = MakeTile(items[i], rect.Width, rect.Height, label: true, fontSize: big ? 24 : 17, coverSlot: true);
            _rects.Add(rect);
            Canvas.SetLeft(tile, rect.X);
            Canvas.SetTop(tile, rect.Y);
            var captured = i;
            tile.PointerPressed += (_, e) => ContentClicked(tile, captured, e);
            HoverFocus(tile, () => FocusContent(captured));
            _viewport.Children.Add(tile);
            _content.Add(tile);
            Appear(tile, 1.0, 16);
        }
    }

    /// <summary>Ubisoft Connect: tabs on top, the apps of the open tab as a wall of wide cards that scrolls down.</summary>
    private void LayoutTopTabsGrid(double left, double stripY)
    {
        var key = $"{_index}|{_vm?.OpenRingCategories.Count}|{_nodes.Count}|{(int)W}x{(int)H}";
        var keep = key == _contentKey;
        if (!keep)
            ClearContent();
        _contentKey = key;

        var items = ChildrenOfCurrent();
        _cIndex = Math.Clamp(_cIndex, 0, Math.Max(0, items.Count - 1));
        if (!keep)
        {
            var kh = Math.Clamp(H / 900.0, 0.45, 2.2);
            var vpY = stripY + 62;
            var pw = Math.Max(220, Tile * 1.7 * kh);
            BuildTileGrid(items, left - 12, vpY, W - (2 * left) + 24, Math.Max(120, H - vpY - 66), pw, pw * _look.Aspect, 18, wideLabels: true);
        }

        for (var i = 0; i < _content.Count; i++)
        {
            var sel = _zone == Zone.Content && i == _cIndex;
            Select((Border)_content[i], sel, 3);
            _content[i].ZIndex = sel ? 5 : 0;
        }

        ScrollViewportToSelection(horizontal: false);
    }

    /// <summary>Battle.net: tabs on top and one picture across the whole screen with the name and a big button, the apps lying over its bottom edge.</summary>
    private void LayoutTopTabsHero(double stripY)
    {
        var key = $"{_index}|{_vm?.OpenRingCategories.Count}|{_nodes.Count}|{(int)W}x{(int)H}";
        var keep = key == _contentKey;
        if (!keep)
            ClearContent();
        _contentKey = key;

        var node = CurrentNav;
        if (node is null)
            return;
        var items = ChildrenOfCurrent();
        _cIndex = Math.Clamp(_cIndex, 0, Math.Max(0, items.Count - 1));
        if (!keep)
            BuildHero(node, items, 0, W, HeroMode.FullBleed, stripY + 54);

        var hasTiles = node.Type == MenuNodeType.Category && _content.Count > 0;
        for (var i = 0; i < _content.Count; i++)
        {
            var sel = _zone == Zone.Content && i == _cIndex && hasTiles;
            Select((Border)_content[i], sel, 3);
        }

        if (_heroButton is not null)
        {
            var on = _zone == Zone.Hero;
            _heroButton.BorderBrush = Brushes.White;
            _heroButton.BorderThickness = new Thickness(on ? 3 : 0);
            _heroButton.RenderTransform = Scale(on ? 1.06 : 1.0);
        }

        ScrollViewportToSelection(horizontal: true);
    }


    private void LayoutTopTabs()
    {
        var w = W;
        var metro = Style == MenuStyleMode.Xbox360;
        var left = metro ? Math.Max(110, w * 0.075) : Math.Max(64, w * 0.05);
        var stripY = metro ? Math.Max(56, H * 0.065) : Math.Max(104, H * 0.13);

        for (var i = 0; i < _nav.Count; i++)
        {
            var selected = i == _index;
            var emphasis = selected && _zone == Zone.Nav;
            var tab = _nav[i];
            tab.BorderBrush = selected && !metro ? Accent : Brushes.Transparent;
            tab.Background = emphasis && Style != MenuStyleMode.RockstarLauncher && !metro ? new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)) : Brushes.Transparent;
            tab.Opacity = selected ? 1.0 : metro ? 0.5 : 0.68;
        }

        if (_tabStrip is not null && _tabClip is not null)
        {
            // more tabs than fit: the strip slides so the chosen tab is always on screen
            var clipW = metro ? Math.Max(200, w - left - 260) : Math.Max(200, w - (2 * left));
            _tabClip.Width = clipW;
            Canvas.SetLeft(_tabClip, left);
            _tabClip.Height = metro ? Math.Clamp(H * 0.058, 30, 62) * 1.7 : 54;
            Canvas.SetTop(_tabClip, stripY - 4);
            var tx = 0.0;
            var selLeft = 0.0;
            var selRight = 0.0;
            for (var i = 0; i < _nav.Count; i++)
            {
                _nav[i].Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                var tw = _nav[i].DesiredSize.Width;
                if (i == _index) { selLeft = tx; selRight = tx + tw; }
                tx += tw + 10;
            }

            if (selRight - _tabScroll > clipW - 8) _tabScroll = selRight - clipW + 8;
            if (selLeft - _tabScroll < 0) _tabScroll = selLeft;
            _tabScroll = Math.Max(0, Math.Min(_tabScroll, Math.Max(0, tx - clipW)));
            Canvas.SetLeft(_tabStrip, -_tabScroll);
            Canvas.SetTop(_tabStrip, 4);
        }

        if (metro) { LayoutMetro(left, stripY); return; }
        if (_look.Content == Kind.Grid) { LayoutTopTabsGrid(left, stripY); return; }
        if (_look.Content == Kind.Hero) { LayoutTopTabsHero(stripY); return; }

        var key = $"{_index}|{_vm?.OpenRingCategories.Count}|{_nodes.Count}|{(int)W}x{(int)H}";
        var keep = key == _contentKey;
        if (!keep)
            ClearContent();
        _contentKey = key;

        var items = ChildrenOfCurrent();
        _cIndex = Math.Clamp(_cIndex, 0, Math.Max(0, items.Count - 1));
        var kh = Math.Clamp(H / 900.0, 0.45, 2.2);
        var rock = Style == MenuStyleMode.RockstarLauncher;
        // Rockstar: a wall of tall posters (Steam keeps its wide capsules)
        var cw = rock ? Tile * 0.92 * kh : Tile * 1.62 * kh;
        var ch = rock ? Tile * 1.42 * kh : Tile * _look.Aspect * 1.2 * kh;
        var gap = Style == MenuStyleMode.SteamBigPicture ? 22.0 : rock ? 12.0 : 16.0;
        var rowY = rock ? stripY + 70 : (H * 0.5) - (ch / 2.0) + 10;

        if (!keep)
        {
            for (var i = 0; i < items.Count; i++)
            {
                var tile = MakeTile(items[i], cw, ch, label: Style != MenuStyleMode.SteamBigPicture, fontSize: 17, coverSlot: true);
                tile.Opacity = 0;
                tile.IsVisible = false;           // placed (not animated) the first time, so it never flies in from the top-left corner
                var captured = i;
                tile.PointerPressed += (_, e) => ContentClicked(tile, captured, e);
                HoverFocus(tile, () => FocusContent(captured));
                _stage.Children.Add(tile);
                _content.Add(tile);
            }
        }

        // Focused capsule near the left edge, the others follow (like Steam's row); everything glides when the focus moves.
        for (var i = 0; i < _content.Count; i++)
        {
            var tile = (Border)_content[i];
            var offset = i - _cIndex;
            var sel = _zone == Zone.Content && offset == 0;
            var x = left + (offset * (cw + gap)) + (offset > 0 ? cw * 0.08 : 0);
            if (x < -cw * 1.2 || x > w + cw)
            {
                tile.IsVisible = false;
                continue;
            }

            Select(tile, sel, Style == MenuStyleMode.SteamBigPicture ? 4 : 3, glow: Style == MenuStyleMode.SteamBigPicture);
            tile.BorderBrush = Style == MenuStyleMode.SteamBigPicture ? Brushes.White : Accent;
            tile.ZIndex = offset == 0 ? 10 : 0;
            Place(tile, x, rowY, offset == 0 ? (sel ? 1.1 : 1.04) : 1.0, offset < 0 ? 0.3 : 1.0);
        }

        // Title under the focused capsule (and a Play pill for Rockstar / Ubisoft).
        if (items.Count > 0)
        {
            var focus = items[Math.Clamp(_cIndex, 0, items.Count - 1)];
            if (_caption is null || !_stage.Children.Contains(_caption))
            {
                _caption = new TextBlock { FontSize = 30, FontWeight = FontWeight.SemiBold, IsHitTestVisible = false };
                _captionSub = new TextBlock { FontSize = 15, Opacity = 0.75, IsHitTestVisible = false };
                _stage.Children.Add(_caption);
                _stage.Children.Add(_captionSub);
            }

            var changed = _caption.Text != focus.Name;
            _caption.Text = Style == MenuStyleMode.RockstarLauncher ? focus.Name.ToUpperInvariant() : focus.Name;
            _caption.Foreground = TextBrush;
            _captionSub!.Foreground = TextBrush;
            _captionSub.Text = focus.Type == MenuNodeType.Category ? $"{focus.Children.Count} item(s)" : (GameInfoDisplay.Detail(focus) is { } gi ? ActionText(focus, _look.PlayText) + " · " + gi : ActionText(focus, _look.PlayText));
            Canvas.SetLeft(_caption, left);
            Canvas.SetTop(_caption, rowY + (ch * 1.1) + 34);
            Canvas.SetLeft(_captionSub, left);
            Canvas.SetTop(_captionSub, rowY + (ch * 1.1) + 76);
            if (rock)
            {
                // big uppercase name under the posters and a yellow PLAY button, like the Rockstar launcher's game page
                _caption.FontSize = 40;
                _caption.FontWeight = FontWeight.Black;
                _caption.FontStyle = FontStyle.Italic;
                Canvas.SetTop(_caption, rowY + (ch * 1.04) + 14);
                _captionSub.IsVisible = false;
                if (_rockPlay is null || !_stage.Children.Contains(_rockPlay))
                {
                    _rockPlayText = new TextBlock { FontWeight = FontWeight.Black, FontSize = 17, Foreground = Brushes.Black, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                    _rockPlay = new Border { Padding = new Thickness(30, 11), Child = _rockPlayText, IsHitTestVisible = false };
                    _stage.Children.Add(_rockPlay);
                }

                _rockPlay.Background = Accent;
                _rockPlayText!.Text = (focus.Type == MenuNodeType.Category ? "OPEN" : ActionText(focus, _look.PlayText)).ToUpperInvariant();
                Canvas.SetLeft(_rockPlay, left);
                Canvas.SetTop(_rockPlay, rowY + (ch * 1.04) + 72);
            }
            if (changed && _animate)
            {
                Appear(_caption, 1.0, 8);
                Appear(_captionSub, 0.75, 8);
            }
        }
    }

    // ── navigation ───────────────────────────────────────────────────────────

    private void Dir(MenuNavAction a)
    {
        if (a is not (MenuNavAction.Left or MenuNavAction.Right or MenuNavAction.Up or MenuNavAction.Down))
            return;

        var horizontal = a is MenuNavAction.Left or MenuNavAction.Right;
        var delta = a is MenuNavAction.Right or MenuNavAction.Down ? 1 : -1;

        switch (_look.Family)
        {
            case Family.Row:
            case Family.Mosaic: DirRow(horizontal, delta); break;
            case Family.Bar: DirBar(horizontal, delta); break;
            case Family.Blades: DirBlades(horizontal, delta); break;
            case Family.Sidebar: DirSidebar(a, horizontal, delta); break;
            default: DirTabs(horizontal, delta); break;
        }
    }

    private void Moved(bool animate = true)
    {
        PlayHover();
        Layout(animate);
    }

    private void TopNav(bool horizontal, int delta)
    {
        if (!horizontal)
        {
            // Nintendo: the round icons lie under the tiles, so Up goes back to the tiles; elsewhere they are above them and Down does
            if (IsNintendo || delta > 0)
            {
                _zone = Zone.Nav;
                Moved(false);
            }
            return;
        }

        var next = Math.Clamp(_topIndex + delta, 0, _topItems.Count - 1);
        if (next != _topIndex)
        {
            _topIndex = next;
            Moved(false);
        }
    }

    /// <summary>PS5 / PS4 / Xbox One: left-right along the tile row, down into the focused folder's cards, up to the top icons.</summary>
    private void DirRow(bool horizontal, int delta)
    {
        if (_zone == Zone.Top) { TopNav(horizontal, delta); return; }

        if (_zone == Zone.Content)
        {
            if (horizontal)
            {
                var next = Math.Clamp(_cIndex + delta, 0, Math.Max(0, _content.Count - 1));
                if (next != _cIndex) { _cIndex = next; Moved(false); }
            }
            else if (delta < 0) { _zone = Zone.Nav; Moved(false); }
            return;
        }

        if (!horizontal && IsNintendo)
        {
            // Nintendo home: Down (or Up) from the tiles reaches the round system icons (Manage, Settings, Notifications, Power ...); no folder cards are shown
            if (_topItems.Count > 0)
            {
                // Down: the round icons under the tiles; Up: the user's picture in the top-left corner (when there is one)
                var first = _topItems.FindIndex(t => !t.IsCorner);
                _zone = Zone.Top;
                _topIndex = delta < 0 ? 0 : (first >= 0 ? first : 0);
                Moved(false);
            }

            return;
        }

        if (!horizontal)
        {
            if (delta > 0 && _content.Count > 0) { _zone = Zone.Content; Moved(false); }
            else if (delta < 0 && _topItems.Count > 0)
            {
                _zone = Zone.Top;
                _topIndex = Math.Clamp(_topIndex, 0, _topItems.Count - 1);
                Moved(false);
            }
            return;
        }

        var move = Math.Clamp(_index + delta, 0, Math.Max(0, _nodes.Count - 1));
        if (move != _index)
        {
            _index = move;
            _cIndex = 0;
            Moved();
        }
    }

    /// <summary>Xbox 360: tabs left-right, down into the tile grid, arrows inside it, up from the first row back to the tabs.</summary>
    private void DirBlades(bool horizontal, int delta)
    {
        if (_nodes.Count == 0)
            return;

        if (_zone == Zone.Top) { TopNav(horizontal, delta); return; }

        if (_zone == Zone.Nav)
        {
            if (horizontal)
            {
                var move = Math.Clamp(_index + delta, 0, _nodes.Count - 1);
                if (move != _index) { _index = move; _cIndex = 0; Moved(false); }
            }
            else if (delta > 0 && _content.Count > 0) { _zone = Zone.Content; Moved(false); }
            else if (delta < 0 && _topItems.Count > 0) { _zone = Zone.Top; _topIndex = Math.Clamp(_topIndex, 0, _topItems.Count - 1); Moved(false); }
            return;
        }

        var target = NearestRect(_cIndex, horizontal ? delta : 0, horizontal ? 0 : delta);
        if (target >= 0) { _cIndex = target; Moved(false); }
        else if (!horizontal && delta < 0) { _zone = Zone.Nav; Moved(false); }
    }

    private void DirBar(bool horizontal, int delta)
    {
        if (_nodes.Count == 0)
            return;

        if (_zone == Zone.Top) { TopNav(horizontal, delta); return; }
        if (!horizontal && delta < 0 && _cIndex == 0 && _topItems.Count > 0)
        {
            _zone = Zone.Top;
            _topIndex = Math.Clamp(_topIndex, 0, _topItems.Count - 1);
            Moved(false);
            return;
        }

        if (horizontal)
        {
            var move = Math.Clamp(_index + delta, 0, _nodes.Count - 1);
            if (move == _index)
                return;
            _index = move;
            _cIndex = 0;
            Moved();
            return;
        }

        var count = ChildrenOfCurrent().Count;
        var next = Math.Clamp(_cIndex + delta, 0, Math.Max(0, count - 1));
        if (next == _cIndex)
            return;
        _cIndex = next;
        Moved(false);
    }

    private void DirTabs(bool horizontal, int delta)
    {
        if (_nodes.Count == 0)
            return;

        if (_zone == Zone.Top) { TopNav(horizontal, delta); return; }

        var heroKind = _look.Content == Kind.Hero;
        var gridKind = _look.Content == Kind.Grid;

        if (_zone == Zone.Nav)
        {
            if (!horizontal && delta < 0 && _topItems.Count > 0) { _zone = Zone.Top; _topIndex = 0; Moved(false); return; }
            if (horizontal)
            {
                var move = Math.Clamp(_index + delta, 0, _nodes.Count - 1);
                if (move != _index)
                {
                    _index = move;
                    _cIndex = 0;
                    Moved();
                }
            }
            else if (delta > 0 && heroKind)
            {
                _zone = Zone.Hero;                   // tabs -> the big picture's button -> the apps
                Moved(false);
            }
            else if (delta > 0 && ChildrenOfCurrent().Count > 0)
            {
                _zone = Zone.Content;
                Moved(false);
            }
            return;
        }

        if (_zone == Zone.Hero)
        {
            if (!horizontal && delta < 0) { _zone = Zone.Nav; Moved(false); }
            else if (!horizontal && delta > 0 && CurrentNav?.Type == MenuNodeType.Category && ChildrenOfCurrent().Count > 0) { _zone = Zone.Content; _cIndex = 0; Moved(false); }
            return;
        }

        if (gridKind)
        {
            var target = NearestRect(_cIndex, horizontal ? delta : 0, horizontal ? 0 : delta);
            if (target >= 0) { _cIndex = target; Moved(false); }
            else if (!horizontal && delta < 0) { _zone = Zone.Nav; Moved(false); }
            return;
        }

        if (heroKind && !horizontal)
        {
            if (delta < 0) { _zone = Zone.Hero; Moved(false); }
            return;
        }

        // content row
        if (horizontal)
        {
            var count = ChildrenOfCurrent().Count;
            var next = Math.Clamp(_cIndex + delta, 0, Math.Max(0, count - 1));
            if (next != _cIndex)
            {
                _cIndex = next;
                Moved();
            }
        }
        else if (delta < 0)
        {
            _zone = Zone.Nav;
            Moved(false);
        }
    }

    private void DirSidebar(MenuNavAction a, bool horizontal, int delta)
    {
        if (_nodes.Count == 0)
            return;

        if (_zone == Zone.Top) { TopNav(horizontal, delta); return; }
        if (_zone == Zone.Nav && !horizontal && delta < 0 && _index == 0 && _topItems.Count > 0) { _zone = Zone.Top; _topIndex = 0; Moved(false); return; }

        var hero = _look.Content is Kind.Hero or Kind.Store;          // a banner / card zone between the list and the apps
        var linear = _look.Content == Kind.Hero;                       // apps in one row (Store: a grid)
        var contentCount = ChildrenOfCurrent().Count;
        var hasChildren = CurrentNav?.Type == MenuNodeType.Category && contentCount > 0;

        switch (_zone)
        {
            case Zone.Nav:
                if (!horizontal)
                {
                    var move = Math.Clamp(_index + delta, 0, _nodes.Count - 1);
                    if (move != _index)
                    {
                        _index = move;
                        _cIndex = 0;
                        Moved(false);
                    }
                }
                else if (delta > 0)
                {
                    if (hero) { _zone = Zone.Hero; Moved(false); }
                    else if (contentCount > 0) { _zone = Zone.Content; Moved(false); }
                }
                break;

            case Zone.Hero:
                if (horizontal && delta < 0) { _zone = Zone.Nav; Moved(false); }
                else if (!horizontal && delta > 0 && hasChildren) { _zone = Zone.Content; _cIndex = 0; Moved(false); }
                break;

            default: // Content
                if (linear)
                {
                    if (horizontal)
                    {
                        var next = Math.Clamp(_cIndex + delta, 0, Math.Max(0, contentCount - 1));
                        if (next != _cIndex) { _cIndex = next; Moved(false); }
                    }
                    else if (delta < 0) { _zone = Zone.Hero; Moved(false); }
                }
                else
                {
                    var target = NearestRect(_cIndex, horizontal ? delta : 0, horizontal ? 0 : delta);
                    if (target >= 0) { _cIndex = target; Moved(false); }
                    else if (horizontal && delta < 0) { _zone = Zone.Nav; Moved(false); }
                    else if (!horizontal && delta < 0 && _look.Content == Kind.Store) { _zone = Zone.Hero; Moved(false); }
                }
                break;
        }
    }

    private int NearestRect(int from, int dx, int dy)
    {
        if (from < 0 || from >= _rects.Count)
            return -1;

        var f = _rects[from];
        var fc = new Point(f.X + (f.Width / 2), f.Y + (f.Height / 2));
        var best = -1;
        var bestScore = double.MaxValue;
        for (var i = 0; i < _rects.Count; i++)
        {
            if (i == from)
                continue;

            var r = _rects[i];
            var vx = r.X + (r.Width / 2) - fc.X;
            var vy = r.Y + (r.Height / 2) - fc.Y;
            var along = (dx * vx) + (dy * vy);
            if (along <= 4)
                continue;
            var across = Math.Abs(dx == 0 ? vx : vy);
            if (across > along)
                continue; // outside a 45 degree cone in the pressed direction
            var score = along + (across * 2.0);
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }

        return best;
    }

    private void ActivateNav()
    {
        var node = CurrentNav;
        if (node is null || _vm is null || !_vm.IsNodeAvailable(node))
            return;
        Launch(node);
    }

    private void Launch(MenuNode node)
    {
        if (_vm is null)
            return;
        PlayClick();
        if (ThemedPages && node.Type == MenuNodeType.App && node.StoreGame && DetailRequested is not null)
        {
            DetailRequested.Invoke(node);                           // a Store game opens its own page (the menu stays behind it)
            return;
        }

        if (node.Type == MenuNodeType.App && RadialLauncher.App.Services.Browser.BrowserService.WantsEmbedded(node.AppDetails, _vm.Settings))
        {
            BrowserRequested?.Invoke(node.AppDetails!.Command);        // opens over the menu, which stays
            return;
        }

        if (node.Type == MenuNodeType.Category)
            _vm.OpenCategory(node);
        else if (node.KeepsMenuOpen())
            AppLaunchRequested?.Invoke(node);        // Task manager rows act in place; the menu stays
        else
            AnimatedClose(() => AppLaunchRequested?.Invoke(node));
    }

    private void ActivateCurrent()
    {
        if (_vm is null)
            return;

        if (_zone == Zone.Top && _topIndex >= 0 && _topIndex < _topItems.Count)
        {
            _topItems[_topIndex].Click();
            return;
        }

        if (_nodes.Count == 0)
            return;

        switch (_look.Family)
        {
            case Family.Row:
            case Family.Mosaic:
            case Family.Blades:
                if (_zone == Zone.Content)
                {
                    var cards = ChildrenOfCurrent();
                    if (cards.Count > 0 && _vm.IsNodeAvailable(cards[Math.Clamp(_cIndex, 0, cards.Count - 1)]))
                        Launch(cards[Math.Clamp(_cIndex, 0, cards.Count - 1)]);
                }
                else if (_look.Family == Family.Blades && CurrentNav is { Type: MenuNodeType.Category } && _content.Count > 0)
                {
                    _zone = Zone.Content;       // Enter on a tab steps into its tiles
                    Moved(false);
                }
                else
                {
                    ActivateNav();
                }
                break;

            case Family.Bar:
            {
                var items = ChildrenOfCurrent();
                if (items.Count > 0)
                {
                    var node = items[Math.Clamp(_cIndex, 0, items.Count - 1)];
                    if (_vm.IsNodeAvailable(node))
                        Launch(node);
                }
                break;
            }

            default:
                if (_zone == Zone.Content)
                {
                    var items = ChildrenOfCurrent();
                    if (items.Count > 0)
                    {
                        var node = items[Math.Clamp(_cIndex, 0, items.Count - 1)];
                        if (_vm.IsNodeAvailable(node))
                            Launch(node);
                    }
                }
                else if (_zone == Zone.Hero || (_look.Content == Kind.Hero && _zone == Zone.Nav))
                {
                    ActivateNav();
                }
                else if (CurrentNav is { Type: MenuNodeType.Category } && ChildrenOfCurrent().Count > 0)
                {
                    _zone = Zone.Content;      // Enter on a tab / sidebar folder steps into its content
                    Moved(false);
                }
                else
                {
                    ActivateNav();
                }
                break;
        }
    }

    /// <summary>LB / RB (L1 / R1) and Page Up / Down: the previous / next category, wherever the focus is.</summary>
    public void StepCategory(int delta)
    {
        if (_nodes.Count == 0)
            return;
        var next = Math.Clamp(_index + delta, 0, _nodes.Count - 1);
        if (next == _index)
            return;
        _index = next;
        _cIndex = 0;
        if (_zone is Zone.Content or Zone.Hero)
            _zone = Zone.Nav;
        Moved();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (_browserLayer.IsVisible)
            return;                                  // the browser page has the keyboard
        if (HandleReadMoreKey(e))
        {
            e.Handled = true;
            return;
        }

        if (e.Key is Key.Apps or Key.F2 && e.KeyModifiers == KeyModifiers.None && RequestNodeOptions())
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None && RequestStoreRefresh())
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F3 && e.KeyModifiers == KeyModifiers.None && RequestReadMore())
        {
            e.Handled = true;
            return;
        }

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
            // Back first leaves the cards / top icons / hero button, then goes up a folder, then closes.
            if (_zone != Zone.Nav) { _zone = Zone.Nav; Moved(false); }
            else if (_vm?.CanGoBack == true) { PlayClick(); _vm.GoBack(); }
            else AnimatedClose();
            e.Handled = true;
            return;
        }

        switch (action)
        {
            case MenuNavAction.Right or MenuNavAction.Left or MenuNavAction.Up or MenuNavAction.Down:
                Dir(action);
                e.Handled = true;
                break;
            case MenuNavAction.Confirm:
                ActivateCurrent();
                e.Handled = true;
                break;
        }
    }

    // ── plumbing ─────────────────────────────────────────────────────────────

    public void OnViewModelChanged(string? propertyName)
    {
        if (propertyName == nameof(RadialMenuViewModel.VersionTick))
            Rebuild();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_vm is not null)
            _vm.PropertyChanged += VmChanged;
        StartRunningWatch();
    }

    private void VmChanged(object? sender, PropertyChangedEventArgs e) => OnViewModelChanged(e.PropertyName);

    private async void AnimatedClose(Action? afterClose = null)
    {
        if (_isClosing)
            return;
        _isClosing = true;

        if (_vm?.Settings.ReduceAnimation != true)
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
        if (_vm is not null)
            _vm.PropertyChanged -= VmChanged;
        foreach (var bmp in _iconCache.Values)
            bmp?.Dispose();
        _iconCache.Clear();
        base.OnClosed(e);
    }
}
