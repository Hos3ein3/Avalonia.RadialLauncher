using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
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
using RadialLauncher.App.Services.Browser;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.PS5;

/// <summary>
/// PlayStation 5 home screen: a dark, calm, cinematic page where the art of the focused game is the background.
/// Top bar (title tab, round buttons, clock), a row of tiles with the focused one enlarged and a Play pill under it,
/// the story of the focused item, and glass cards of the focused folder along the bottom.
/// All logic (menu data, navigation, launching, settings, input) comes from the shared <see cref="RadialMenuViewModel"/> and services;
/// only the UI lives here, in the PS5 folder, next to the other PS5 screens.
/// </summary>
public sealed class Ps5HomeWindow : Window, IBrowserHost
{
    private enum Zone { Top, Nav, Content }

    private sealed record TopItem(string Icon, string Label, Action Click, bool IsProfile = false, bool IsBack = false, bool IsBell = false);

    public MenuStyleMode Style => MenuStyleMode.PlayStation5;

    private readonly RadialMenuViewModel? _vm;
    private readonly ISoundFeedbackService? _soundFeedback;
    private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.Ordinal);

    // layers: background art, shade, stage (tiles, texts, cards), header, hints, browser
    private readonly Grid _layers = new();
    private readonly Border _bg = new();
    private readonly Image _backA = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, Opacity = 0, IsHitTestVisible = false });
    private readonly Image _backB = CoverArt.Sharp(new Image { Stretch = Stretch.UniformToFill, Opacity = 0, IsHitTestVisible = false });
    private readonly Border _shade = new() { IsHitTestVisible = false, Background = new SolidColorBrush(Color.FromArgb(128, 0, 0, 0)), Opacity = 0 };
    private readonly Border _floor = new() { IsHitTestVisible = false };
    private readonly Canvas _stage = new() { Background = Brushes.Transparent };
    private readonly Grid _header = new() { VerticalAlignment = VerticalAlignment.Top, ColumnDefinitions = new ColumnDefinitions("*,Auto") };
    private readonly StackPanel _headerLeft = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _headerRight = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _title = new() { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _titleBox = new() { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _titleDot = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Border _clockBadge = new() { IsVisible = false, Background = Brushes.Transparent };
    private readonly TextBlock _clockText = new() { FontWeight = FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _browserLayer = new() { IsVisible = false };
    private InputHintsBar? _hints;
    private DispatcherTimer? _clockTimer;

    private readonly TextBlock _label = new() { FontWeight = FontWeight.Normal, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _runDot = RunningBadge(30);
    private readonly StackPanel _labelRow = new() { Orientation = Orientation.Horizontal, Spacing = 14, IsVisible = false, IsHitTestVisible = false };
    private readonly List<(Border Badge, MenuNode Node)> _tileBadges = new();
    private readonly List<(Border Badge, MenuNode Node)> _cardBadges = new();
    private DispatcherTimer? _runningTimer;
    private readonly TextBlock _heroKind = new() { IsVisible = false, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _heroTitle = new() { FontWeight = FontWeight.Light, IsVisible = false, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _heroDesc = new() { IsVisible = false, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.Wrap, MaxLines = 3 };
    private Border? _pill;
    private TextBlock? _pillText;
    private Border? _optionsButton;

    private readonly List<MenuNode> _nodes = new();
    private readonly List<Border> _tiles = new();
    private readonly List<MenuNode> _cardNodes = new();
    private readonly List<Border> _cards = new();
    private readonly List<TopItem> _topItems = new();
    private readonly List<Border> _topControls = new();

    private ConsoleStyleSettings _p = new();
    private int _index;
    private int _cIndex;
    private int _topIndex;
    private Zone _zone = Zone.Nav;
    private bool _isClosing;
    private bool _animate;
    private int _lastDepth = -1;
    private string _cardsKey = string.Empty;
    private string? _backdropKey;
    private bool _backFlip;
    private Point _lastHover;

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;
    public event Action<MenuNode>? NodeOptionsRequested;
    public event Action<string>? BrowserRequested;
    /// <summary>The round Settings button: the quick PlayStation 5 settings (the full Settings stays under Manage and "All settings").</summary>
    public event Action? QuickSettingsRequested;
    public event Action? NotificationsRequested;
    /// <summary>The Store was opened: it has its own page.</summary>
    public event Action<MenuNode>? StoreRequested;
    /// <summary>X / F3 on a game: its detail page.</summary>
    public event Action<MenuNode>? DetailRequested;

    public bool BrowserVisible => _browserLayer.IsVisible;

    public Ps5HomeWindow(RadialMenuViewModel viewModel, ISoundFeedbackService? soundFeedback = null)
    {
        Ps5Tokens.Use(ThemeTokens.PlayStation5);
        _vm = viewModel;
        _soundFeedback = soundFeedback;

        Title = "RadialLauncher — PlayStation 5";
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
        FontFamily = new FontFamily(Ps5Tokens.FontFamilyName);

        foreach (var img in new[] { _backA, _backB })
            img.Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = Ps5Tokens.Backdrop, Easing = new CubicEaseOut() } };
        _shade.Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = Ps5Tokens.Backdrop } };
        _floor.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0.35, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(204, 0, 0, 0), 1) }     // black at 80% from the bottom
        };

        _titleDot.Background = Brushes.White;
        _titleBox.Children.Add(_title);
        _titleBox.Children.Add(_titleDot);
        _headerLeft.Children.Add(_titleBox);
        _clockBadge.Child = _clockText;
        Grid.SetColumn(_headerRight, 1);
        _header.Children.Add(_headerLeft);
        _header.Children.Add(_headerRight);

        _hints = new InputHintsBar { Margin = new Thickness(48, 0, 48, 18), VerticalAlignment = VerticalAlignment.Bottom, ShowOptionsHint = true };

        _layers.Children.Add(_bg);
        _layers.Children.Add(_backA);
        _layers.Children.Add(_backB);
        _layers.Children.Add(_shade);
        _layers.Children.Add(_floor);
        _layers.Children.Add(_stage);
        _layers.Children.Add(_header);
        _layers.Children.Add(_hints);
        _browserLayer.Bind(Border.BackgroundProperty, this.GetResourceObservable("ThemeSurfaceBrush"));
        _layers.Children.Add(_browserLayer);
        Content = _layers;

        AddHandler(KeyDownEvent, OnWindowKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _stage.SizeChanged += (_, _) => Layout(animate: false);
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
        _layers.Opacity = 1;
        if (_vm is null)
            return;

        Ps5Tokens.Use(ThemeTokens.PlayStation5);
        if (!_vm.Settings.RememberLastFolder)
            _vm.ResetToRoot();

        WindowFocusHelper.PositionFullScreen(this, _vm.Settings);
        UiScale.Apply(this, _vm.Settings);
        ApplyPalette();
        _clockTimer?.Stop();
        _clockTimer = MenuClockHelper.AttachClock(_clockText, _clockBadge, _vm.Settings.ShowDateAndTime, _vm.Settings.ClockScalePercent, Ps5Tokens.TabSize * 0.8 * Scale, format: _vm.Settings.ClockFormat);

        _lastDepth = -1;
        _stage.Opacity = 1;
        _stage.RenderTransform = null;
        Rebuild();
        WindowFocusHelper.ApplyHideShell(this, _vm.Settings);
        Show();
        WindowFocusHelper.BringToFront(this, this);
    }

    private static Color Parse(string? hex, Color fallback) => hex is not null && Color.TryParse(hex.Trim(), out var c) ? c : fallback;
    private static Color Alpha(Color c, double a) => Color.FromArgb((byte)Math.Round(255 * a), c.R, c.G, c.B);

    private void ApplyPalette()
    {
        if (_vm is null)
            return;

        var def = ConsoleStyles.Default(Style);
        _p = _vm.Settings.ConsoleStyleFor(Style);
        var top = Parse(_p.BackgroundTop, Parse(def.BackgroundTop, Ps5Tokens.FallbackTop));
        var bottom = Parse(_p.BackgroundBottom, Parse(def.BackgroundBottom, Ps5Tokens.FallbackBottom));
        var card = Parse(_p.Card, Parse(def.Card, Colors.Gray));
        var text = Parse(_p.Text, Ps5Tokens.TextPrimary);
        var accent = Parse(_p.Accent, Ps5Tokens.TextPrimary);

        var opacity = Math.Clamp(_vm.Settings.OpacityPercent / 100.0, 0.3, 1.0);
        Color WithAlpha(Color c) => Color.FromArgb((byte)Math.Round(c.A * opacity), c.R, c.G, c.B);
        _bg.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(WithAlpha(top), 0), new GradientStop(WithAlpha(bottom), 1) }
        };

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
        _label.Foreground = _heroTitle.Foreground = new SolidColorBrush(text);
        _heroKind.Foreground = new SolidColorBrush(Ps5Tokens.TextSecondary);
        _heroDesc.Foreground = Brushes.White;                // the game's facts and description: white
    }

    private IBrush TextBrush => new SolidColorBrush(Parse(_p.Text, Ps5Tokens.TextPrimary));
    private Color CardColor => Parse(_p.Card, Parse(ConsoleStyles.Default(Style).Card, Colors.Gray));

    // ── geometry ─────────────────────────────────────────────────────────────

    private double W => _stage.Bounds.Width > 10 ? _stage.Bounds.Width : Math.Max(800, ClientSize.Width);
    private double H => _stage.Bounds.Height > 10 ? _stage.Bounds.Height : Math.Max(600, ClientSize.Height);

    /// <summary>1.0 at the 1920x1080 design base; the whole page scales with the window (720p, 1440p, 4K ...).</summary>
    private double Scale => Math.Clamp(Math.Min(W / 1920.0, H / 1080.0), 0.45, 3.0);

    private double SafeX => W * Ps5Tokens.SafeMarginRatio;
    private double TileBase => Math.Clamp(_p.TileSizePx <= 0 ? Ps5Tokens.TileSize : _p.TileSizePx * (Ps5Tokens.TileSize / 170.0), 110, 280);
    private bool Motion => _vm?.Settings.ReduceAnimation != true;

    // ── build ────────────────────────────────────────────────────────────────

    private void Rebuild()
    {
        if (_vm is null)
            return;

        var keepIndex = _vm.IsLiveRefresh;
        var (savedIndex, savedC, savedZone) = (_index, _cIndex, _zone);

        var current = _vm.OpenRingCategories.Count > 0 ? _vm.OpenRingCategories[^1] : null;
        _title.Text = _vm.OpenRingCategories.Count <= 1 || current is null || string.IsNullOrWhiteSpace(current.Name) ? AppStrings.HomeTitle : current.Name;

        SlideStageIn();

        _stage.Children.Clear();
        _tileBadges.Clear();
        _cardBadges.Clear();
        _tiles.Clear();
        _cards.Clear();
        _cardNodes.Clear();
        _cardsKey = string.Empty;
        _nodes.Clear();
        _nodes.AddRange(_vm.CurrentItems.Where(n => n.IsEnabled).Take(200));
        _index = 0;
        _cIndex = 0;
        _topIndex = 0;
        _zone = Zone.Nav;
        _animate = false;

        BuildTopBar();

        for (var i = 0; i < _nodes.Count; i++)
        {
            var tile = BuildTile(_nodes[i]);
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
                    _zone = Zone.Nav;
                    _cIndex = 0;
                    PlayHover();
                    Layout(animate: true);
                }
            };
            HoverFocus(tile, () =>
            {
                if (_zone == Zone.Nav && _index == captured)
                    return;
                _zone = Zone.Nav;
                _index = captured;
                _cIndex = 0;
                PlayHover();
                Layout(animate: true);
            });
            tile.IsVisible = false;
            _stage.Children.Add(tile);
            _tiles.Add(tile);
        }

        BuildActions();
        if (_labelRow.Children.Count == 0)
        {
            _labelRow.Children.Add(_runDot);
            _labelRow.Children.Add(_label);
        }

        foreach (var tb in new Control[] { _labelRow, _heroKind, _heroTitle, _heroDesc })
            _stage.Children.Add(tb);

        if (keepIndex)
        {
            _index = Math.Clamp(savedIndex, 0, Math.Max(0, _nodes.Count - 1));
            _cIndex = Math.Max(0, savedC);
            _zone = savedZone;
        }

        Layout(animate: false);
    }

    private void BuildTopBar()
    {
        if (_vm is null)
            return;

        _topItems.Clear();
        _topControls.Clear();
        _headerLeft.Children.Clear();
        _headerRight.Children.Clear();

        if (_vm.CanGoBack)
            _topItems.Add(new TopItem("ui:chevron_left", "Back", () => { PlayClick(); _vm.GoBack(); }, IsBack: true));
        _topItems.Add(new TopItem("builtin:apps", "Manage", () => { PlayClick(); AnimatedClose(() => ManageRequested?.Invoke()); }));
        _topItems.Add(new TopItem("builtin:settings", "Settings", () => { PlayClick(); { if (QuickSettingsRequested is not null) QuickSettingsRequested.Invoke(); else AnimatedClose(() => SettingsRequested?.Invoke()); }; }));
        _topItems.Add(new TopItem("builtin:bell", "Notifications", () => { PlayClick(); NotificationsRequested?.Invoke(); }, IsBell: true));
        foreach (var kind in HeaderActions.All.Where(k => k != HeaderActionKind.Profile && HeaderActions.Visible(_vm.Settings, Style, k)))
        {
            var k = kind;
            _topItems.Add(new TopItem(HeaderActions.Icon(k), HeaderActions.Title(k), () => { PlayClick(); HeaderActions.Invoke?.Invoke(k); }));
        }

        if (HeaderActions.Visible(_vm.Settings, Style, HeaderActionKind.Profile))
            _topItems.Add(new TopItem("builtin:user", "Switch profile", () => { PlayClick(); HeaderActions.Invoke?.Invoke(HeaderActionKind.Profile); }, IsProfile: true));

        for (var i = 0; i < _topItems.Count; i++)
        {
            var item = _topItems[i];
            var circle = new Border
            {
                Width = Ps5Tokens.CircleButton,
                Height = Ps5Tokens.CircleButton,
                CornerRadius = new CornerRadius(Ps5Tokens.CircleButton / 2),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(0),
                RenderTransformOrigin = RelativePoint.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
                ClipToBounds = true,
                Child = new PathIcon { Data = BuiltInIcons.GetGeometry(item.Icon), Width = Ps5Tokens.CircleButton * 0.5, Height = Ps5Tokens.CircleButton * 0.5, Foreground = TextBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            if (item.IsProfile && HeaderActions.Avatar?.Invoke() is { } avatar)
                circle.Child = new Image { Source = avatar, Stretch = Stretch.UniformToFill };
            if (item.IsBell && NotificationHistory.UnreadCount > 0)
            {
                // a red dot on the bell while there is something unread
                var icon = circle.Child;
                circle.Child = null;
                circle.ClipToBounds = false;
                circle.Child = new Grid
                {
                    Children =
                    {
                        icon!,
                        new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Ps5Tokens.DangerAccent), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 6, 0), IsHitTestVisible = false }
                    }
                };
            }
            ToolTip.SetTip(circle, item.Label);
            AutomationProperties.SetName(circle, item.Label);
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
            _topControls.Add(circle);
            if (item.IsBack)
                _headerLeft.Children.Insert(0, circle);
            else
                _headerRight.Children.Add(circle);
        }

        _headerRight.Children.Add(_clockBadge);
        _headerLeft.Children.Add(_titleBox);
    }

    private void BuildActions()
    {
        _pillText = new TextBlock { FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Colors.Black), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        _pill = new Border
        {
            Height = Ps5Tokens.PillHeight,
            CornerRadius = new CornerRadius(Ps5Tokens.PillHeight / 2),
            Background = Brushes.White,
            Padding = new Thickness(40, 0),
            RenderTransformOrigin = RelativePoint.TopLeft,
            Cursor = new Cursor(StandardCursorType.Hand),
            IsVisible = false,
            Child = _pillText
        };
        _pill.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_pill).Properties.IsLeftButtonPressed)
                ActivateNav();
        };

        _optionsButton = new Border
        {
            Width = Ps5Tokens.CircleButton,
            Height = Ps5Tokens.CircleButton,
            CornerRadius = new CornerRadius(Ps5Tokens.CircleButton / 2),
            Background = new SolidColorBrush(Ps5Tokens.SurfaceFocus),
            RenderTransformOrigin = RelativePoint.TopLeft,
            Cursor = new Cursor(StandardCursorType.Hand),
            IsVisible = false,
            Child = new PathIcon { Data = BuiltInIcons.GetGeometry("ui:more_vert"), Width = Ps5Tokens.CircleButton * 0.5, Height = Ps5Tokens.CircleButton * 0.5, Foreground = TextBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        ToolTip.SetTip(_optionsButton, "Options");
        AutomationProperties.SetName(_optionsButton, "Options");
        _optionsButton.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_optionsButton).Properties.IsLeftButtonPressed)
                RequestNodeOptions();
        };

        _stage.Children.Add(_pill);
        _stage.Children.Add(_optionsButton);
    }

    private Border BuildTile(MenuNode node)
    {
        var radius = Ps5Tokens.TileRadius;
        var face = new Grid { IsHitTestVisible = false };
        var cover = CoverImage(node, 512);
        if (cover is not null)
            face.Children.Add(cover);
        else
            face.Children.Add(IconFor(node, Ps5Tokens.TileSize));

        var tileBadge = RunningBadge(40);
        tileBadge.HorizontalAlignment = HorizontalAlignment.Right;
        tileBadge.VerticalAlignment = VerticalAlignment.Top;
        tileBadge.Margin = new Thickness(0, 8, 8, 0);
        tileBadge.IsVisible = RunningAppDetector.IsRunning(node);
        face.Children.Add(tileBadge);
        _tileBadges.Add((tileBadge, node));

        var tile = new Border
        {
            Width = Ps5Tokens.TileSize,
            Height = Ps5Tokens.TileSize,
            CornerRadius = new CornerRadius(radius),
            Background = cover is null ? new SolidColorBrush(Alpha(TileColor(node), 0.92)) : new SolidColorBrush(Ps5Tokens.Surface),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(0),
            ClipToBounds = true,
            RenderTransformOrigin = RelativePoint.TopLeft,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = face
        };
        AutomationProperties.SetName(tile, node.Name);
        return tile;
    }

    private Border BuildCard(MenuNode node)
    {
        var face = new Grid { IsHitTestVisible = false };
        var cover = CoverImage(node, 720);
        face.Children.Add(cover ?? IconFor(node, Ps5Tokens.CardHeight * 0.7));
        face.Children.Add(new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Height = Ps5Tokens.CardHeight * 0.55,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Color.FromArgb(190, 0, 0, 0), 1) }
            }
        });
        var cardDot = RunningBadge(28);
        cardDot.IsVisible = RunningAppDetector.IsRunning(node);
        _cardBadges.Add((cardDot, node));
        face.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(18, 0, 18, 14),
            Children =
            {
                cardDot,
                new TextBlock { Text = node.Name, FontSize = Ps5Tokens.CaptionSize - 4, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 270, VerticalAlignment = VerticalAlignment.Center }
            }
        });
        if (node.Type == MenuNodeType.App)
        {
            face.Children.Add(new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(18, 0, 0, 56),
                Child = new PathIcon { Data = Geometry.Parse("M8 5V19L19 12Z"), Width = 16, Height = 16, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
        }

        if (node.PriceBadge is { Length: > 0 } price)
        {
            face.Children.Add(new Border
            {
                Background = new SolidColorBrush(Ps5Tokens.Accent),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 4),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 12, 12, 0),
                Child = new TextBlock { Text = price, FontSize = 18, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White }
            });
        }

        var card = new Border
        {
            Width = Ps5Tokens.CardWidth,
            Height = Ps5Tokens.CardHeight,
            CornerRadius = new CornerRadius(Ps5Tokens.CardRadius),
            Background = new SolidColorBrush(cover is null ? Alpha(TileColor(node), 0.7) : Ps5Tokens.Surface),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(0),
            ClipToBounds = true,
            RenderTransformOrigin = RelativePoint.TopLeft,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = face
        };
        AutomationProperties.SetName(card, node.Name);
        return card;
    }

    /// <summary>The "running" mark: a green disc with a white play triangle.</summary>
    private static Border RunningBadge(double size) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(size / 2),
        Background = new SolidColorBrush(Color.Parse("#2EBD6B")),
        BorderBrush = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255)),
        BorderThickness = new Thickness(Math.Max(1.5, size / 12)),
        IsHitTestVisible = false,
        VerticalAlignment = VerticalAlignment.Center,
        IsVisible = false,
        Child = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M8 5V19L19 12Z"),
            Fill = Brushes.White,
            Stretch = Stretch.Uniform,
            Width = size * 0.5,
            Height = size * 0.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        }
    };

    /// <summary>Shows or hides the running marks (tiles, cards, the name under the focused tile) after the list of running programs changed.</summary>
    public void RefreshRunning()
    {
        foreach (var (badge, node) in _tileBadges.Concat(_cardBadges))
            badge.IsVisible = RunningAppDetector.IsRunning(node);
        if (CurrentNav is { } nav)
            _runDot.IsVisible = RunningAppDetector.IsRunning(nav);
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

    private void OnRunningChanged() => Dispatcher.UIThread.Post(() => { if (IsVisible) RefreshRunning(); });

    private Color TileColor(MenuNode node) =>
        !string.IsNullOrWhiteSpace(node.CustomColorHex) && Color.TryParse(node.CustomColorHex.Trim(), out var custom) ? custom : CardColor;

    private Image? CoverImage(MenuNode node, int decodeWidth)
    {
        if (!CoverArt.Has(node))
            return null;
        var bmp = CoverArt.Load(node.CoverArtPath, decodeWidth);
        if (bmp is null)
            return null;
        return CoverArt.Sharp(new Image { Source = bmp, Stretch = Stretch.UniformToFill, IsHitTestVisible = false });
    }

    private Control IconFor(MenuNode node, double size)
    {
        var bmp = GetCachedBitmap(node.IconPath);
        if (bmp is not null)
            return CoverArt.Sharp(new Image { Source = bmp, Width = size * 0.62, Height = size * 0.62, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });

        var key = node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true
            ? node.IconPath
            : node.Type == MenuNodeType.Category ? "builtin:folder" : "ui:app";
        return new PathIcon
        {
            Data = BuiltInIcons.GetGeometry(key),
            Width = size * 0.5,
            Height = size * 0.5,
            Foreground = TextBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    // ── layout ───────────────────────────────────────────────────────────────

    private static TransformOperations ScaleOp(double s) =>
        TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"scale({s:0.####})"));

    private Transitions MakeTransitions() => new()
    {
        new DoubleTransition { Property = Canvas.LeftProperty, Duration = Ps5Tokens.Move, Easing = new CubicEaseOut() },
        new DoubleTransition { Property = Canvas.TopProperty, Duration = Ps5Tokens.Move, Easing = new CubicEaseOut() },
        new DoubleTransition { Property = OpacityProperty, Duration = Ps5Tokens.Move, Easing = new CubicEaseOut() },
        new TransformOperationsTransition { Property = RenderTransformProperty, Duration = Ps5Tokens.Move, Easing = new CubicEaseOut() }
    };

    /// <summary>Moves a control to its place; controls already on screen glide there, new ones jump so nothing flies in from an old spot.</summary>
    private void Place(Control c, double x, double y, double scale = 1.0, double opacity = 1.0)
    {
        var glide = _animate && c.IsVisible && Motion;
        if (!glide)
            c.Transitions = null;
        else if (c.Transitions is null)
            c.Transitions = MakeTransitions();

        c.IsVisible = true;
        Canvas.SetLeft(c, x);
        Canvas.SetTop(c, y);
        c.Opacity = opacity;
        c.RenderTransform = ScaleOp(scale);

        if (!glide && Motion)
            Dispatcher.UIThread.Post(() => c.Transitions = MakeTransitions(), DispatcherPriority.Render);
    }

    private void SetFocusLook(Border b, bool focused, double thickness = 4)
    {
        b.BorderThickness = new Thickness(focused ? thickness : 0);
        b.BoxShadow = focused
            ? new BoxShadows(new BoxShadow { Blur = 30, Color = Color.FromArgb(150, 255, 255, 255), OffsetX = 0, OffsetY = 0 })
            : default;
    }

    private MenuNode? CurrentNav => _nodes.Count == 0 ? null : _nodes[Math.Clamp(_index, 0, _nodes.Count - 1)];

    private List<MenuNode> ChildrenOfCurrent() =>
        CurrentNav is { Type: MenuNodeType.Category } node ? node.Children.Where(c => c.IsEnabled).Take(60).ToList() : new List<MenuNode>();

    /// <summary>The item the focus is on (a tile or a card), or null on the round buttons.</summary>
    public MenuNode? FocusedNode()
    {
        if (_zone == Zone.Top)
            return null;
        if (_zone == Zone.Content && _cardNodes.Count > 0)
            return _cardNodes[Math.Clamp(_cIndex, 0, _cardNodes.Count - 1)];
        return CurrentNav;
    }

    private void Layout(bool animate)
    {
        if (_vm is null || _stage.Bounds.Width < 10)
            return;

        _animate = animate;
        var k = Scale;
        var mx = SafeX;

        // header
        _header.Margin = new Thickness(mx, Ps5Tokens.TopBarY * k, mx, 0);
        _title.FontSize = Ps5Tokens.TabSize * k;
        _titleDot.Width = _titleDot.Height = 8 * k;
        _titleDot.CornerRadius = new CornerRadius(4 * k);
        _headerLeft.Spacing = 18 * k;
        _headerRight.Spacing = 16 * k;
        _clockText.FontSize = Ps5Tokens.TabSize * 0.8 * k * Math.Clamp((_vm.Settings.ClockScalePercent) / 100.0, 0.5, 2.5);
        if (_hints is not null)
            _hints.Margin = new Thickness(mx, 0, mx, 18 * k);
        for (var i = 0; i < _topControls.Count; i++)
        {
            var c = _topControls[i];
            c.Width = c.Height = Ps5Tokens.CircleButton * k;
            c.CornerRadius = new CornerRadius(Ps5Tokens.CircleButton * k / 2);
            var focused = _zone == Zone.Top && i == _topIndex;
            c.BorderThickness = new Thickness(focused ? 3 * k : 0);
            c.Background = focused ? new SolidColorBrush(Ps5Tokens.SurfaceFocus) : Brushes.Transparent;
            c.RenderTransform = ScaleOp(focused ? 1.1 : 1.0);
            if (c.Child is PathIcon icon)
                icon.Width = icon.Height = Ps5Tokens.CircleButton * k * 0.5;
        }

        LayoutTiles(k, mx);
        LayoutCards(k, mx);
        LayoutTexts(k, mx);
        UpdateBackdrop();
    }

    private void LayoutTiles(double k, double mx)
    {
        var rowY = Ps5Tokens.RowY * k;
        var full = TileBase;
        var fullScale = k * full / Ps5Tokens.TileSize;
        var dimScale = fullScale * Ps5Tokens.TileDimScale;
        var gap = Ps5Tokens.TileGap * k;

        var first = Math.Clamp(_index - 1, 0, Math.Max(0, _nodes.Count - 1));
        var x = mx;
        double selX = mx;
        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = _tiles[i];
            if (i < first || x > W)
            {
                tile.IsVisible = false;
                continue;
            }

            var selected = i == _index;
            var scale = selected ? fullScale : dimScale;
            var focused = selected && _zone == Zone.Nav;
            SetFocusLook(tile, focused);
            Place(tile, x, rowY, scale, selected ? 1.0 : Ps5Tokens.TileDimOpacity);
            tile.ZIndex = selected ? 2 : 0;
            if (selected)
                selX = x;
            x += Ps5Tokens.TileSize * scale + gap;
        }

        // label, Play pill and options button under the focused tile
        var node = CurrentNav;
        var tileBottom = rowY + Ps5Tokens.TileSize * fullScale;
        if (node is null)
        {
            _labelRow.IsVisible = false;
            if (_pill is not null) _pill.IsVisible = false;
            if (_optionsButton is not null) _optionsButton.IsVisible = false;
            return;
        }

        _label.Text = node.Name;
        _label.FontSize = Ps5Tokens.CaptionSize * k;
        _label.MaxWidth = Math.Max(120, W * 0.4) - 40;
        _runDot.IsVisible = RunningAppDetector.IsRunning(node);
        _runDot.Width = _runDot.Height = 32 * k;
        _runDot.CornerRadius = new CornerRadius(16 * k);
        _labelRow.IsVisible = true;
        Canvas.SetLeft(_labelRow, selX);
        Canvas.SetTop(_labelRow, tileBottom + 14 * k);

        if (_pill is not null && _pillText is not null && _optionsButton is not null)
        {
            var danger = node.AppDetails is { LaunchType: LaunchType.EndTask, Command.Length: > 0 };
            _pillText.Text = ActionText(node);
            _pillText.FontSize = Ps5Tokens.BodySize * k * 0.85;
            _pill.Background = danger ? new SolidColorBrush(Ps5Tokens.DangerAccent) : Brushes.White;
            _pillText.Foreground = danger ? Brushes.White : Brushes.Black;
            var pillY = tileBottom + (14 + Ps5Tokens.CaptionSize + 22) * k;
            var pillH = Ps5Tokens.PillHeight * k;
            _pill.Height = pillH;
            _pill.CornerRadius = new CornerRadius(pillH / 2);
            _pill.Padding = new Thickness(40 * k, 0);
            _pill.IsVisible = true;
            _pill.RenderTransform = null;
            Canvas.SetLeft(_pill, selX);
            Canvas.SetTop(_pill, pillY);
            _pill.Opacity = _vm?.IsNodeAvailable(node) == false ? 0.45 : 1;

            _pill.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var pillW = _pill.DesiredSize.Width;
            var circle = Ps5Tokens.CircleButton * k;
            _optionsButton.Width = _optionsButton.Height = circle;
            _optionsButton.CornerRadius = new CornerRadius(circle / 2);
            _optionsButton.IsVisible = true;
            _optionsButton.RenderTransform = null;
            Canvas.SetLeft(_optionsButton, selX + pillW + 16 * k);
            Canvas.SetTop(_optionsButton, pillY + (pillH - circle) / 2);
            if (_optionsButton.Child is PathIcon icon)
                icon.Width = icon.Height = circle * 0.5;
        }
    }

    private static string ActionText(MenuNode node) =>
        node.Type == MenuNodeType.Category ? "Open"
        : node.AppDetails?.LaunchType == LaunchType.EndTask ? (string.IsNullOrEmpty(node.AppDetails.Command) ? "Total" : "Close")
        : "Play";

    private void LayoutCards(double k, double mx)
    {
        var children = ChildrenOfCurrent();
        var key = CurrentNav is { } nav ? nav.Id.ToString() + ":" + children.Count : string.Empty;
        if (key != _cardsKey)
        {
            _cardsKey = key;
            foreach (var old in _cards)
                _stage.Children.Remove(old);
            _cards.Clear();
            _cardBadges.Clear();
            _cardNodes.Clear();
            _cardNodes.AddRange(children);
            for (var i = 0; i < _cardNodes.Count; i++)
            {
                var card = BuildCard(_cardNodes[i]);
                var captured = i;
                card.PointerPressed += (_, e) =>
                {
                    if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
                        return;
                    if (_zone == Zone.Content && _cIndex == captured)
                        ActivateCurrent();
                    else
                    {
                        _zone = Zone.Content;
                        _cIndex = captured;
                        PlayHover();
                        Layout(animate: true);
                    }
                };
                HoverFocus(card, () =>
                {
                    if (_zone == Zone.Content && _cIndex == captured)
                        return;
                    _zone = Zone.Content;
                    _cIndex = captured;
                    PlayHover();
                    Layout(animate: true);
                });
                card.IsVisible = false;
                _stage.Children.Add(card);
                _cards.Add(card);
            }

            if (_cIndex >= _cards.Count)
                _cIndex = Math.Max(0, _cards.Count - 1);
        }

        var cw = Ps5Tokens.CardWidth * k;
        var ch = Ps5Tokens.CardHeight * k;
        var gap = Ps5Tokens.CardGap * k;
        var top = H - Ps5Tokens.HintsReserve * k - ch;
        var first = Math.Max(0, _cIndex - 2);
        if (_zone != Zone.Content)
            first = 0;
        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            var x = mx + (i - first) * (cw + gap);
            if (i < first || x > W)
            {
                card.IsVisible = false;
                continue;
            }

            var focused = _zone == Zone.Content && i == _cIndex;
            SetFocusLook(card, focused);
            var s = k * (focused ? Ps5Tokens.FocusScaleCard : 1.0);
            var off = focused ? (Ps5Tokens.FocusScaleCard - 1) / 2 : 0;
            Place(card, x - off * cw, top - off * ch, s, _zone == Zone.Content && !focused ? Ps5Tokens.TileDimOpacity : 1.0);
            card.ZIndex = focused ? 2 : 0;
        }
    }

    private void LayoutTexts(double k, double mx)
    {
        var node = FocusedNode() ?? CurrentNav;
        if (node is null)
        {
            _heroKind.IsVisible = _heroTitle.IsVisible = _heroDesc.IsVisible = false;
            return;
        }

        var cardsTop = H - Ps5Tokens.HintsReserve * k - Ps5Tokens.CardHeight * k;
        var hasCards = _cards.Count > 0;
        var bottom = hasCards ? cardsTop - 36 * k : H - Ps5Tokens.HintsReserve * k;
        var width = Math.Max(300, W * 0.6);

        string? kind;
        string? desc;
        if (node.Type == MenuNodeType.Category)
        {
            var kids = node.Children.Where(c => c.IsEnabled).ToList();
            kind = $"Folder · {kids.Count} item(s)";
            desc = kids.Count == 0 ? "Empty" : string.Join(" · ", kids.Take(5).Select(c => c.Name));
        }
        else
        {
            kind = GameInfoDisplay.Headline(node) ?? (node.PriceBadge is { Length: > 0 } price ? $"Best price now {price}" : "Ready to launch");
            // the facts (year, genres, studio, Metacritic, rating, time to beat) on one line, then the short description
            var facts = GameInfoDisplay.Detail(node)?.Replace("\n", "  ·  ");
            var summary = GameInfoDisplay.Summary(node);
            desc = facts is not null && summary is not null ? facts + "\n" + summary : summary ?? facts;
        }

        void Put(TextBlock tb, string? text, double size, double y)
        {
            tb.Text = text ?? string.Empty;
            tb.IsVisible = !string.IsNullOrWhiteSpace(text);
            tb.FontSize = size * k;
            tb.MaxWidth = width;
            Canvas.SetLeft(tb, mx);
            Canvas.SetTop(tb, y);
        }

        var descLines = string.IsNullOrEmpty(desc) ? 1 : Math.Min(3, desc.Count(c => c == '\n') + 1 + (desc.Length > 140 ? 1 : 0));
        var descH = Ps5Tokens.BodySize * k * 1.5 * descLines;
        var titleH = Ps5Tokens.TitleSize * k * 1.3;
        var kindH = Ps5Tokens.CaptionSize * k * 1.5;
        var descY = bottom - descH;
        var titleY = descY - titleH - 6 * k;
        var kindY = titleY - kindH - 4 * k;
        Put(_heroDesc, desc, Ps5Tokens.BodySize, descY);
        Put(_heroTitle, node.Name, Ps5Tokens.TitleSize, titleY);
        Put(_heroKind, kind, Ps5Tokens.CaptionSize, kindY);
    }

    private void UpdateBackdrop()
    {
        var focus = FocusedNode();
        var path = focus is not null && CoverArt.Has(focus) ? focus.CoverArtPath
            : CurrentNav is { } nav && CoverArt.Has(nav) ? nav.CoverArtPath
            : null;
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
        _shade.Opacity = 1;          // black at 50% over the art, plus the gradient from the bottom
    }

    /// <summary>Opening a folder slides the new page in from the right, going back from the left.</summary>
    private void SlideStageIn()
    {
        if (_vm is null)
            return;

        var depth = _vm.OpenRingCategories.Count;
        var direction = _lastDepth < 0 ? 0 : depth >= _lastDepth ? 1 : -1;
        _lastDepth = depth;
        if (direction == 0 || !Motion || !IsVisible)
            return;

        _stage.Transitions = null;
        _stage.Opacity = 0;
        _stage.RenderTransform = TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"translate({direction * 70}px,0px)"));
        Dispatcher.UIThread.Post(() =>
        {
            _stage.Transitions = new Transitions
            {
                new DoubleTransition { Property = OpacityProperty, Duration = Ps5Tokens.Appear, Easing = new CubicEaseOut() },
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = Ps5Tokens.Appear, Easing = new CubicEaseOut() }
            };
            _stage.Opacity = 1;
            _stage.RenderTransform = TransformOperations.Parse("translate(0px,0px)");
        }, DispatcherPriority.Render);
    }

    /// <summary>Mouse hover moves the focus like the arrow keys do; only a real mouse movement counts, so tiles sliding under a resting cursor do not steal it.</summary>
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

    // ── navigation ───────────────────────────────────────────────────────────

    private void Dir(MenuNavAction a)
    {
        if (a is not (MenuNavAction.Left or MenuNavAction.Right or MenuNavAction.Up or MenuNavAction.Down))
            return;

        var horizontal = a is MenuNavAction.Left or MenuNavAction.Right;
        var delta = a is MenuNavAction.Right or MenuNavAction.Down ? 1 : -1;

        if (_zone == Zone.Top)
        {
            if (!horizontal)
            {
                if (delta > 0) { _zone = Zone.Nav; Moved(false); }
                return;
            }

            var next = Math.Clamp(_topIndex + delta, 0, Math.Max(0, _topItems.Count - 1));
            if (next != _topIndex) { _topIndex = next; Moved(false); }
            return;
        }

        if (_zone == Zone.Content)
        {
            if (horizontal)
            {
                var next = Math.Clamp(_cIndex + delta, 0, Math.Max(0, _cards.Count - 1));
                if (next != _cIndex) { _cIndex = next; Moved(); }
            }
            else if (delta < 0) { _zone = Zone.Nav; Moved(false); }
            return;
        }

        if (!horizontal)
        {
            if (delta > 0 && _cards.Count > 0) { _zone = Zone.Content; Moved(false); }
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

    private void Moved(bool animate = true)
    {
        PlayHover();
        Layout(animate);
    }

    /// <summary>LB / RB (L1 / R1) and Page Up / Down: the previous / next tile, wherever the focus is.</summary>
    public void StepCategory(int delta)
    {
        if (_nodes.Count == 0)
            return;
        var next = Math.Clamp(_index + delta, 0, _nodes.Count - 1);
        if (next == _index)
            return;
        _index = next;
        _cIndex = 0;
        if (_zone == Zone.Content)
            _zone = Zone.Nav;
        Moved();
    }

    /// <summary>Tab / Shift+Tab: the next / previous tile, round to the other end after the last / first.</summary>
    public void CycleTile(int delta)
    {
        if (_nodes.Count == 0)
            return;
        _index = (_index + delta + _nodes.Count) % _nodes.Count;
        _cIndex = 0;
        if (_zone != Zone.Nav)
            _zone = Zone.Nav;
        Moved();
    }

    private void ActivateNav()
    {
        var node = CurrentNav;
        if (node is null || _vm is null || !_vm.IsNodeAvailable(node))
            return;
        Launch(node);
    }

    private void ActivateCurrent()
    {
        if (_vm is null)
            return;

        if (_zone == Zone.Top)
        {
            if (_topIndex >= 0 && _topIndex < _topItems.Count)
                _topItems[_topIndex].Click();
            return;
        }

        if (_zone == Zone.Content)
        {
            if (_cardNodes.Count > 0 && _vm.IsNodeAvailable(_cardNodes[Math.Clamp(_cIndex, 0, _cardNodes.Count - 1)]))
                Launch(_cardNodes[Math.Clamp(_cIndex, 0, _cardNodes.Count - 1)]);
            return;
        }

        ActivateNav();
    }

    private void Launch(MenuNode node)
    {
        if (_vm is null)
            return;
        PlayClick();
        if (node.Type == MenuNodeType.App && BrowserService.WantsEmbedded(node.AppDetails, _vm.Settings))
        {
            BrowserRequested?.Invoke(node.AppDetails!.Command);        // opens over the menu, which stays
            return;
        }

        if (node.Type == MenuNodeType.Category && node.LoadKey == "store" && StoreRequested is not null)
            StoreRequested.Invoke(node);                               // the Store is a page of its own, not a row of this one
        else if (node.Type == MenuNodeType.Category)
            _vm.OpenCategory(node);
        else if (node.KeepsMenuOpen())
            AppLaunchRequested?.Invoke(node);                          // Task manager rows act in place
        else
            AnimatedClose(() => AppLaunchRequested?.Invoke(node));
    }

    /// <summary>Start / Menu key: asks for the small options menu of the focused item. False when nothing is focused.</summary>
    public bool RequestNodeOptions()
    {
        if (FocusedNode() is not { } node)
            return false;
        PlayClick();
        NodeOptionsRequested?.Invoke(node);
        return true;
    }

    /// <summary>X / F3: the detail page of the focused game; false (nothing happens) when the focus is not on a game.</summary>
    public bool RequestDetail()
    {
        if (FocusedNode() is not { } node || !(node.StoreGame || GameInfoDisplay.IsGame(node)))
            return false;
        PlayClick();
        DetailRequested?.Invoke(node);
        return true;
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (_browserLayer.IsVisible)
            return;                                  // the browser page has the keyboard

        if (e.Key == Key.F3 && e.KeyModifiers == KeyModifiers.None && RequestDetail())
        {
            e.Handled = true;
            return;
        }

        if (e.Key is Key.Apps or Key.F2 && e.KeyModifiers == KeyModifiers.None && RequestNodeOptions())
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
            // Back first leaves the cards / round buttons, then goes up a folder, then closes.
            if (_zone != Zone.Nav) { _zone = Zone.Nav; Moved(false); }
            else if (_vm?.CanGoBack == true) { PlayClick(); _vm.GoBack(); }
            else AnimatedClose();
            e.Handled = true;
            return;
        }

        switch (action)
        {
            case MenuNavAction.SwitchTab:
                CycleTile(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);        // Tab: the next tile (Shift+Tab the previous), as the hint says
                e.Handled = true;
                break;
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
        if (propertyName == nameof(RadialMenuViewModel.VersionTick))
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

    private void OnHistoryChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (!IsVisible || _vm is null)
            return;
        var (zone, top) = (_zone, _topIndex);
        BuildTopBar();
        _zone = zone;
        _topIndex = Math.Clamp(top, 0, Math.Max(0, _topItems.Count - 1));
        Layout(animate: false);
    });

    private void VmChanged(object? sender, PropertyChangedEventArgs e) => OnViewModelChanged(e.PropertyName);

    private async void AnimatedClose(Action? afterClose = null)
    {
        if (_isClosing)
            return;
        _isClosing = true;

        if (Motion)
        {
            for (var i = 7; i >= 0; i--)
            {
                _layers.Opacity = i / 8.0;
                await Task.Delay((int)(Ps5Tokens.Close.TotalMilliseconds / 8));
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
        NotificationHistory.Changed -= OnHistoryChanged;
        RunningAppDetector.Changed -= OnRunningChanged;
        _runningTimer?.Stop();
        if (_vm is not null)
            _vm.PropertyChanged -= VmChanged;
        foreach (var bmp in _iconCache.Values)
            bmp?.Dispose();
        _iconCache.Clear();
        base.OnClosed(e);
    }
}
