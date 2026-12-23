using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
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
/// The five console-style menus: PlayStation 5, 4 and 3 (XMB), Xbox One and Xbox 360 (blades). One window, five layouts.
/// Colours and sizes come from Settings → Themes → Console styles (the console's own palette until the user changes it), and the
/// palette is applied as theme resources of this window, so the hints bar, clock and every control follow it.
/// </summary>
public sealed class ConsoleMenuWindow : Window
{
    private readonly RadialMenuViewModel? _vm;
    private readonly ISoundFeedbackService? _soundFeedback;
    private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.Ordinal);

    private readonly Border _root = new();
    private readonly Canvas _stage = new() { ClipToBounds = true, Background = Brushes.Transparent };
    private readonly TextBlock _title = new() { FontWeight = FontWeight.Light };
    private readonly StackPanel _breadcrumb = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly Button _backButton;
    private readonly Border _clockBadge = new() { IsVisible = false };
    private readonly TextBlock _clockText = new() { FontWeight = FontWeight.SemiBold };
    private DispatcherTimer? _clockTimer;
    private readonly List<Button> _headerButtons = new();

    private readonly List<MenuNode> _nodes = new();
    private readonly List<Control> _tiles = new();
    private readonly List<Control> _decor = new();
    private ConsoleStyleSettings _p = new();
    private int _index;
    private int _listIndex;
    private bool _isClosing;
    private bool _animate;
    private int _lastDepth = -1;

    // The "function area" of PS4 / the top bar of PS5 / Xbox One: Up from the content row moves focus here.
    private sealed record TopItem(string Icon, string Label, Action Click);
    private readonly List<TopItem> _topItems = new();
    private readonly List<Border> _topControls = new();
    private bool _topFocus;
    private int _topIndex;
    private bool HasTopMenu => Style is MenuStyleMode.PlayStation5 or MenuStyleMode.PlayStation4 or MenuStyleMode.XboxOne;

    public MenuStyleMode Style { get; }

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;

    public ConsoleMenuWindow(RadialMenuViewModel viewModel, MenuStyleMode style, ISoundFeedbackService? soundFeedback = null)
    {
        _vm = viewModel;
        Style = style;
        _soundFeedback = soundFeedback;

        Title = $"RadialLauncher — {ConsoleStyles.DisplayName(style)}";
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
        var settings = HeaderButton("builtin:settings", () => { PlayClick(); AnimatedClose(() => SettingsRequested?.Invoke()); });
        var close = HeaderButton("builtin:close", () => { PlayClick(); AnimatedClose(); });
        _headerButtons = new List<Button> { manage, settings, close };

        _clockBadge.Padding = new Thickness(14, 6);
        _clockBadge.CornerRadius = new CornerRadius(14);
        _clockBadge.Child = _clockText;

        var titleBlock = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { _title, _breadcrumb } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { _clockBadge, manage, settings, close } };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12, Margin = new Thickness(0, 0, 0, 8) };
        Grid.SetColumn(titleBlock, 1);
        Grid.SetColumn(buttons, 2);
        header.Children.Add(_backButton);
        header.Children.Add(titleBlock);
        header.Children.Add(buttons);

        var hints = new InputHintsBar { Margin = new Thickness(0, 8, 0, 0) };
        var layout = new DockPanel { Margin = new Thickness(44, 32) };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(hints, Dock.Bottom);
        layout.Children.Add(header);
        layout.Children.Add(hints);
        layout.Children.Add(_stage);

        _root.Child = layout;
        Content = _root;

        AddHandler(KeyDownEvent, OnWindowKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _stage.SizeChanged += (_, _) => Layout(animate: false);
        PointerWheelChanged += (_, e) =>
        {
            if (Math.Abs(e.Delta.Y) > 0.01 || Math.Abs(e.Delta.X) > 0.01)
            {
                Move(e.Delta.Y + e.Delta.X < 0 ? 1 : -1, horizontal: true);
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
        _clockTimer = MenuClockHelper.AttachClock(_clockText, _clockBadge, _vm.Settings.ShowDateAndTime, _vm.Settings.ClockScalePercent, 18.0);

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

        var opacity = Math.Clamp(_vm.Settings.OpacityPercent / 100.0, 0.3, 1.0);
        Color WithAlpha(Color c) => Color.FromArgb((byte)Math.Round(c.A * opacity), c.R, c.G, c.B);
        _root.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(WithAlpha(top), 0), new GradientStop(WithAlpha(bottom), 1) }
        };

        Color Alpha(Color c, double a) => Color.FromArgb((byte)Math.Round(255 * a), c.R, c.G, c.B);
        void Set(string key, Color c)
        {
            _root.Resources[key + "Brush"] = new SolidColorBrush(c);
            _root.Resources[key + "Color"] = c;
        }

        Set("ThemeAccent", accent);
        Set("ThemeText", text);
        Set("ThemeCard", card);
        Set("ThemeSurface", Alpha(top, 0.92));
        Set("ThemeMutedText", Alpha(text, 0.7));
        Set("ThemeBorder", Alpha(text, 0.35));
        _root.Resources["ThemeCardBrush"] = new SolidColorBrush(card);

        Foreground = new SolidColorBrush(text);
        _title.Foreground = new SolidColorBrush(text);
        _clockText.Foreground = new SolidColorBrush(text);
        _clockBadge.Background = new SolidColorBrush(Alpha(card.A == 255 ? card : text, card.A == 255 ? 1 : 0.18));
        _title.FontSize = Style == MenuStyleMode.PlayStation5 ? 34 : 28;
    }

    private IBrush Accent => new SolidColorBrush(Parse(_p.Accent, Colors.White));
    private IBrush TextBrush => new SolidColorBrush(Parse(_p.Text, Colors.White));
    private IBrush CardBrush => new SolidColorBrush(Parse(_p.Card, Colors.Gray));
    private double Radius => Math.Clamp(_p.CornerRadiusPx, 0, 40);
    private int Tile => Math.Clamp(_p.TileSizePx, 72, 280);

    // ── building ─────────────────────────────────────────────────────────────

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

    private bool BarStyle => Style is MenuStyleMode.PlayStation3 or MenuStyleMode.Xbox360;

    private void Rebuild()
    {
        if (_vm is null)
            return;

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
        _decor.Clear();
        _topControls.Clear();
        _topItems.Clear();
        _topFocus = false;
        _topIndex = 0;
        _caption = null;
        _captionSub = null;
        _pill = null;
        _listPanel = null;
        _listRows.Clear();
        _nodes.Clear();

        foreach (var b in _headerButtons)
            b.IsVisible = !HasTopMenu; // consoles with a top menu show these as the top menu instead
        if (HasTopMenu)
            BuildTopMenu();
        _nodes.AddRange(_vm.CurrentItems.Where(n => n.IsEnabled).Take(200));
        _index = 0;
        _listIndex = 0;
        _animate = false;

        if (Style == MenuStyleMode.PlayStation3)
            AddXmbWaves();

        for (var i = 0; i < _nodes.Count; i++)
        {
            var tile = BarStyle ? BuildBarEntry(_nodes[i], i) : BuildTile(_nodes[i], i);
            var captured = i;
            tile.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
                    return;
                if (captured == _index)
                    ActivateCurrent();
                else
                {
                    _index = captured;
                    _listIndex = 0;
                    PlayHover();
                    Layout(animate: true);
                }
            };
            tile.IsVisible = false; // shown by Layout once the stage has a size, so nothing flashes at the top-left corner
            _stage.Children.Add(tile);
            _tiles.Add(tile);
        }

        Layout(animate: false);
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
        _stage.RenderTransform = TransformOperations.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"translate({direction * 70}px,0px)"));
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

    private Control IconFor(MenuNode node, double size)
    {
        var bmp = GetCachedBitmap(node.IconPath);
        if (bmp is not null)
            return new Image { Source = bmp, Width = size, Height = size, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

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

    private Color TileColor(MenuNode node)
    {
        if (!string.IsNullOrWhiteSpace(node.CustomColorHex) && Color.TryParse(node.CustomColorHex.Trim(), out var custom))
            return custom;
        return Parse(_p.Card, Colors.Gray);
    }

    /// <summary>Tile for PS5 / PS4 / Xbox One.</summary>
    private Border BuildTile(MenuNode node, int index, double size = 0)
    {
        var t = size > 0 ? size : Tile;
        var labelInside = Style == MenuStyleMode.XboxOne;

        var content = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        content.Children.Add(IconFor(node, t * 0.55));
        if (labelInside)
        {
            var label = new TextBlock
            {
                Text = node.Name,
                FontSize = Math.Clamp(t / 10.0, 12, 22),
                FontWeight = FontWeight.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = TextBrush,
                Margin = new Thickness(4, 0, 4, 2)
            };
            Grid.SetRow(label, 1);
            content.Children.Add(label);
        }

        return new Border
        {
            Width = t,
            Height = t,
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

    private void BuildTopMenu()
    {
        if (_vm is null)
            return;

        if (_vm.CanGoBack)
            _topItems.Add(new TopItem("ui:chevron_left", "Back", () => { PlayClick(); _vm.GoBack(); }));
        _topItems.Add(new TopItem("builtin:apps", "Manage", () => { PlayClick(); AnimatedClose(() => ManageRequested?.Invoke()); }));
        _topItems.Add(new TopItem("builtin:settings", "Settings", () => { PlayClick(); AnimatedClose(() => SettingsRequested?.Invoke()); }));
        _topItems.Add(new TopItem("builtin:power", "Close", () => { PlayClick(); AnimatedClose(); }));

        for (var i = 0; i < _topItems.Count; i++)
        {
            var item = _topItems[i];
            var size = Style == MenuStyleMode.XboxOne ? 46 : 52;
            var circle = new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(Style == MenuStyleMode.XboxOne ? 0 : size / 2.0),
                Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                BorderBrush = Accent,
                BorderThickness = new Thickness(0),
                RenderTransformOrigin = RelativePoint.Center,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new PathIcon { Data = BuiltInIcons.GetGeometry(item.Icon), Width = size * 0.42, Height = size * 0.42, Foreground = TextBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            ToolTip.SetTip(circle, item.Label);
            var captured = i;
            circle.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(circle).Properties.IsLeftButtonPressed)
                    _topItems[captured].Click();
            };
            circle.IsVisible = false;
            _topControls.Add(circle);
            _stage.Children.Add(circle);
        }
    }

    private readonly List<TextBlock> _topLabels = new();

    private void LayoutTopMenu()
    {
        if (!HasTopMenu || _topControls.Count == 0)
            return;

        foreach (var l in _topLabels)
            _stage.Children.Remove(l);
        _topLabels.Clear();

        var w = _stage.Bounds.Width;
        var size = _topControls[0].Width;
        var gap = 22.0;
        var total = (_topControls.Count * size) + ((_topControls.Count - 1) * gap);
        var x = Style == MenuStyleMode.PlayStation5 ? (w - total) / 2.0 : Math.Max(24, w * 0.06);

        for (var i = 0; i < _topControls.Count; i++)
        {
            var c = _topControls[i];
            var focused = _topFocus && i == _topIndex;
            c.BorderThickness = new Thickness(focused ? 3 : 0);
            c.Background = focused ? new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)) : new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
            c.ZIndex = focused ? 5 : 0;
            Place(c, x, 6, focused ? 1.22 : 1.0, _topFocus ? (focused ? 1.0 : 0.8) : 0.75);

            if (focused)
            {
                var label = new TextBlock { Text = _topItems[i].Label, FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = TextBrush, IsHitTestVisible = false };
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(label, x + (size / 2) - (label.DesiredSize.Width / 2));
                Canvas.SetTop(label, 6 + size + 8);
                _stage.Children.Add(label);
                _topLabels.Add(label);
            }

            x += size + gap;
        }
    }

    /// <summary>
    /// Vertical middle of the content area (the header on top and the hints at the bottom roughly cancel out, so this is the middle of
    /// the screen). Falls back to the window height if the stage has not been sized yet.
    /// </summary>
    private double CenterY()
    {
        var h = _stage.Bounds.Height;
        if (h < 300)
            h = Math.Max(300, ClientSize.Height - 180);
        return h / 2.0;
    }

    /// <summary>Entry of the horizontal bar of PS3 (icon) / Xbox 360 (blade name).</summary>
    private Border BuildBarEntry(MenuNode node, int index)
    {
        if (Style == MenuStyleMode.PlayStation3)
        {
            var size = Tile;
            return new Border
            {
                Width = size,
                Height = size,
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

        return new Border
        {
            Padding = new Thickness(18, 8),
            CornerRadius = new CornerRadius(Radius),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            IsEnabled = _vm?.IsNodeAvailable(node) ?? true,
            Child = new TextBlock { Text = node.Name, FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = TextBrush }
        };
    }

    private void AddXmbWaves()
    {
        // Soft translucent bands, the XMB's trademark background.
        for (var i = 0; i < 3; i++)
        {
            var wave = new Avalonia.Controls.Shapes.Path
            {
                Fill = new SolidColorBrush(Color.FromArgb((byte)(22 + (i * 10)), 255, 255, 255)),
                IsHitTestVisible = false
            };
            _decor.Add(wave);
            _stage.Children.Add(wave);
        }
    }

    private void LayoutWaves()
    {
        var w = _stage.Bounds.Width;
        var h = _stage.Bounds.Height;
        for (var i = 0; i < _decor.Count; i++)
        {
            if (_decor[i] is not Avalonia.Controls.Shapes.Path path)
                continue;

            var baseY = h * (0.74 + (i * 0.07));
            var amp = 22 + (i * 10);
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(0, baseY), true);
                for (double x = 0; x < w; x += 40)
                    ctx.LineTo(new Point(x, baseY + (Math.Sin((x / w * Math.PI * 2) + i) * amp)));
                ctx.LineTo(new Point(w, baseY + (Math.Sin((Math.PI * 2) + i) * amp)));
                ctx.LineTo(new Point(w, h));
                ctx.LineTo(new Point(0, h));
                ctx.EndFigure(true);
            }
            path.Data = g;
            path.Stretch = Stretch.None;
            Canvas.SetLeft(path, 0);
            Canvas.SetTop(path, 0);
        }
    }

    // ── layout ───────────────────────────────────────────────────────────────

    private void Layout(bool animate)
    {
        if (_vm is null || _stage.Bounds.Width < 10)
            return;

        _animate = animate;
        switch (Style)
        {
            case MenuStyleMode.PlayStation5:
            case MenuStyleMode.PlayStation4:
                LayoutRow();
                break;
            case MenuStyleMode.XboxOne:
                LayoutGrid();
                break;
            case MenuStyleMode.PlayStation3:
                LayoutXmb();
                break;
            default:
                LayoutBlades();
                break;
        }
    }

    private static readonly TimeSpan MoveTime = TimeSpan.FromMilliseconds(240);

    private static Transitions MakeTransitions() => new()
    {
        new DoubleTransition { Property = Canvas.LeftProperty, Duration = MoveTime, Easing = new CubicEaseOut() },
        new DoubleTransition { Property = Canvas.TopProperty, Duration = MoveTime, Easing = new CubicEaseOut() },
        new DoubleTransition { Property = OpacityProperty, Duration = MoveTime, Easing = new CubicEaseOut() },
        new TransformOperationsTransition { Property = RenderTransformProperty, Duration = MoveTime, Easing = new CubicEaseOut() }
    };

    private static TransformOperations Scale(double s) =>
        TransformOperations.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"scale({s:0.####})"));

    /// <summary>
    /// Moves a control to its place. Controls glide there (position, size and opacity ease over ~240 ms) when they were already on
    /// screen and the layout is animated; a control that was hidden, or the very first layout, jumps there instead so nothing
    /// flies in from an old position.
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
    private static void Appear(Control c, double finalOpacity = 1.0, double fromY = 14)
    {
        c.Transitions = null;
        c.Opacity = 0;
        c.RenderTransform = TransformOperations.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"translate(0px,{fromY}px)"));
        Dispatcher.UIThread.Post(() =>
        {
            c.Transitions = new Transitions
            {
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = new CubicEaseOut() },
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = new CubicEaseOut() }
            };
            c.Opacity = finalOpacity;
            c.RenderTransform = TransformOperations.Parse("translate(0px,0px)");
        }, DispatcherPriority.Render);
    }

    private void Select(Border tile, bool selected, double thickness)
    {
        tile.BorderThickness = new Thickness(selected ? thickness : 0);
        tile.BoxShadow = selected && Style == MenuStyleMode.PlayStation5
            ? new BoxShadows(new BoxShadow { Blur = 28, Color = Parse(_p.Accent, Colors.White), OffsetX = 0, OffsetY = 0 })
            : default;
    }

    private void LayoutRow()
    {
        var w = _stage.Bounds.Width;
        var ps5 = Style == MenuStyleMode.PlayStation5;
        var t = Tile;
        var gap = ps5 ? 30 : 22;
        var selScale = ps5 ? 1.22 : 1.12;
        var startX = Math.Max(40, w * (ps5 ? 0.09 : 0.08));
        var cy = CenterY() - (ps5 ? 30 : 20);
        var y = cy - (t / 2.0);

        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = (Border)_tiles[i];
            var offset = i - _index;
            // The focused tile sits at the left; the others follow, with a little extra room for the enlarged one.
            var x = startX + (offset * (t + gap)) + (offset > 0 ? t * (selScale - 1) + 10 : 0);
            if (x < -t * 1.2 || x > w + t)
            {
                tile.IsVisible = false;
                continue;
            }

            var selected = offset == 0 && !_topFocus;
            Select(tile, selected, ps5 ? 3 : 4);
            tile.ZIndex = offset == 0 ? 10 : 0;
            Place(tile, x, y, offset == 0 ? selScale : 1.0, _topFocus ? 0.5 : (offset < 0 ? 0.3 : 1.0));
        }

        LayoutTopMenu();
        UpdateCaption(startX, y + t + (t * (selScale - 1) / 2) + 26, withPill: ps5);
    }

    private TextBlock? _caption;
    private TextBlock? _captionSub;
    private Border? _pill;

    private void UpdateCaption(double x, double y, bool withPill = false)
    {
        if (_nodes.Count == 0)
            return;

        _caption ??= new TextBlock { FontSize = 34, FontWeight = FontWeight.SemiBold, IsHitTestVisible = false };
        _captionSub ??= new TextBlock { FontSize = 16, Opacity = 0.75, IsHitTestVisible = false };
        foreach (var c in new Control[] { _caption, _captionSub })
            if (!_stage.Children.Contains(c))
                _stage.Children.Add(c);

        var node = _nodes[Math.Clamp(_index, 0, _nodes.Count - 1)];
        var changed = _caption.Text != node.Name;
        _caption.Text = node.Name;
        _caption.Foreground = TextBrush;
        _captionSub.Foreground = TextBrush;
        _captionSub.Text = node.Type == MenuNodeType.Category ? $"{node.Children.Count} item(s)" : "Ready to launch";
        Canvas.SetLeft(_caption, x);
        Canvas.SetTop(_caption, y);
        Canvas.SetLeft(_captionSub, x);
        Canvas.SetTop(_captionSub, y + 46);
        if (changed && _animate)
        {
            Appear(_caption, 1.0, 10);
            Appear(_captionSub, 0.75, 10);
        }

        if (!withPill)
            return;

        // PS5: the "Play" / "Open" button under the focused tile.
        if (_pill is null)
        {
            _pill = new Border { Padding = new Thickness(34, 10), CornerRadius = new CornerRadius(22), IsHitTestVisible = false };
            _pill.Child = new TextBlock { FontSize = 17, FontWeight = FontWeight.SemiBold };
        }

        if (!_stage.Children.Contains(_pill))
            _stage.Children.Add(_pill);
        _pill.Background = _topFocus ? new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)) : Accent;
        if (_pill.Child is TextBlock pt)
        {
            pt.Text = node.Type == MenuNodeType.Category ? "Open" : "Play";
            pt.Foreground = Brushes.White;
        }
        Canvas.SetLeft(_pill, x);
        Canvas.SetTop(_pill, y + 82);
    }

    private readonly List<Rect> _tileRects = new();

    private void LayoutGrid()
    {
        var w = _stage.Bounds.Width;
        var u = Tile;
        var gap = 8;
        var hero = (2 * u) + gap;
        var cy = CenterY();
        var top = cy - (hero / 2.0);
        var left = Math.Max(28, w * 0.05);

        // First entry is the big "featured" tile; the rest fill two rows to its right (and keep flowing right).
        _tileRects.Clear();
        for (var i = 0; i < _tiles.Count; i++)
        {
            if (i == 0)
            {
                _tileRects.Add(new Rect(left, top, hero, hero));
                continue;
            }

            var n = i - 1;
            var col = n / 2;
            var row = n % 2;
            _tileRects.Add(new Rect(left + hero + gap + (col * (u + gap)), top + (row * (u + gap)), u, u));
        }

        var scroll = 0.0;
        if (_index > 0 && _index < _tileRects.Count)
        {
            var sel = _tileRects[_index];
            scroll = Math.Max(0, sel.Right + 70 - w);
        }

        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = (Border)_tiles[i];
            var r = _tileRects[i];
            tile.Width = r.Width;
            tile.Height = r.Height;
            var x = r.X - scroll;
            if (x + r.Width < 0 || x > w)
            {
                tile.IsVisible = false;
                continue;
            }

            var selected = i == _index && !_topFocus;
            Select(tile, selected, 4);
            tile.ZIndex = selected ? 10 : 0;
            Place(tile, x, r.Y, selected ? 1.04 : 1.0, _topFocus ? 0.55 : 1.0);
        }

        LayoutTopMenu();
    }

    private List<MenuNode> ChildrenOfCurrent()
    {
        if (_nodes.Count == 0)
            return new List<MenuNode>();
        var node = _nodes[Math.Clamp(_index, 0, _nodes.Count - 1)];
        return node.Type == MenuNodeType.Category
            ? node.Children.Where(c => c.IsEnabled).Take(40).ToList()
            : new List<MenuNode> { node };
    }

    private readonly List<Control> _listRows = new();

    private void RebuildList(double x, double y, double width, double rowHeight, bool blades)
    {
        foreach (var row in _listRows)
            _stage.Children.Remove(row);
        _listRows.Clear();

        var items = ChildrenOfCurrent();
        _listIndex = Math.Clamp(_listIndex, 0, Math.Max(0, items.Count - 1));
        var visibleRows = Math.Max(1, (int)((_stage.Bounds.Height - y - 10) / rowHeight));
        var first = Math.Max(0, _listIndex - visibleRows + 2);

        for (var i = first; i < items.Count && i < first + visibleRows; i++)
        {
            var item = items[i];
            var selected = i == _listIndex;
            var isSelfApp = _nodes.Count > 0 && ReferenceEquals(item, _nodes[Math.Clamp(_index, 0, _nodes.Count - 1)]);
            var label = new TextBlock
            {
                Text = isSelfApp ? $"Start {item.Name}" : item.Name,
                FontSize = selected ? 26 : 20,
                FontWeight = selected ? FontWeight.SemiBold : FontWeight.Normal,
                Foreground = blades && selected ? Brushes.White : TextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            var rowGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 14 };
            var icon = IconFor(item, rowHeight * 0.7);
            rowGrid.Children.Add(icon);
            Grid.SetColumn(label, 1);
            rowGrid.Children.Add(label);

            var row = new Border
            {
                Width = width,
                Height = rowHeight,
                Padding = new Thickness(14, 4),
                CornerRadius = new CornerRadius(blades ? Radius : 8),
                Background = blades && selected ? Accent : Brushes.Transparent,
                Opacity = selected ? 1.0 : 0.75,
                Cursor = new Cursor(StandardCursorType.Hand),
                IsEnabled = _vm?.IsNodeAvailable(item) ?? true,
                Child = rowGrid
            };
            var captured = i;
            row.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
                    return;
                if (captured == _listIndex)
                    ActivateCurrent();
                else
                {
                    _listIndex = captured;
                    PlayHover();
                    Layout(animate: false);
                }
            };
            Canvas.SetLeft(row, x);
            Canvas.SetTop(row, y + ((i - first) * rowHeight));
            _stage.Children.Add(row);
            _listRows.Add(row);
            Appear(row, selected ? 1.0 : 0.75, 10);
        }
    }

    private void LayoutXmb()
    {
        LayoutWaves();
        var w = _stage.Bounds.Width;
        var h = _stage.Bounds.Height;
        var t = Tile;
        var spacing = t + 34;
        var anchorX = Math.Max(60, w * 0.16);
        var barY = Math.Max(10, h * 0.1);

        for (var i = 0; i < _tiles.Count; i++)
        {
            var tile = _tiles[i];
            var offset = i - _index;
            var x = anchorX + (offset * spacing) + (offset > 0 ? 30 : 0) - (offset < 0 ? 10 : 0);
            if (x < -t || x > w)
            {
                tile.IsVisible = false;
                continue;
            }

            var selected = offset == 0;
            tile.ZIndex = selected ? 10 : 0;
            Place(tile, x, barY, selected ? 1.25 : 0.9, selected ? 1.0 : 0.55);
        }

        // The focused icon's vertical list hangs below it.
        RebuildList(anchorX + (t / 2.0) - 30, barY + t + 90, Math.Min(w - anchorX - 40, 560), 58, blades: false);
    }

    private void LayoutBlades()
    {
        var w = _stage.Bounds.Width;
        var h = _stage.Bounds.Height;
        var x = 24.0;
        var barY = 6.0;

        // Tabs: the current blade is highlighted, the others fade out.
        var selX = 0.0;
        var widths = new List<double>();
        for (var i = 0; i < _tiles.Count; i++)
        {
            _tiles[i].Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            widths.Add(_tiles[i].DesiredSize.Width + 6);
        }

        var firstVisible = 0;
        var used = 0.0;
        for (var i = _index; i >= 0; i--)
        {
            used += widths[i];
            if (used > w * 0.7)
            {
                firstVisible = i + 1;
                break;
            }
        }

        for (var i = 0; i < _tiles.Count; i++)
        {
            var tab = (Border)_tiles[i];
            if (i < firstVisible || x > w)
            {
                tab.IsVisible = false;
                if (i >= firstVisible) x += widths[i];
                continue;
            }

            var selected = i == _index;
            tab.Background = selected ? Accent : Brushes.Transparent;
            if (tab.Child is TextBlock tb)
                tb.Foreground = selected ? Brushes.White : TextBrush;
            if (selected)
                selX = x;
            Place(tab, x, barY, 1.0, selected ? 1.0 : 0.7);
            x += widths[i];
        }

        // The blade's panel with its list.
        var panelTop = barY + 64;
        var panelWidth = Math.Min(w - 48, 720);
        if (_listPanel is null)
        {
            _listPanel = new Border { IsHitTestVisible = false };
            _stage.Children.Insert(0, _listPanel);
        }
        else if (!_stage.Children.Contains(_listPanel))
        {
            _stage.Children.Insert(0, _listPanel);
        }

        _listPanel.Background = CardBrush;
        _listPanel.CornerRadius = new CornerRadius(Radius + 6);
        _listPanel.Width = panelWidth;
        var rowCount = Math.Max(1, ChildrenOfCurrent().Count);
        _listPanel.Height = Math.Clamp((rowCount * 58) + 24, 120, Math.Max(120, h - panelTop - 10));
        Canvas.SetLeft(_listPanel, 24);
        Canvas.SetTop(_listPanel, panelTop);
        RebuildList(36, panelTop + 12, panelWidth - 24, 58, blades: true);
    }

    private Border? _listPanel;

    // ── navigation ───────────────────────────────────────────────────────────

    private void Move(int delta, bool horizontal)
    {
        if (_nodes.Count == 0 && !_topFocus)
            return;

        // Top menu (PS5 / PS4 / Xbox One): Up enters it, Down leaves it, Left / Right walk along it.
        if (HasTopMenu)
        {
            if (_topFocus)
            {
                if (!horizontal)
                {
                    if (delta > 0)
                    {
                        _topFocus = false;
                        PlayHover();
                        Layout(animate: false);
                    }
                    return;
                }

                var next = Math.Clamp(_topIndex + delta, 0, _topItems.Count - 1);
                if (next != _topIndex)
                {
                    _topIndex = next;
                    PlayHover();
                    Layout(animate: false);
                }
                return;
            }

            if (!horizontal && delta < 0 && Style != MenuStyleMode.XboxOne && _topItems.Count > 0)
            {
                _topFocus = true;
                _topIndex = Math.Clamp(_topIndex, 0, _topItems.Count - 1);
                PlayHover();
                Layout(animate: false);
                return;
            }
        }

        if (BarStyle && !horizontal)
        {
            var count = ChildrenOfCurrent().Count;
            if (count == 0)
                return;
            var next = Math.Clamp(_listIndex + delta, 0, count - 1);
            if (next == _listIndex)
                return;
            _listIndex = next;
            PlayHover();
            Layout(animate: false);
            return;
        }

        if (Style == MenuStyleMode.XboxOne)
        {
            // Mosaic: go to the nearest tile in the pressed direction (or up into the top menu).
            var target = NearestTile(horizontal ? delta : 0, horizontal ? 0 : delta);
            if (target < 0)
            {
                if (!horizontal && delta < 0 && _topItems.Count > 0)
                {
                    _topFocus = true;
                    PlayHover();
                    Layout(animate: false);
                }
                return;
            }

            _index = target;
            PlayHover();
            Layout(animate: true);
            return;
        }

        // PS5 / PS4: the content is one row, so Up (handled above) and Down do not move along it.
        if (!horizontal && Style is MenuStyleMode.PlayStation5 or MenuStyleMode.PlayStation4)
            return;

        var move = Math.Clamp(_index + delta, 0, _nodes.Count - 1);
        if (move == _index)
            return;
        _index = move;
        _listIndex = 0;
        PlayHover();
        Layout(animate: true);
    }

    private int NearestTile(int dx, int dy)
    {
        if (_index < 0 || _index >= _tileRects.Count)
            return -1;

        var from = _tileRects[_index];
        var fc = new Point(from.X + (from.Width / 2), from.Y + (from.Height / 2));
        var best = -1;
        var bestScore = double.MaxValue;
        for (var i = 0; i < _tileRects.Count; i++)
        {
            if (i == _index)
                continue;

            var r = _tileRects[i];
            var c = new Point(r.X + (r.Width / 2), r.Y + (r.Height / 2));
            var vx = c.X - fc.X;
            var vy = c.Y - fc.Y;
            var along = (dx * vx) + (dy * vy);
            if (along <= 4)
                continue;

            var across = Math.Abs((dx == 0 ? vx : vy));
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

    private void ActivateCurrent()
    {
        if (_vm is null)
            return;

        if (_topFocus && _topIndex >= 0 && _topIndex < _topItems.Count)
        {
            _topItems[_topIndex].Click();
            return;
        }

        if (_nodes.Count == 0)
            return;

        MenuNode node;
        if (BarStyle)
        {
            var items = ChildrenOfCurrent();
            if (items.Count == 0)
                return;
            node = items[Math.Clamp(_listIndex, 0, items.Count - 1)];
        }
        else
        {
            node = _nodes[Math.Clamp(_index, 0, _nodes.Count - 1)];
        }

        if (!_vm.IsNodeAvailable(node))
            return;

        PlayClick();
        if (node.Type == MenuNodeType.Category)
            _vm.OpenCategory(node);
        else
            AnimatedClose(() => AppLaunchRequested?.Invoke(node));
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var action = MenuNavigationKeyHelper.ResolveAction(e.Key, e.KeyModifiers, _vm?.Settings);
        if (action == MenuNavAction.Close || e.Key == Key.Escape)
        {
            e.Handled = true;
            AnimatedClose();
            return;
        }

        if (action == MenuNavAction.Back)
        {
            if (_vm?.CanGoBack == true) { PlayClick(); _vm.GoBack(); }
            else AnimatedClose();
            e.Handled = true;
            return;
        }

        switch (action)
        {
            case MenuNavAction.Right: Move(1, horizontal: true); e.Handled = true; break;
            case MenuNavAction.Left: Move(-1, horizontal: true); e.Handled = true; break;
            case MenuNavAction.Down: Move(1, horizontal: false); e.Handled = true; break;
            case MenuNavAction.Up: Move(-1, horizontal: false); e.Handled = true; break;
            case MenuNavAction.Confirm: ActivateCurrent(); e.Handled = true; break;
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
                _root.Opacity = i / 8.0;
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
        if (_vm is not null)
            _vm.PropertyChanged -= VmChanged;
        foreach (var bmp in _iconCache.Values)
            bmp?.Dispose();
        _iconCache.Clear();
        base.OnClosed(e);
    }
}
