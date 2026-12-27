using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// Switch 2 Store detail, like the console's: the game's art fills the top of the screen under a slim bar (profile, a breadcrumb and
/// the game's name); a dark grey panel rises from the bottom with the cover on the left, then the title, the studio with its rating, tabs
/// (Overview, Offers, Similar, Ratings) and their text, and on the right the price over a big green Buy button and a "..." wishlist button.
/// What is already known shows at once; the description, offers and similar games arrive later, with shimmering placeholders meanwhile.
/// </summary>
public class Switch2StoreDetailWindow : Window, RadialLauncher.App.Services.Browser.IBrowserHost, IControllerPassThrough
{
    // the theme (light / dark) must be chosen before the fields below are built: they read its colours
    private readonly bool _themed = Switch2Tokens.Prepare();

    private static readonly string[] TabNames = { "Overview", "Offers", "Related", "Reviews" };

    private readonly MenuNode _node;
    private readonly GameInfo? _info;
    private readonly bool _motion;
    private readonly Grid _design = new() { Width = Switch2Ui.DesignWidth, Height = Switch2Ui.DesignHeight };
    private readonly Image _art = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, IsHitTestVisible = false });
    private readonly StackPanel _tabsPanel = new() { Orientation = Orientation.Vertical, Spacing = 0 };
    private readonly Border _contentHost = new() { ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly Switch2FocusGrid _grid = new();
    private readonly List<Switch2Focusable> _tabItems = new();
    private Switch2Focusable? _buy;
    private Switch2Focusable? _wish;
    private TextBlock? _wishLabel;
    private GameDetails? _details;
    private string? _message;
    private bool _loading = true;
    private bool _similarLoading;
    private bool _onWishlist;
    private int _tab;

    public event Action<string>? LinkRequested;
    public event Action<MenuNode>? WishlistToggleRequested;

    public int TabIndex => _tab;
    public bool Loading => _loading;
    public bool OnWishlist => _onWishlist;
    public string? Message => _message;
    public MenuNode Node => _node;
    public int FocusedRow => _grid.Row;

    public Switch2StoreDetailWindow(AppSettings settings, MenuNode node, GameInfo? info, bool onWishlist)
    {
        Switch2Tokens.Apply(settings);
        _node = node;
        _info = info;
        _onWishlist = onWishlist;
        _motion = !settings.ReduceAnimation;

        Title = "RadialLauncher — " + node.Name;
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

        if (CoverArt.Has(node) && CoverArt.Load(node.CoverArtPath, 2560) is { } bmp)
            _art.Source = bmp;
        var fade = new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 0.45, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Switch2Tokens.Light ? Color.FromArgb(200, 242, 242, 244) : Color.FromArgb(170, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0, 0, 0, 0), 1) }
            }
        };

        // Switch 2 store page: the Store name on top; on the left the square cover, the big blue buy button, the list of sections;
        // on the right the title, the facts and the text of the chosen section
        var layer = new Canvas { Width = Switch2Ui.DesignWidth, Height = Switch2Ui.DesignHeight };
        var storeName = Switch2Ui.Text("eShop", 48, FontWeight.SemiBold);
        Canvas.SetLeft(storeName, 100);
        Canvas.SetTop(storeName, 44);
        layer.Children.Add(storeName);

        var cover = new Border { Width = 380, Height = 380, ClipToBounds = true, CornerRadius = new CornerRadius(Switch2Tokens.CardRadius), Background = new SolidColorBrush(Switch2Tokens.Surface), BoxShadow = new BoxShadows(new BoxShadow { Blur = 24, OffsetY = 6, Color = Color.FromArgb(70, 0, 0, 0) }) };
        cover.Child = _art;
        if (_node.DiscountBadge is { Length: > 0 } disc)
        {
            cover.Child = null;
            cover.Child = new Grid { Children = { _art, new Border { Background = Switch2Ui.AccentFill(), Padding = new Thickness(14, 6), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 30), Child = Switch2Ui.Text("SAVE " + disc.TrimStart('-'), 30, FontWeight.SemiBold) } } };
        }
        Canvas.SetLeft(cover, 160);
        Canvas.SetTop(cover, 170);
        layer.Children.Add(cover);
        // the glossy reflection of the cover under it (the cover upside down, fading out)
        var reflection = new Border
        {
            Width = 380,
            Height = 90,
            ClipToBounds = true,
            IsHitTestVisible = false,
            OpacityMask = new LinearGradientBrush { StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(Color.FromArgb(110, 255, 255, 255), 0), new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) } },
            Child = new Image { Source = _art.Source, Stretch = Stretch.UniformToFill, Width = 380, Height = 380, VerticalAlignment = VerticalAlignment.Top, RenderTransformOrigin = RelativePoint.Center, RenderTransform = Switch2Ui.Scale(1) }
        };
        ((Image)reflection.Child!).RenderTransform = new ScaleTransform(1, -1);
        ((Image)reflection.Child!).VerticalAlignment = VerticalAlignment.Bottom;
        Canvas.SetLeft(reflection, 160);
        Canvas.SetTop(reflection, 556);
        reflection.IsVisible = false;            // flat cards, no glossy reflection
        layer.Children.Add(reflection);
        _tabsPanel.Width = 380;
        Canvas.SetLeft(_tabsPanel, 160);
        Canvas.SetTop(_tabsPanel, 668);
        layer.Children.Add(_tabsPanel);
        for (var i = 0; i < TabNames.Length; i++)
            _tabItems.Add(MakeTab(i));
        var middle = BuildMiddle();
        Canvas.SetLeft(middle, 640);
        Canvas.SetTop(middle, 170);
        layer.Children.Add(middle);
        _design.Children.Add(layer);

        var hints = new Switch2HintsBar { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 90, 30) };
        hints.Set(new Switch2HintsBar.Hint("Select", "Enter", "FaceBottom"), new Switch2HintsBar.Hint("Back", "Esc", "FaceRight"));
        _design.Children.Add(hints);

        Content = new Grid { Children = { Switch2Ui.Shell(_design, ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch2).Top, ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch2).Bottom), _browserLayer } };

        _grid.FocusChanged += OnFocus;
        ShowTab(0, keepFocus: false);

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) => Activate();
    }

    private Control BuildMiddle()
    {
        var col = new StackPanel { Width = 1000, Spacing = 10 };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var title = Switch2Ui.Text(_node.Name, 56, FontWeight.Light);
        title.TextWrapping = TextWrapping.NoWrap;
        _sectionLabel.HorizontalAlignment = HorizontalAlignment.Right;
        _sectionLabel.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_sectionLabel, 1);
        head.Children.Add(title);
        head.Children.Add(_sectionLabel);
        col.Children.Add(head);
        col.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(Switch2Tokens.Ink(80)), Margin = new Thickness(0, 8, 0, 12) });
        var facts = new List<string> { "Switch 2" };
        if (_info?.Genres is { Length: > 0 } g) facts.Add(g);
        if (_info?.Released is { Length: > 0 } rel) facts.Add(rel);
        col.Children.Add(Switch2Ui.Text(string.Join("   |   ", facts), 28, color: Switch2Tokens.TextSecondary));
        var who = new List<string>();
        if (_info?.Rating is { } rating) who.Add(Stars(rating) + $"  {rating:0.0}");
        if (_info?.Metacritic is { } mc) who.Add($"Metacritic {mc}");
        if (_info?.Developers is { Length: > 0 } dev) who.Add(dev);
        if (who.Count > 0)
            col.Children.Add(Switch2Ui.Text(string.Join("   |   ", who), 26, color: Switch2Tokens.TextSecondary));
        if (_info?.Esrb is { Length: > 0 } esrb)
            col.Children.Add(Switch2Ui.Text(esrb, 22, color: Switch2Tokens.TextSecondary));
        var buyBox = BuildBuy();
        buyBox.Margin = new Thickness(0, 14, 0, 0);
        buyBox.HorizontalAlignment = HorizontalAlignment.Left;
        col.Children.Add(buyBox);
        _contentHost.Margin = new Thickness(0, 14, 0, 0);
        _contentHost.Width = 1000;
        _contentHost.Height = 380;
        col.Children.Add(_contentHost);
        return col;
    }

    private readonly TextBlock _sectionLabel = Switch2Ui.Text("Overview", 40, FontWeight.Light, Switch2Tokens.TextSecondary);

    /// <summary>The blue buy button ("Add to Cart" with the price on its right, or "Open") with the wish list button under it.</summary>
    private Control BuildBuy()
    {
        var col = new StackPanel { Width = 520, Spacing = 10 };
        var label = Switch2Ui.Text(_node.PriceBadge is { Length: > 0 } ? "Download" : "Open", 32, FontWeight.SemiBold, Switch2Ui.OnAccent);
        label.VerticalAlignment = VerticalAlignment.Center;
        var price = Switch2Ui.Text(_node.PriceBadge ?? string.Empty, 34, FontWeight.SemiBold, Switch2Ui.OnAccent);
        price.VerticalAlignment = VerticalAlignment.Center;
        price.HorizontalAlignment = HorizontalAlignment.Right;
        var inner = new Grid { Margin = new Thickness(26, 0), Children = { label, price } };
        var buy = Switch2Ui.Smooth(new Border
        {
            Height = 72,
            CornerRadius = new CornerRadius(36),
            Background = Switch2Ui.AccentFill(),
            BorderBrush = new SolidColorBrush(Switch2Tokens.Light ? Colors.White : Switch2Tokens.Cyan),
            BorderThickness = new Thickness(0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = inner
        }, _motion);
        AutomationProperties.SetName(buy, label.Text);
        _buy = new Switch2Focusable { Visual = buy, Activate = OpenDeal, FocusScale = 1.03 };
        buy.PointerPressed += (_, e) => { if (e.GetCurrentPoint(buy).Properties.IsLeftButtonPressed) { _grid.FocusTo(_buy!); OpenDeal(); } };
        col.Children.Add(buy);

        var wishLabel = Switch2Ui.Text(string.Empty, 28);
        wishLabel.VerticalAlignment = VerticalAlignment.Center;
        _wishLabel = wishLabel;
        var wishPill = Switch2Ui.Smooth(new Border { Height = 64, CornerRadius = new CornerRadius(32), Background = Switch2Ui.NeutralFill(), BorderBrush = new SolidColorBrush(Switch2Tokens.Cyan), BorderThickness = new Thickness(0), Padding = new Thickness(26, 0), Cursor = new Cursor(StandardCursorType.Hand), Child = wishLabel }, _motion);
        _wish = new Switch2Focusable { Visual = wishPill, Activate = ToggleWishlist, FocusScale = 1.03 };
        wishPill.PointerPressed += (_, e) => { if (e.GetCurrentPoint(wishPill).Properties.IsLeftButtonPressed) { _grid.FocusTo(_wish!); ToggleWishlist(); } };
        UpdateWishLabel();
        col.Children.Add(wishPill);
        return col;
    }

    private Switch2Focusable MakeTab(int index)
    {
        var label = Switch2Ui.Text(TabNames[index], 28, FontWeight.Normal);
        label.VerticalAlignment = VerticalAlignment.Center;
        var line = new Border { Height = 1, Background = new SolidColorBrush(Switch2Tokens.Ink(70)), IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Bottom };
        var border = Switch2Ui.Smooth(new Border
        {
            Height = 52,
            Padding = new Thickness(24, 0),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { Children = { label, line } }
        }, _motion);
        AutomationProperties.SetName(border, TabNames[index]);
        var item = new Switch2Focusable { Visual = border, Activate = () => ShowTab(index, keepFocus: true), FocusScale = 1.0 };
        border.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            ShowTab(index, keepFocus: true);
        };
        _tabsPanel.Children.Add(border);
        return item;
    }

    private static string Stars(double rating)
    {
        var full = (int)Math.Round(Math.Clamp(rating, 0, 5));
        return new string('★', full) + new string('☆', 5 - full);
    }

    // ── data in ──────────────────────────────────────────────────────────────

    /// <summary>The details arrived (description, offers, similar games): draws the tab again.</summary>
    public void ShowDetails(GameDetails details)
    {
        _details = details;
        _loading = false;
        _message = null;
        ShowTab(_tab, keepFocus: true);
    }

    public void ShowMessage(string message)
    {
        _message = message;
        _loading = false;
        ShowTab(_tab, keepFocus: true);
    }

    public void SetSimilarLoading(bool on)
    {
        _similarLoading = on;
        if (_tab == 2)
            ShowTab(_tab, keepFocus: true);
    }

    public void SetWishlist(bool on)
    {
        _onWishlist = on;
        UpdateWishLabel();
    }

    private void UpdateWishLabel()
    {
        if (_wishLabel is not null)
            _wishLabel.Text = _onWishlist ? "✓  On your wishlist" : "♡  Add to wish list";
    }

    private void ToggleWishlist() => WishlistToggleRequested?.Invoke(_node);

    private void OpenDeal()
    {
        if (_node.AppDetails is { Command.Length: > 0 } d)
            LinkRequested?.Invoke(d.Command);
    }

    // ── tabs ─────────────────────────────────────────────────────────────────

    private TextBlock Body(string text, double size = 26, double opacity = 0.92)
    {
        var t = Switch2Ui.Text(text, size, opacity: opacity);
        t.TextWrapping = TextWrapping.Wrap;
        t.TextTrimming = TextTrimming.None;
        return t;
    }

    private Border Skeleton(double width, double height)
    {
        var host = new Border { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = true, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Switch2Tokens.Ink(18)) };
        host.Child = Switch2Shimmer.Create(8, _motion);
        return host;
    }

    private void ShowTab(int index, bool keepFocus)
    {
        _tab = Math.Clamp(index, 0, TabNames.Length - 1);
        var focusRow = keepFocus ? _grid.Row : 0;
        var focusCol = keepFocus ? _grid.Col : 0;

        _grid.Clear();
        _grid.AddRow(new[] { _buy! });
        _grid.AddRow(new[] { _wish! });
        foreach (var t in _tabItems)
            _grid.AddRow(new[] { t });
        _sectionLabel.Text = TabNames[_tab];
        for (var i = 0; i < _tabItems.Count; i++)
        {
            var label = ((StackPanel)_tabItems[i].Visual.Child!).Children[0];
            ((TextBlock)label).Opacity = i == _tab ? 1 : 0.75;
            ((TextBlock)label).FontWeight = i == _tab ? FontWeight.SemiBold : FontWeight.Normal;
        }

        var body = new StackPanel { Spacing = 14 };
        switch (_tab)
        {
            case 0: BuildOverview(body); break;
            case 1: BuildOffers(body); break;
            case 2: BuildSimilar(body); break;
            default: BuildRatings(body); break;
        }

        _contentHost.Child = body;
        if (keepFocus)
        {
            var row = Math.Min(focusRow, _grid.Rows.Count - 1);
            _grid.Start(row, 0);
        }
        else
            _grid.Start(0, 0);
        ApplyLooks();
    }

    private void BuildOverview(StackPanel body)
    {
        if (_message is not null)
        {
            body.Children.Add(Body(_message));
            return;
        }

        var text = _details?.Description ?? _details?.ShortDescription ?? (string.IsNullOrWhiteSpace(_info?.Summary) ? null : _info!.Summary);
        if (text is not null)
        {
            var t = Body(text);
            t.MaxLines = 9;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            body.Children.Add(t);
            return;
        }

        if (_loading)
        {
            foreach (var w in new[] { 860.0, 820.0, 780.0, 840.0, 520.0 })
                body.Children.Add(Skeleton(w, 28));
            return;
        }

        body.Children.Add(Body("No description yet."));
    }

    private void BuildOffers(StackPanel body)
    {
        var offers = _details?.Offers ?? new List<GameOffer>();
        if (offers.Count == 0)
        {
            if (_loading)
            {
                for (var i = 0; i < 3; i++)
                    body.Children.Add(Skeleton(900, 64));
                return;
            }

            if (_node.InfoText is { Length: > 0 } info)
                foreach (var line in info.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    body.Children.Add(Body(line));
            else
                body.Children.Add(Body("No offers found."));
            return;
        }

        foreach (var offer in offers.Take(5))
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(24, 0) };
            var store = Switch2Ui.Text(offer.Store, 28, FontWeight.SemiBold);
            store.VerticalAlignment = VerticalAlignment.Center;
            var price = Switch2Ui.Text(offer.Price ?? string.Empty, 28);
            price.VerticalAlignment = VerticalAlignment.Center;
            price.Margin = new Thickness(0, 0, 24, 0);
            Grid.SetColumn(price, 1);
            row.Children.Add(store);
            row.Children.Add(price);
            if (offer.DiscountPercent > 0)
            {
                var d = new Border { Background = new SolidColorBrush(Color.Parse("#F5C542")), CornerRadius = new CornerRadius(4), Padding = new Thickness(10, 3), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = $"-{offer.DiscountPercent}%", FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Brushes.Black } };
                Grid.SetColumn(d, 2);
                row.Children.Add(d);
            }

            var visual = Switch2Ui.Smooth(new Border { Height = 66, CornerRadius = new CornerRadius(4), Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = row }, _motion);
            var url = offer.Url;
            var item = new Switch2Focusable { Visual = visual, Activate = () => { if (!string.IsNullOrWhiteSpace(url)) LinkRequested?.Invoke(url); }, FocusScale = 1.0 };
            visual.PointerPressed += (_, e) => { if (e.GetCurrentPoint(visual).Properties.IsLeftButtonPressed) { _grid.FocusTo(item); item.Activate(); } };
            body.Children.Add(visual);
            _grid.AddRow(new[] { item });
        }
    }

    private void BuildSimilar(StackPanel body)
    {
        var similar = _details?.Similar ?? new List<SimilarGame>();
        if (similar.Count == 0)
        {
            if (_loading || _similarLoading)
            {
                var sk = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20 };
                for (var i = 0; i < 5; i++)
                    sk.Children.Add(Skeleton(150, 225));
                body.Children.Add(sk);
            }
            else
                body.Children.Add(Body("No similar games yet."));
            return;
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20 };
        var items = new List<Switch2Focusable>();
        foreach (var g in similar.Take(12))
        {
            var folder = DealCache.ArtFolder;
            var file = string.IsNullOrWhiteSpace(folder) ? null : GameDetailsCache.CoverFile(folder, g.Id);
            Control face = file is not null && CoverArt.Load(file, 320) is { } bmp
                ? CoverArt.Sharp(new Image { Source = bmp, Stretch = Stretch.UniformToFill })
                : new TextBlock { Text = g.Name, FontSize = 22, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(14), VerticalAlignment = VerticalAlignment.Bottom };
            var cell = Switch2Ui.Smooth(new Border
            {
                Width = 150,
                Height = 225,
                CornerRadius = new CornerRadius(4),
                ClipToBounds = true,
                Background = new SolidColorBrush(Switch2Tokens.Surface),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = face
            }, _motion);
            AutomationProperties.SetName(cell, g.Name);
            ToolTip.SetTip(cell, g.Name);
            var link = g.Link;
            var item = new Switch2Focusable { Visual = cell, Activate = () => { if (!string.IsNullOrWhiteSpace(link)) LinkRequested?.Invoke(link); }, FocusScale = 1.08 };
            cell.PointerPressed += (_, e) => { if (e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) { _grid.FocusTo(item); item.Activate(); } };
            row.Children.Add(cell);
            items.Add(item);
        }

        body.Children.Add(row);
        _grid.AddRow(items);
    }

    private void BuildRatings(StackPanel body)
    {
        var lines = new List<string>();
        if (_details?.RatingPercent is { } pct)
            lines.Add($"{pct}% of players recommend it" + (_details.RatingCount is { } n ? $" ({n:N0} ratings)" : string.Empty));
        if (_info?.Rating is { } r)
            lines.Add($"Rating {r:0.0} / 5  {Stars(r)}");
        if (_info?.Metacritic is { } mc)
            lines.Add($"Metacritic score {mc}");
        if (_details?.PlaytimeMedianHours is { } hours)
            lines.Add($"Players spend about {hours} hours with it");
        else if (_info?.AveragePlaytimeHours is { } avg)
            lines.Add($"Players spend about {avg} hours with it");
        if (ProtonDbCache.TierFor(_node) is { } tier)
            lines.Add("ProtonDB: " + ProtonDbCache.Label(tier));
        if (lines.Count == 0)
            body.Children.Add(_loading ? Skeleton(700, 30) : Body("No ratings yet."));
        foreach (var line in lines)
            body.Children.Add(Body(line, 28));
    }

    private void OnFocus(Switch2Focusable? current)
    {
        ApplyLooks();
        // moving along the tabs shows that tab at once
        for (var i = 0; i < _tabItems.Count; i++)
            if (ReferenceEquals(_tabItems[i], current) && i != _tab)
            {
                ShowTab(i, keepFocus: true);
                _grid.Start(2 + i, 0);
                return;
            }
    }

    private void ApplyLooks()
    {
        foreach (var t in _tabItems)
        {
            var focused = ReferenceEquals(t, _grid.Current);
            t.Visual.BorderThickness = new Thickness(0);
            t.Visual.BoxShadow = default;
            t.Visual.Background = focused ? new SolidColorBrush(Color.FromArgb(70, 0, 195, 227)) : (ReferenceEquals(t, _tabItems[_tab]) ? new SolidColorBrush(Color.FromArgb(34, 0, 195, 227)) : Brushes.Transparent);
        }
        foreach (var b in new[] { _buy, _wish })
            if (b is not null)
            {
                b.Visual.BorderThickness = new Thickness(ReferenceEquals(b, _grid.Current) ? 5 : 0);
                b.Visual.BorderBrush = new SolidColorBrush(Switch2Tokens.Cyan);
            }

        // rows of offers: white 12 % fill like the lists elsewhere
        if (_tab == 1)
            foreach (var row in _grid.Rows.Skip(2 + TabNames.Length))
            {
                var focused = ReferenceEquals(row[0], _grid.Current);
                row[0].Visual.BorderThickness = new Thickness(0);
                row[0].Visual.BoxShadow = default;
                row[0].Visual.Background = focused ? new SolidColorBrush(Switch2Tokens.SurfaceFocus) : Brushes.Transparent;
            }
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
            case Key.Left: _grid.Move(-1, 0); break;
            case Key.Right: _grid.Move(1, 0); break;
            case Key.Up: _grid.Move(0, -1); break;
            case Key.Down: _grid.Move(0, 1); break;
            case Key.Enter or Key.Space: _grid.Activate(); break;
            case Key.Escape or Key.Back: Close(); break;
            default: handled = false; break;
        }

        e.Handled = handled;
    }

    private bool HandleButton(string key)
    {
        switch (key)
        {
            case "DpadLeft": _grid.Move(-1, 0); return true;
            case "DpadRight": _grid.Move(1, 0); return true;
            case "DpadUp": _grid.Move(0, -1); return true;
            case "DpadDown": _grid.Move(0, 1); return true;
            case "FaceBottom": _grid.Activate(); return true;
            case "LB": ShowTab(_tab - 1, keepFocus: true); return true;
            case "RB": ShowTab(_tab + 1, keepFocus: true); return true;
            case "FaceRight" or "Back" or "Start": Close(); return true;
        }

        return false;
    }
}
