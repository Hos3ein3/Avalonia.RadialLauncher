using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Controls.Presenters;
using Avalonia.Styling;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services.Browser;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Views;

/// <summary>
/// The built-in browser view (it sits in a <see cref="BrowserWindow"/> or as a page over a menu window): tabs, address / search bar, back / forward / reload / stop / home, bookmarks, history, zoom, find in page, print,
/// developer tools, private windows, full screen, and controller buttons (bumpers switch tabs, B goes back, Y types an address).
/// The pages are drawn by the system's own web engine (<see cref="IWebEngine"/>), so everything a web page can do works.
/// </summary>
public sealed class BrowserView : UserControl
{
    private sealed class Tab
    {
        public required IWebEngine Engine;
        public string Title = "New tab";
        public string Url = string.Empty;
        public double Zoom = 1.0;
        public bool LoadedOnce;
        public required Border Header;
        public required TextBlock HeaderText;
    }

    private readonly AppSettings _settings;
    private readonly Func<bool, IWebEngine> _engineFactory;
    private readonly BrowserHistory _history;
    private readonly Action<IReadOnlyList<BrowserBookmark>> _bookmarksChanged;
    private readonly Action<string>? _engineFailed;
    private readonly List<Tab> _tabs = new();
    private Tab? _current;
    private readonly List<BrowserBookmark> _bookmarks;

    private static readonly Color Hover = Color.FromArgb(38, 128, 128, 128);
    private static readonly Color Pressed = Color.FromArgb(70, 128, 128, 128);

