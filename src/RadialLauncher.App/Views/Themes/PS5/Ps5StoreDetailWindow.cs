using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Views.PS5;

/// <summary>
/// PlayStation 5 Store detail: the game's art fills the screen under a dark gradient; on the left its title, rating, genres, release and
/// developer, the price with the discount badge, a big pill to get it and a wishlist button; under them the tabs Overview, Offers (where to
/// buy), Similar (games like it) and Ratings. What is already known (RAWG facts, prices) shows at once; the rest (description, offers, similar
/// games) fills in when it arrives, with shimmering placeholders meanwhile.
/// </summary>
public class Ps5StoreDetailWindow : Window, RadialLauncher.App.Services.Browser.IBrowserHost, IControllerPassThrough
{
    private static readonly string[] TabNames = { "Overview", "Offers", "Similar", "Ratings" };

    private readonly MenuNode _node;
    private readonly GameInfo? _info;
    private readonly bool _motion;
    private readonly Grid _design = new();
    private readonly Image _art = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, IsHitTestVisible = false });
    private readonly StackPanel _tabsPanel = new() { Orientation = Orientation.Horizontal, Spacing = 40 };
    private readonly Border _contentHost = new() { Height = 400, ClipToBounds = true };
    private readonly Ps5FocusGrid _grid = new();
    private readonly List<Ps5Focusable> _tabItems = new();
    private Ps5Focusable? _buy;
    private Ps5Focusable? _wish;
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

    public Ps5StoreDetailWindow(AppSettings settings, MenuNode node, GameInfo? info, bool onWishlist, ThemeTokens? tokens = null)
    {
        Ps5Tokens.Use(tokens ?? ThemeTokens.PlayStation5);
        _node = node;
        _info = info;
        _onWishlist = onWishlist;
        _motion = !settings.ReduceAnimation;
        var palette = ProfilePalette.For(settings, Ps5Tokens.Style);

        Title = "RadialLauncher — " + node.Name;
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

        // key art, full bleed, darkened from the left so the text reads
        if (CoverArt.Has(node) && CoverArt.Load(node.CoverArtPath, 2560) is { } bmp)
            _art.Source = bmp;
        _art.HorizontalAlignment = HorizontalAlignment.Stretch;
        _art.VerticalAlignment = VerticalAlignment.Stretch;
        var left = new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(245, 6, 8, 16), 0), new GradientStop(Color.FromArgb(215, 6, 8, 16), 0.45), new GradientStop(Color.FromArgb(60, 6, 8, 16), 1) }
            }
        };
        var floor = new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(204, 0, 0, 0), 1) }
            }
        };

        var column = BuildColumn();
        var hints = new Ps5HintsBar { Ink = Brushes.White, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(96, 0, 0, 30) };
        hints.Set(new Ps5HintsBar.Hint("Move", "Arrows", "Dpad"), new Ps5HintsBar.Hint("Select", "Enter", "FaceBottom"), new Ps5HintsBar.Hint("Back", "Esc", "FaceRight"));
        _design.Children.Add(column);
        _design.Children.Add(hints);
        var backdrop = new Grid { IsHitTestVisible = false, Children = { _art, left, floor } };        // fills the whole window (UniformToFill), whatever its shape
        Content = new Grid { Children = { Ps5Ui.Shell(_design, palette.Top, palette.Bottom, backdrop), _browserLayer } };

        _grid.FocusChanged += OnFocus;
        ShowTab(0, keepFocus: false);

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) => Activate();
    }

    // ── left column ──────────────────────────────────────────────────────────

    private Control BuildColumn()
    {
        var col = new StackPanel { Width = 900, Spacing = 14, Margin = new Thickness(96, 92, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };

        var genre = _info?.Genres is { Length: > 0 } g ? g : "Store";
        col.Children.Add(Ps5Ui.Text(genre.ToUpperInvariant(), 24, FontWeight.SemiBold, Ps5Tokens.TextSecondary));
        var title = Ps5Ui.Text(_node.Name, 64, FontWeight.SemiBold);
        title.TextWrapping = TextWrapping.Wrap;
        title.MaxLines = 2;
        col.Children.Add(title);

        var facts = new List<string>();
        if (_info?.Rating is { } rating)
            facts.Add(Stars(rating) + $"  {rating:0.0}");
        if (_info?.Metacritic is { } mc)
            facts.Add($"Metacritic {mc}");
        if (_info?.Esrb is { Length: > 0 } esrb)
            facts.Add(esrb);
        if (facts.Count > 0)
            col.Children.Add(Ps5Ui.Text(string.Join("   ·   ", facts), 28));

        var meta = new List<string>();
        if (_info?.Released is { Length: > 0 } rel) meta.Add(rel);
        if (_info?.Developers is { Length: > 0 } dev) meta.Add(dev);
        if (meta.Count > 0)
            col.Children.Add(Ps5Ui.Text(string.Join("   ·   ", meta), 24, color: Ps5Tokens.TextSecondary));

        // price, discount, lowest ever
        var priceRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Margin = new Thickness(0, 10, 0, 0) };
        if (_node.PriceBadge is { Length: > 0 } price)
            priceRow.Children.Add(Ps5Ui.Text(price, 48, FontWeight.SemiBold));
        if (_node.DiscountBadge is { Length: > 0 } disc)
            priceRow.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#F5C542")), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 4), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = disc, FontSize = 28, FontWeight = FontWeight.Bold, Foreground = Brushes.Black } });
        if (_node.HistoricalLow)
            priceRow.Children.Add(Ps5Ui.Text("Lowest price ever", 24, FontWeight.SemiBold, Color.Parse("#F5C542")));
        if (priceRow.Children.Count > 0)
            col.Children.Add(priceRow);

        // buttons
        var buy = Ps5Ui.Smooth(Ps5Ui.Pill(_node.PriceBadge is { Length: > 0 } ? "Get the deal" : "Open", primary: true, width: 300), _motion);
        buy.Background = new SolidColorBrush(Ps5Tokens.Accent);
        _buy = new Ps5Focusable { Visual = buy, Activate = OpenDeal, FocusScale = 1.05 };
        buy.PointerPressed += (_, e) => { if (e.GetCurrentPoint(buy).Properties.IsLeftButtonPressed) { _grid.FocusTo(_buy!); OpenDeal(); } };

        var wishPill = Ps5Ui.Smooth(Ps5Ui.Pill(string.Empty, primary: false, width: 360), _motion);
        _wishLabel = (TextBlock)wishPill.Child!;
        _wish = new Ps5Focusable { Visual = wishPill, Activate = ToggleWishlist, FocusScale = 1.05 };
        wishPill.PointerPressed += (_, e) => { if (e.GetCurrentPoint(wishPill).Properties.IsLeftButtonPressed) { _grid.FocusTo(_wish!); ToggleWishlist(); } };
        UpdateWishLabel();
        col.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 22, Margin = new Thickness(0, 8, 0, 6), Children = { buy, wishPill } });

        // tabs
        for (var i = 0; i < TabNames.Length; i++)
            _tabItems.Add(MakeTab(i));
        col.Children.Add(_tabsPanel);
        col.Children.Add(_contentHost);
        return col;
    }

    private static string Stars(double rating)
    {
        var full = (int)Math.Round(Math.Clamp(rating, 0, 5));
        return new string('★', full) + new string('☆', 5 - full);
    }

    private Ps5Focusable MakeTab(int index)
    {
        var label = Ps5Ui.Text(TabNames[index], 30, FontWeight.Normal);
        var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
        var border = Ps5Ui.Smooth(new Border
        {
            Padding = new Thickness(18, 8),
            CornerRadius = new CornerRadius(26),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { Spacing = 4, Children = { label, dot } }
        }, _motion);
        AutomationProperties.SetName(border, TabNames[index]);
        var item = new Ps5Focusable { Visual = border, Activate = () => ShowTab(index, keepFocus: true), FocusScale = 1.0 };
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
            _wishLabel.Text = _onWishlist ? "✓  On your wishlist" : "♡  Add to wishlist";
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
        var t = Ps5Ui.Text(text, size, opacity: opacity);
        t.TextWrapping = TextWrapping.Wrap;
        t.TextTrimming = TextTrimming.None;
        return t;
    }

    private Border Skeleton(double width, double height)
    {
        var host = new Border { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = true, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(18, 255, 255, 255)) };
        host.Child = Ps5Shimmer.Create(8, _motion);
        return host;
    }

    private void ShowTab(int index, bool keepFocus)
    {
        _tab = Math.Clamp(index, 0, TabNames.Length - 1);
        var focusRow = keepFocus ? _grid.Row : 0;
        var focusCol = keepFocus ? _grid.Col : 0;

        _grid.Clear();
        _grid.AddRow(new[] { _buy!, _wish! });
        _grid.AddRow(_tabItems);
        for (var i = 0; i < _tabItems.Count; i++)
        {
            var label = ((StackPanel)_tabItems[i].Visual.Child!).Children[0];
            ((TextBlock)label).Opacity = i == _tab ? 1 : 0.6;
            ((TextBlock)label).FontWeight = i == _tab ? FontWeight.SemiBold : FontWeight.Normal;
            ((StackPanel)_tabItems[i].Visual.Child!).Children[1].Opacity = i == _tab ? 1 : 0;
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
            _grid.Start(row, row == 1 ? _tab : focusCol);        // on the tabs the focus is on the tab that is shown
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
                    body.Children.Add(Skeleton(860, 64));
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
            var store = Ps5Ui.Text(offer.Store, 28, FontWeight.SemiBold);
            store.VerticalAlignment = VerticalAlignment.Center;
            var price = Ps5Ui.Text(offer.Price ?? string.Empty, 28);
            price.VerticalAlignment = VerticalAlignment.Center;
            price.Margin = new Thickness(0, 0, 24, 0);
            Grid.SetColumn(price, 1);
            row.Children.Add(store);
            row.Children.Add(price);
            if (offer.DiscountPercent > 0)
            {
                var d = new Border { Background = new SolidColorBrush(Color.Parse("#F5C542")), CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 3), VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = $"-{offer.DiscountPercent}%", FontSize = 22, FontWeight = FontWeight.Bold, Foreground = Brushes.Black } };
                Grid.SetColumn(d, 2);
                row.Children.Add(d);
            }

            var visual = Ps5Ui.Smooth(new Border { Height = 66, CornerRadius = new CornerRadius(16), Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = row }, _motion);
            var url = offer.Url;
            var item = new Ps5Focusable { Visual = visual, Activate = () => { if (!string.IsNullOrWhiteSpace(url)) LinkRequested?.Invoke(url); }, FocusScale = 1.0 };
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
        var items = new List<Ps5Focusable>();
        foreach (var g in similar.Take(12))
        {
            var folder = DealCache.ArtFolder;
            var file = string.IsNullOrWhiteSpace(folder) ? null : GameDetailsCache.CoverFile(folder, g.Id);
            Control face = file is not null && CoverArt.Load(file, 320) is { } bmp
                ? CoverArt.Sharp(new Image { Source = bmp, Stretch = Stretch.UniformToFill })
                : new TextBlock { Text = g.Name, FontSize = 22, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(14), VerticalAlignment = VerticalAlignment.Bottom };
            var cell = Ps5Ui.Smooth(new Border
            {
                Width = 150,
                Height = 225,
                CornerRadius = new CornerRadius(16),
                ClipToBounds = true,
                Background = new SolidColorBrush(Ps5Tokens.Surface),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = face
            }, _motion);
            AutomationProperties.SetName(cell, g.Name);
            ToolTip.SetTip(cell, g.Name);
            var link = g.Link;
            var item = new Ps5Focusable { Visual = cell, Activate = () => { if (!string.IsNullOrWhiteSpace(link)) LinkRequested?.Invoke(link); }, FocusScale = 1.08 };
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

    // ── focus, input ─────────────────────────────────────────────────────────

    private void OnFocus(Ps5Focusable? current)
    {
        ApplyLooks();
        // moving along the tabs shows that tab at once
        for (var i = 0; i < _tabItems.Count; i++)
            if (ReferenceEquals(_tabItems[i], current) && i != _tab)
            {
                var col = _grid.Col;
                ShowTab(i, keepFocus: true);
                _grid.Start(1, col);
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
            t.Visual.Background = focused ? new SolidColorBrush(Ps5Tokens.SurfaceFocus) : Brushes.Transparent;
        }

        // rows of offers: white 12 % fill like the lists elsewhere
        if (_tab == 1)
            foreach (var row in _grid.Rows.Skip(2))
            {
                var focused = ReferenceEquals(row[0], _grid.Current);
                row[0].Visual.BorderThickness = new Thickness(0);
                row[0].Visual.BoxShadow = default;
                row[0].Visual.Background = focused ? new SolidColorBrush(Ps5Tokens.SurfaceFocus) : Brushes.Transparent;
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