    private readonly StackPanel _tabStrip = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly Grid _content = new();
    private readonly TextBox _address = new() { VerticalContentAlignment = VerticalAlignment.Center, Watermark = "Search or type an address", HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(4, 0), MinHeight = 34 };
    private readonly Button _back = Tool("ui:arrow_back", "Back  (Alt+←)");
    private readonly Button _forward = Tool("ui:arrow_forward", "Forward  (Alt+→)");
    private readonly Button _reload = Tool("ui:refresh", "Reload  (F5)");
    private readonly Button _home = Tool("builtin:home", "Home page");
    private readonly Button _star = Tool("ui:star_outline", "Bookmark this page  (Ctrl+D)", 28, 16);
    private readonly Button _bookmarksButton = Tool("ui:bookmarks", "Bookmarks");
    private readonly Button _historyButton = Tool("ui:history", "History  (Ctrl+H)");
    private readonly Button _menuButton = Tool("ui:more_vert", "Menu");
    private readonly Button _zoomPill = new() { IsVisible = false, Content = "100%", MinHeight = 24, Padding = new Thickness(8, 0), FontSize = 12, CornerRadius = new CornerRadius(12) };
    private readonly ProgressBar _progress = new() { IsIndeterminate = true, Height = 3, IsVisible = false, Minimum = 0, Maximum = 100, Background = Brushes.Transparent };
    private readonly Border _findBar = new() { IsVisible = false, Padding = new Thickness(10, 8), CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 18, 0) };
    private readonly TextBox _findBox = new() { MinWidth = 240, MinHeight = 34, Watermark = "Find in page", VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Border _banner = new() { IsVisible = false, Padding = new Thickness(14, 8), CornerRadius = new CornerRadius(8), Margin = new Thickness(10, 0, 10, 8) };
    private readonly TextBlock _bannerText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Image _padlock = new();
    private readonly PathIcon _lock = new() { Width = 14, Height = 14, Opacity = 0.7 };

    public bool IsPrivate { get; }

    /// <summary>The title of the page in front (the window shows it).</summary>
    public event Action<string>? TitleChanged;
    /// <summary>The browser has nothing left to show (the last tab closed, B at the start, Back, Esc in a page): the host closes it.</summary>
    public event Action? CloseRequested;
    /// <summary>Full screen was asked for (the host decides what that means).</summary>
    public event Action? FullscreenRequested;
    public Func<bool>? IsFullscreen { get; set; }
    /// <summary>Set when the view is a page over a menu: Esc closes it.</summary>
    public bool EscapeCloses { get; set; }

    /// <summary>The controller asked for the address bar: the on-screen keyboard should open.</summary>
    public event Action? AddressBarRequested;
    /// <summary>A private window was asked for (Ctrl+Shift+N / menu).</summary>
    public event Action? PrivateWindowRequested;

    /// <summary>A round, flat toolbar button with an icon and a tooltip.</summary>
    private static Button Tool(string icon, string tip, double size = 36, double iconSize = 18)
    {
        var button = new Button
        {
            Width = size, Height = size, Padding = new Thickness(0), Classes = { "tool" },
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Content = new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = iconSize, Height = iconSize }
        };
        ToolTip.SetTip(button, tip);
        return button;
    }

    private static void SetIcon(Button button, string icon) =>
        button.Content = new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = button.Content is PathIcon p ? p.Width : 18, Height = button.Content is PathIcon q ? q.Height : 18 };

    private static Style RoundFlat()
    {
        // flat round buttons that light up under the pointer; the Fluent button template keeps its content presenter, so the style targets it
        return new Style(x => x.OfType<Button>().Class("tool").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter"))
        {
            Setters = { new Setter(ContentPresenter.BackgroundProperty, Brushes.Transparent), new Setter(ContentPresenter.BorderThicknessProperty, new Thickness(0)), new Setter(ContentPresenter.CornerRadiusProperty, new CornerRadius(18)) }
        };
    }

    private void BuildStyles()
    {
        Styles.Add(RoundFlat());
        Styles.Add(new Style(x => x.OfType<Button>().Class("tool").Class(":pointerover").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { new Setter(ContentPresenter.BackgroundProperty, new SolidColorBrush(Hover)) } });
        Styles.Add(new Style(x => x.OfType<Button>().Class("tool").Class(":pressed").Template().OfType<ContentPresenter>().Name("PART_ContentPresenter")) { Setters = { new Setter(ContentPresenter.BackgroundProperty, new SolidColorBrush(Pressed)) } });
        Styles.Add(new Style(x => x.OfType<Button>().Class("tool").Class(":disabled")) { Setters = { new Setter(OpacityProperty, 0.35) } });
        // the address box draws no frame of its own: the rounded pill around it is the frame
        Styles.Add(new Style(x => x.OfType<TextBox>().Class("flat").Template().OfType<Border>().Name("PART_BorderElement")) { Setters = { new Setter(Border.BackgroundProperty, Brushes.Transparent), new Setter(Border.BorderThicknessProperty, new Thickness(0)) } });
        Styles.Add(new Style(x => x.OfType<TextBox>().Class("flat").Class(":focus").Template().OfType<Border>().Name("PART_BorderElement")) { Setters = { new Setter(Border.BackgroundProperty, Brushes.Transparent), new Setter(Border.BorderThicknessProperty, new Thickness(0)) } });
        Styles.Add(new Style(x => x.OfType<TextBox>().Class("flat").Class(":pointerover").Template().OfType<Border>().Name("PART_BorderElement")) { Setters = { new Setter(Border.BackgroundProperty, Brushes.Transparent), new Setter(Border.BorderThicknessProperty, new Thickness(0)) } });
        Styles.Add(new Style(x => x.OfType<Border>().Class("tab").Class(":pointerover")) { Setters = { new Setter(Border.BackgroundProperty, new SolidColorBrush(Hover)) } });
    }

    private IBrush Res(string key, Color fallback) =>
        Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var v) && v is IBrush b ? b : new SolidColorBrush(fallback);

    public BrowserView(AppSettings settings, Func<bool, IWebEngine> engineFactory, BrowserHistory history, Action<IReadOnlyList<BrowserBookmark>> bookmarksChanged,
        bool isPrivate = false, Action<string>? engineFailed = null)
    {
        _settings = settings;
        _engineFactory = engineFactory;
        _history = history;
        _bookmarksChanged = bookmarksChanged;
        _engineFailed = engineFailed;
        _bookmarks = settings.BrowserBookmarks.Select(b => new BrowserBookmark(b.Title, b.Url)).ToList();
        IsPrivate = isPrivate;

        BuildStyles();

        var surface = Res("ThemeSurfaceBrush", Color.Parse("#1E2126"));
        var card = Res("ThemeCardBrush", Color.Parse("#2B2F36"));
        var border = Res("ThemeBorderBrush", Color.Parse("#444A55"));
        var accent = Res("ThemeAccentBrush", Color.Parse("#F59E0B"));
        Background = surface;
        Foreground = Res("ThemeTextBrush", Colors.White);

        // ── tab row ──
        var newTab = Tool("ui:add", "New tab  (Ctrl+T)", 30, 16);
        newTab.Click += (_, _) => OpenTab(_settings.BrowserHomeUrl);
        var tabRow = new DockPanel { Margin = new Thickness(8, 8, 8, 0), LastChildFill = true };
        if (isPrivate)
        {
            var badge = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(60, 160, 120, 220)), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 3), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new PathIcon { Data = BuiltInIcons.GetGeometry("ui:incognito"), Width = 14, Height = 14 }, new TextBlock { Text = "Private", FontSize = 12, VerticalAlignment = VerticalAlignment.Center } } }
            };
            DockPanel.SetDock(badge, Dock.Right);
            tabRow.Children.Add(badge);
        }

        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _tabStrip, newTab } };
        tabRow.Children.Add(new ScrollViewer { Content = strip, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });

        // ── toolbar ──
        _lock.Data = BuiltInIcons.GetGeometry("ui:lock");
        _address.Classes.Add("flat");
        var pillGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), VerticalAlignment = VerticalAlignment.Center };
        _lock.Margin = new Thickness(12, 0, 4, 0);
        _lock.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_address, 1);
        Grid.SetColumn(_zoomPill, 2);
        Grid.SetColumn(_star, 3);
        _zoomPill.Margin = new Thickness(2, 0);
        ToolTip.SetTip(_zoomPill, "Zoom: click to reset  (Ctrl+0)");
        pillGrid.Children.Add(_lock);
        pillGrid.Children.Add(_address);
        pillGrid.Children.Add(_zoomPill);
        pillGrid.Children.Add(_star);
        var pill = new Border { CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(1), BorderBrush = border, Background = surface, Height = 38, Margin = new Thickness(4, 0), Child = pillGrid };

        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _back, _forward, _reload, _home } };
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { _bookmarksButton, _historyButton, _menuButton } };
        var toolbar = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(8, 6, 8, 6) };
        Grid.SetColumn(pill, 1);
        Grid.SetColumn(right, 2);
        toolbar.Children.Add(left);
        toolbar.Children.Add(pill);
        toolbar.Children.Add(right);

        _tabRowControl = tabRow;
        var chrome = new Border { Background = card, BorderBrush = border, BorderThickness = new Thickness(0, 0, 0, 1), Child = new StackPanel { Children = { tabRow, toolbar } } };
        // the selected tab and the toolbar share the card colour, so the tab seems to be part of the bar
        _bannerText.Foreground = Brushes.White;
        _banner.Background = accent;
        _banner.Child = _bannerText;

        // ── find bar: a floating card over the page ──
        var findPrev = Tool("ui:arrow_up", "Previous match  (Shift+Enter)", 32, 16);
        var findNext = Tool("ui:arrow_down", "Next match  (Enter)", 32, 16);
        var findClose = Tool("ui:close", "Close  (Esc)", 32, 14);
        _findBar.Background = card;
        _findBar.BorderBrush = border;
        _findBar.BorderThickness = new Thickness(1);
        _findBar.BoxShadow = new BoxShadows(new BoxShadow { Blur = 18, Color = Color.FromArgb(110, 0, 0, 0), OffsetY = 4 });
        _findBar.Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _findBox, findPrev, findNext, findClose } };
        findNext.Click += async (_, _) => await FindAsync(false);
        findPrev.Click += async (_, _) => await FindAsync(true);
        findClose.Click += (_, _) => CloseFind();
        _findBox.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter) { await FindAsync(e.KeyModifiers.HasFlag(KeyModifiers.Shift)); e.Handled = true; }
            else if (e.Key == Key.Escape) { CloseFind(); e.Handled = true; }
        };

        var page = new Grid { Children = { _content, _findBar } };
        var top = new StackPanel { Children = { chrome, _progress, _banner } };
        var root = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);
        root.Children.Add(page);
        Content = root;

        _back.Click += (_, _) => GoBack();
        _forward.Click += (_, _) => GoForward();
        _reload.Click += (_, _) => ReloadOrStop();
        _home.Click += (_, _) => Navigate(_settings.BrowserHomeUrl);
        _star.Click += (_, _) => ToggleBookmark();
        _zoomPill.Click += (_, _) => ZoomReset();
        _bookmarksButton.Click += (_, _) => ShowBookmarksMenu(_bookmarksButton);
        _historyButton.Click += (_, _) => ShowHistoryMenu(_historyButton);
        _menuButton.Click += (_, _) => ShowMainMenu(_menuButton);
        _address.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Navigate(_address.Text); e.Handled = true; }
            else if (e.Key == Key.Escape) { UpdateChrome(); e.Handled = true; }
        };
        _address.GotFocus += (_, _) => Dispatcher.UIThread.Post(() => _address.SelectAll());

        // shortcuts work wherever the focus is inside the window that holds the browser (the view itself or the page around it)
        TopLevel? host = null;
        AttachedToVisualTree += (_, _) =>
        {
            host = TopLevel.GetTopLevel(this);
            host?.AddHandler(KeyDownEvent, OnShortcut, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        };
        DetachedFromVisualTree += (_, _) => host?.RemoveHandler(KeyDownEvent, OnShortcut);
    }

    // ── tabs ──────────────────────────────────────────────────────────────────

    public int TabCount => _tabs.Count;
    public string? CurrentUrl => _current?.Engine.CurrentUrl ?? _current?.Url;
    public string CurrentTitle => _current?.Title ?? string.Empty;
    public IReadOnlyList<BrowserBookmark> Bookmarks => _bookmarks;
    public double CurrentZoom => _current?.Zoom ?? 1.0;

    /// <summary>Opens an address (or a search) in a new tab and shows it.</summary>
    private bool _singleTab;

    /// <summary>"Inside the menu": no tab strip; every link opens in the page that is on screen.</summary>
    public bool SingleTab
    {
        get => _singleTab;
        set { _singleTab = value; _tabRowControl?.SetCurrentValue(IsVisibleProperty, !value); }
    }

    private Control? _tabRowControl;

    public void OpenTab(string? urlOrText, bool select = true)
    {
        if (_singleTab && _current is not null)
        {
            Navigate(urlOrText);
            return;
        }

        var url = string.IsNullOrWhiteSpace(urlOrText) || urlOrText == "home" ? _settings.BrowserHomeUrl : BrowserAddress.Normalize(urlOrText, _settings.BrowserSearchUrl);
        IWebEngine engine;
        try
        {
            engine = _engineFactory(IsPrivate);
        }
        catch (Exception ex)
        {
            ShowEngineProblem(ex.Message, url);
            return;
        }

        var text = new TextBlock { Text = "New tab", MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
        var icon = new PathIcon { Data = BuiltInIcons.GetGeometry("ui:globe"), Width = 14, Height = 14, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center };
        var close = Tool("ui:close", "Close tab  (Ctrl+W)", 22, 11);
        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(text, 1);
        Grid.SetColumn(close, 2);
        headerGrid.Children.Add(icon);
        headerGrid.Children.Add(text);
        headerGrid.Children.Add(close);
        var header = new Border { Classes = { "tab" }, Padding = new Thickness(12, 6, 6, 6), CornerRadius = new CornerRadius(10, 10, 0, 0), MinHeight = 34, Child = headerGrid, Background = Brushes.Transparent };
        var tab = new Tab { Engine = engine, Header = header, HeaderText = text, Url = url };
        header.PointerPressed += (_, e) => { if (e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) SelectTab(tab); };
        close.Click += (_, e) => { CloseTab(tab); e.Handled = true; };
        engine.StateChanged += () => Dispatcher.UIThread.Post(() => { if (ReferenceEquals(tab, _current)) UpdateChrome(); });
        engine.Loaded += () => Dispatcher.UIThread.Post(async () =>
        {
            try { await OnLoadedAsync(tab); }
            catch { }                      // a page that loaded after its tab was closed (or a web view that is gone) must never take the app down
        });
        engine.NewWindowRequested += address => Dispatcher.UIThread.Post(() => OnNewWindowRequested(tab, address));
        if (engine is IBrowserEngineFailure failing)
            failing.Failed += message => Dispatcher.UIThread.Post(() => ShowEngineProblem(message, tab.Engine.CurrentUrl ?? tab.Url));

        engine.View.IsVisible = false;
        _content.Children.Add(engine.View);
        _tabStrip.Children.Add(header);
        _tabs.Add(tab);
        if (select || _current is null)
            SelectTab(tab);
        engine.Navigate(url);
    }

    private DateTime _lastPopup = DateTime.MinValue;
    private string? _lastPopupAddress;

    /// <summary>
    /// A page asked for a new window (target=_blank, window.open). It opens as a tab - but only for a real click on a loaded page: the web view also
    /// reports the page we ourselves asked for, which must stay in its own tab (it used to open tab after tab), and the same address is not opened twice in a row.
    /// </summary>
    private void OnNewWindowRequested(Tab tab, string address)
    {
        if (!tab.LoadedOnce)
            return;                                            // part of the page being loaded: it stays in this tab

        static string Plain(string? u) => (u ?? string.Empty).TrimEnd('/');
        var same = string.Equals(Plain(address), Plain(tab.Url), StringComparison.OrdinalIgnoreCase) || string.Equals(Plain(address), Plain(tab.Engine.CurrentUrl), StringComparison.OrdinalIgnoreCase);
        var repeat = address == _lastPopupAddress && (DateTime.UtcNow - _lastPopup).TotalSeconds < 2;
        if (same || repeat || _tabs.Count >= 20)
            return;
        _lastPopup = DateTime.UtcNow;
        _lastPopupAddress = address;
        OpenTab(address);
    }

    private void SelectTab(Tab tab)
    {
        _current = tab;
        foreach (var t in _tabs)
        {
            t.Engine.View.IsVisible = ReferenceEquals(t, tab);
            t.Header.Opacity = ReferenceEquals(t, tab) ? 1.0 : 0.72;
            t.Header.Background = ReferenceEquals(t, tab) ? Res("ThemeCardBrush", Color.Parse("#2B2F36")) : Brushes.Transparent;
        }

        UpdateChrome();
    }

    private void CloseTab(Tab tab)
    {
        var at = _tabs.IndexOf(tab);
        if (at < 0)
            return;
        _tabs.RemoveAt(at);
        _tabStrip.Children.Remove(tab.Header);
        _content.Children.Remove(tab.Engine.View);
        tab.Engine.Dispose();
        if (_tabs.Count == 0)
        {
            _current = null;
            CloseRequested?.Invoke();
            return;
        }

        if (ReferenceEquals(_current, tab))
            SelectTab(_tabs[Math.Clamp(at, 0, _tabs.Count - 1)]);
    }

    public void CloseCurrentTab()
    {
        if (_current is not null)
            CloseTab(_current);
    }

    public void StepTab(int delta)
    {
        if (_tabs.Count < 2 || _current is null)
            return;
        SelectTab(_tabs[(_tabs.IndexOf(_current) + delta + _tabs.Count) % _tabs.Count]);
    }

    // ── navigation ───────────────────────────────────────────────────────────

    public void Navigate(string? text)
    {
        if (_current is null)
        {
            OpenTab(text);
            return;
        }

        var url = BrowserAddress.Normalize(text, _settings.BrowserSearchUrl);
        _current.Url = url;
        _current.Engine.Navigate(url);
        _current.Engine.View.Focus();
    }

    public bool GoBack() => _current?.Engine.GoBack() ?? false;
    public bool GoForward() => _current?.Engine.GoForward() ?? false;

    public void ReloadOrStop()
    {
        if (_current is null)
            return;
        if (_current.Engine.IsLoading)
            _current.Engine.Stop();
        else
            _current.Engine.Reload();
    }

    private async Task OnLoadedAsync(Tab tab)
    {
        var title = tab.Engine.PageTitle;
        string? href = tab.Engine.CurrentUrl;
        if (tab.Engine.SupportsScripts)
        {
            title ??= Decode(await tab.Engine.ScriptAsync("document.title"));
            href = Decode(await tab.Engine.ScriptAsync("location.href")) ?? href;
        }

        href ??= tab.Url;
        if (!string.IsNullOrWhiteSpace(href))
            tab.Url = href!;
        tab.LoadedOnce = true;
        tab.Title = string.IsNullOrWhiteSpace(title) ? BrowserAddress.DisplayHost(tab.Url) : title!;
        tab.HeaderText.Text = tab.Title;
        if (!IsPrivate)
            _history.Add(tab.Title, tab.Url);
        if (Math.Abs(tab.Zoom - 1.0) > 0.001)
            await ApplyZoomAsync(tab);
        if (ReferenceEquals(tab, _current))
        {
            UpdateChrome();
            TitleChanged?.Invoke((IsPrivate ? "Private · " : string.Empty) + tab.Title);
        }
    }

    /// <summary>A page script returns JSON text ("\"Title\""): the string inside, or null.</summary>
    private static string? Decode(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json == "null")
            return null;
        try { return JsonSerializer.Deserialize<string>(json); }
        catch { return json.Trim('"'); }
    }

    private void UpdateChrome()
    {
        var engine = _current?.Engine;
        _back.IsEnabled = engine?.CanGoBack == true;
        _forward.IsEnabled = engine?.CanGoForward == true;
        var loading = engine?.IsLoading == true;
        SetIcon(_reload, loading ? "ui:close" : "ui:refresh");
        ToolTip.SetTip(_reload, loading ? "Stop  (Esc)" : "Reload  (F5)");
        _progress.IsVisible = loading;
        if (!_address.IsFocused)
            _address.Text = _current is null ? string.Empty : (engine?.CurrentUrl ?? _current.Url);
        var secure = (_current is null ? string.Empty : engine?.CurrentUrl ?? _current.Url).StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        _lock.Data = BuiltInIcons.GetGeometry(secure ? "ui:lock" : "ui:search");
        var marked = _current is not null && _bookmarks.Any(b => b.Url == CurrentUrl);
        SetIcon(_star, marked ? "ui:star_filled" : "ui:star_outline");
        _star.Foreground = marked ? new SolidColorBrush(Color.Parse("#EAB308")) : null;
        ToolTip.SetTip(_star, marked ? "Remove the bookmark  (Ctrl+D)" : "Bookmark this page  (Ctrl+D)");
        var zoom = _current?.Zoom ?? 1.0;
        _zoomPill.IsVisible = Math.Abs(zoom - 1.0) > 0.001;
        _zoomPill.Content = $"{Math.Round(zoom * 100)}%";
    }

    // ── bookmarks, history, menus ────────────────────────────────────────────

    public void ToggleBookmark()
    {
        if (_current is null || CurrentUrl is not { } url || !BrowserAddress.IsWebAddress(url))
            return;
        var existing = _bookmarks.FirstOrDefault(b => b.Url == url);
        if (existing is not null)
            _bookmarks.Remove(existing);
        else
            _bookmarks.Add(new BrowserBookmark(string.IsNullOrWhiteSpace(_current.Title) ? BrowserAddress.DisplayHost(url) : _current.Title, url));
        _settings.BrowserBookmarks = _bookmarks.Select(b => new BrowserBookmark(b.Title, b.Url)).ToList();
        _bookmarksChanged(_bookmarks.ToList());
        UpdateChrome();
    }

    private static MenuItem Item(string header, Action action, string? icon = null, string? shortcut = null, bool enabled = true)
    {
        var item = new MenuItem { IsEnabled = enabled };
        item.Header = shortcut is null ? header : new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinWidth = 230,
            Children = { new TextBlock { Text = header }, new TextBlock { Text = shortcut, Opacity = 0.55, Margin = new Thickness(24, 0, 0, 0), [Grid.ColumnProperty] = 1 } }
        };
        if (icon is not null)
            item.Icon = new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = 16, Height = 16 };
        item.Click += (_, _) => action();
        return item;
    }

    private void ShowBookmarksMenu(Control anchor)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item(_bookmarks.Any(b => b.Url == CurrentUrl) ? "Remove this page" : "Bookmark this page", ToggleBookmark, "ui:star_outline", "Ctrl+D"));
        menu.Items.Add(new Separator());
        foreach (var b in _bookmarks)
        {
            var captured = b;
            menu.Items.Add(Item(b.Title.Length > 48 ? b.Title[..48] + "…" : b.Title, () => Navigate(captured.Url), "ui:bookmarks"));
        }

        if (_bookmarks.Count == 0)
            menu.Items.Add(Item("No bookmarks yet", () => { }, enabled: false));
        menu.Open(anchor);
    }

    private void ShowHistoryMenu(Control anchor)
    {
        var menu = new ContextMenu();
        foreach (var h in _history.Recent(15))
        {
            var captured = h;
            menu.Items.Add(Item(h.Title.Length > 56 ? h.Title[..56] + "…" : h.Title, () => Navigate(captured.Url), "ui:history"));
        }

        if (_history.Count == 0)
            menu.Items.Add(Item(IsPrivate ? "Private windows keep no history" : "No history yet", () => { }, enabled: false));
        else
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(Item("Clear history", () => _history.Clear(), "ui:delete"));
        }

        menu.Open(anchor);
    }

    public void ShowMainMenu(Control? anchor = null)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("New tab", () => OpenTab(_settings.BrowserHomeUrl), "ui:add", "Ctrl+T"));
        menu.Items.Add(Item("New private window", () => PrivateWindowRequested?.Invoke(), "ui:incognito", "Ctrl+Shift+N"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Zoom in", () => Zoom(+0.1), "ui:zoom_in", "Ctrl +"));
        menu.Items.Add(Item("Zoom out", () => Zoom(-0.1), "ui:zoom_out", "Ctrl -"));
        menu.Items.Add(Item("Reset zoom", ZoomReset, null, "Ctrl 0"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Find in page", OpenFind, "ui:search", "Ctrl+F"));
        menu.Items.Add(Item("Print…", () => { if (!NeedsScripts()) _ = _current?.Engine.ScriptAsync("window.print()"); }, "ui:print", "Ctrl+P"));
        menu.Items.Add(Item("Developer tools", () => _current?.Engine.OpenDevTools(), "ui:code", "F12"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(IsFullscreen?.Invoke() == true ? "Leave full screen" : "Full screen", ToggleFullscreen, "ui:fullscreen", "F11"));
        menu.Items.Add(Item("Clear browsing data", () => _ = ClearBrowsingDataAsync(), "ui:delete"));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Close browser", () => CloseRequested?.Invoke(), "ui:close"));
        menu.Open(anchor ?? _menuButton);
    }

    public async Task ClearBrowsingDataAsync()
    {
        _history.Clear();
        foreach (var t in _tabs)
            await t.Engine.ClearCookiesAsync();
    }

    // ── zoom, find, scrolling, full screen ───────────────────────────────────

    private async Task ApplyZoomAsync(Tab tab) =>
        await tab.Engine.ScriptAsync($"document.documentElement.style.zoom = '{tab.Zoom.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}'");

    private bool NeedsScripts()
    {
        if (_current is null || _current.Engine.SupportsScripts)
            return false;
        _bannerText.Text = "Zoom, find in page, print and scripted scrolling are not available with this system's web engine (macOS). Use the trackpad / mouse wheel; the page itself still works fully.";
        _banner.IsVisible = true;
        return true;
    }

    public void Zoom(double delta)
    {
        if (_current is null || NeedsScripts())
            return;
        _current.Zoom = Math.Clamp(Math.Round(_current.Zoom + delta, 2), 0.3, 3.0);
        _ = ApplyZoomAsync(_current);
        UpdateChrome();
    }

    public void ZoomReset()
    {
        if (_current is null || NeedsScripts())
            return;
        _current.Zoom = 1.0;
        _ = ApplyZoomAsync(_current);
        UpdateChrome();
    }

    public void OpenFind()
    {
        _findBar.IsVisible = true;
        _findBox.Focus();
        _findBox.SelectAll();
    }

    private void CloseFind()
    {
        _findBar.IsVisible = false;
        _current?.Engine.View.Focus();
    }

    public async Task FindAsync(bool backwards)
    {
        if (_current is null || string.IsNullOrEmpty(_findBox.Text) || NeedsScripts())
            return;
        var text = JsonSerializer.Serialize(_findBox.Text);
        await _current.Engine.ScriptAsync($"window.find({text}, false, {(backwards ? "true" : "false")}, true, false, false, false)");
    }

    public void Scroll(double pixels)
    {
        if (_current?.Engine.SupportsScripts != true)
            return;                    // the page scrolls with the mouse wheel / arrow keys the gamepad mouse sends
        _ = _current.Engine.ScriptAsync($"window.scrollBy({{ top: {pixels.ToString(System.Globalization.CultureInfo.InvariantCulture)}, behavior: 'smooth' }})");
    }

    public void ToggleFullscreen() => FullscreenRequested?.Invoke();

    private void FocusAddress()
    {
        _address.Focus();
        _address.SelectAll();
    }

    // ── keyboard and controller ──────────────────────────────────────────────

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (!IsEffectivelyVisible)
            return;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        var shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        var handled = true;
        switch (e.Key)
        {
            case Key.T when ctrl && !shift: OpenTab(_settings.BrowserHomeUrl); break;
            case Key.N when ctrl && shift: PrivateWindowRequested?.Invoke(); break;
            case Key.W when ctrl: CloseCurrentTab(); break;
            case Key.L when ctrl: FocusAddress(); break;
            case Key.F6: FocusAddress(); break;
            case Key.R when ctrl: case Key.F5: ReloadOrStop(); break;
            case Key.Left when alt: GoBack(); break;
            case Key.Right when alt: GoForward(); break;
            case Key.Tab when ctrl: StepTab(shift ? -1 : 1); break;
            case Key.D when ctrl: ToggleBookmark(); break;
            case Key.F when ctrl: OpenFind(); break;
            case Key.H when ctrl: ShowHistoryMenu(_historyButton); break;
            case Key.P when ctrl: if (!NeedsScripts()) _ = _current?.Engine.ScriptAsync("window.print()"); break;
            case Key.OemPlus or Key.Add when ctrl: Zoom(+0.1); break;
            case Key.OemMinus or Key.Subtract when ctrl: Zoom(-0.1); break;
            case Key.D0 or Key.NumPad0 when ctrl: ZoomReset(); break;
            case Key.F11: ToggleFullscreen(); break;
            case Key.F12: _current?.Engine.OpenDevTools(); break;
            case Key.Escape when _findBar.IsVisible: CloseFind(); break;
            case Key.Escape when _current?.Engine.IsLoading == true: _current.Engine.Stop(); break;
            case Key.Escape when EscapeCloses: CloseRequested?.Invoke(); break;
            default: handled = false; break;
        }

        if (handled)
            e.Handled = true;
    }

    /// <summary>
    /// Controller: LB / RB previous / next tab, B back (closes the tab when there is nothing to go back to), X new tab, Y address bar (on-screen
    /// keyboard), D-pad up / down scrolls and left / right goes back / forward, L3 reloads, R3 full screen, Start the menu, Back closes the tab.
    /// A, the triggers and the left stick are the mouse (gamepad mouse), so links and buttons are clicked with the cursor.
    /// </summary>
    public bool HandleButton(string button)
    {
        switch (button)
        {
            case "LB": if (!_singleTab) StepTab(-1); return true;
            case "RB": if (!_singleTab) StepTab(1); return true;
            case "FaceRight":
                if (!GoBack())
                {
                    if (_tabs.Count > 1) CloseCurrentTab(); else CloseRequested?.Invoke();
                }

                return true;
            case "FaceLeft": OpenTab(_settings.BrowserHomeUrl); return true;
            case "FaceTop": FocusAddress(); AddressBarRequested?.Invoke(); return true;
            case "DpadUp": if (_current?.Engine.SupportsScripts != true) return false; Scroll(-320); return true;
            case "DpadDown": if (_current?.Engine.SupportsScripts != true) return false; Scroll(320); return true;
            case "DpadLeft": GoBack(); return true;
            case "DpadRight": GoForward(); return true;
            case "L3": ReloadOrStop(); return true;
            case "R3": ToggleFullscreen(); return true;
            case "Start": ShowMainMenu(); return true;
            case "Back": if (_tabs.Count > 1) CloseCurrentTab(); else CloseRequested?.Invoke(); return true;
            default: return false;
        }
    }

    // ── problems and closing ─────────────────────────────────────────────────

    private void ShowEngineProblem(string message, string url)
    {
        _bannerText.Text = $"The built-in browser engine could not start ({message}). Opening this page in an app window instead.";
        _banner.IsVisible = true;
        _engineFailed?.Invoke(url);
    }

    /// <summary>Stops every page (private views also forget their cookies); called when the host closes the view.</summary>
    public void Shutdown()
    {
        if (IsPrivate)
            foreach (var t in _tabs)
                _ = t.Engine.ClearCookiesAsync();
        foreach (var t in _tabs.ToList())
            t.Engine.Dispose();
        _tabs.Clear();
    }
}

/// <summary>An engine that can report that the web view could not start (a missing WebView2 / WebKitGTK).</summary>
public interface IBrowserEngineFailure
{
    event Action<string>? Failed;
}
