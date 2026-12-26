using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Resources;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>
/// Carousel menu style: one row of large cards, the focused card enlarged in the middle.
/// Follows the shared settings (UI scale, per-screen scale, blur, opacity, background color, accent, fonts, language)
/// plus the Carousel options under Settings → Themes.
/// </summary>
public partial class CarouselMenuWindow : Window
{
    private static readonly Color[] Palette =
    [
        Color.Parse("#0078D7"), Color.Parse("#008272"), Color.Parse("#68217A"), Color.Parse("#D83B01"),
        Color.Parse("#107C10"), Color.Parse("#B4009E"), Color.Parse("#004E8C"), Color.Parse("#4A5568")
    ];

    private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, Color> _colors = new();
    private readonly List<Border> _cards = new();
    private readonly List<MenuNode> _nodes = new();
    private readonly ICapabilityService? _capabilities;
    private readonly ISoundFeedbackService? _soundFeedback;
    private Avalonia.Threading.DispatcherTimer? _clockTimer;
    private RadialMenuViewModel? _vm;
    private int _index;
    private bool _isClosing;

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;

    public CarouselMenuWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        Stage.SizeChanged += (_, _) => LayoutCards(animate: false);
        PointerWheelChanged += (_, e) =>
        {
            if (Math.Abs(e.Delta.Y) > 0.01 || Math.Abs(e.Delta.X) > 0.01)
            {
                Move(e.Delta.Y + e.Delta.X < 0 ? 1 : -1);
                e.Handled = true;
            }
        };
    }

    public CarouselMenuWindow(
        RadialMenuViewModel viewModel,
        ICapabilityService? capabilities = null,
        ISoundFeedbackService? soundFeedback = null) : this()
    {
        _vm = viewModel;
        _capabilities = capabilities;
        _soundFeedback = soundFeedback;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
    }

    public void PrepareAndShow()
    {
        _isClosing = false;
        _colors.Clear();
        if (_vm?.Settings.RememberLastFolder != true)
            _vm?.ResetToRoot();

        if (_vm is not null)
        {
            WindowFocusHelper.PositionFullScreen(this, _vm.Settings);
            UiScale.Apply(this, _vm.Settings);
            WindowFocusHelper.ConfigureWindowBlur(this, SurfaceBorder, _vm.Settings, _capabilities, fullScreenBlurBackdrop: true);
            _clockTimer?.Stop();
            ProfileBadgeText.Text = $"Profile: {_vm.ActiveProfileName}";
            _clockTimer = MenuClockHelper.AttachClock(ClockBadgeText, ClockBadge, _vm.Settings.ShowDateAndTime, _vm.Settings.ClockScalePercent, 18.0, format: _vm.Settings.ClockFormat);
        }

        Rebuild();
        UpdateTimerBadge();
        if (_vm is not null)
            WindowFocusHelper.ApplyHideShell(this, _vm.Settings);
        Show();
        WindowFocusHelper.BringToFront(this, this);
        _ = AnimateOpenAsync();
    }

    private async Task AnimateOpenAsync()
    {
        var target = _vm is not null ? Math.Clamp(_vm.Settings.OpacityPercent / 100.0, 0.30, 1.0) : 1.0;
        if (_vm?.Settings.ReduceAnimation == true)
        {
            SurfaceBorder.Opacity = target;
            return;
        }

        for (var i = 1; i <= 10; i++)
        {
            if (_isClosing) return;
            var eased = 1.0 - Math.Pow(1.0 - (i / 10.0), 3);
            SurfaceBorder.Opacity = target * eased;
            SurfaceBorder.RenderTransform = new ScaleTransform(0.96 + (0.04 * eased), 0.96 + (0.04 * eased));
            await Task.Delay(16);
        }
    }

    private async void AnimatedClose(Action? afterClose = null)
    {
        if (_isClosing)
            return;
        _isClosing = true;

        if (_vm?.Settings.ReduceAnimation != true)
        {
            var start = SurfaceBorder.Opacity;
            for (var i = 7; i >= 0; i--)
            {
                SurfaceBorder.Opacity = start * (i / 8.0);
                await Task.Delay(14);
            }
        }

        Close();
        afterClose?.Invoke();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RadialMenuViewModel.CenterSubtitle) or nameof(RadialMenuViewModel.IsTimerRunning))
            UpdateTimerBadge();
        else if (e.PropertyName == nameof(RadialMenuViewModel.VersionTick))
            Rebuild();
    }

    private void UpdateTimerBadge()
    {
        if (_vm is null) return;
        TimerBadge.IsVisible = _vm.IsTimerRunning;
        if (_vm.IsTimerRunning)
            TimerBadgeText.Text = _vm.CenterSubtitle;
    }

    // ── building ────────────────────────────────────────────────────────

    private void Rebuild()
    {
        if (_vm is null) return;
        var s = _vm.Settings;

        BackButton.IsEnabled = _vm.CanGoBack;
        BackButton.IsVisible = _vm.CanGoBack;            // no Back button on the Home screen
        var buttons = s.ClassicShowHeaderButtons; // header buttons follow the shared header-button preference
        ManageBtn.IsVisible = SettingsBtn.IsVisible = buttons;

        var current = _vm.OpenRingCategories.Count > 0 ? _vm.OpenRingCategories[^1] : null;
        TitleText.Text = _vm.OpenRingCategories.Count <= 1 || current is null || string.IsNullOrWhiteSpace(current.Name)
            ? AppStrings.HomeTitle
            : current.Name;

        BreadcrumbPanel.Children.Clear();
        for (var i = 0; i < _vm.OpenRingCategories.Count; i++)
        {
            var cat = _vm.OpenRingCategories[i];
            if (i > 0)
                BreadcrumbPanel.Children.Add(new TextBlock { Text = "/", Opacity = 0.55, VerticalAlignment = VerticalAlignment.Center });
            var btn = new Button
            {
                Content = i == 0 ? AppStrings.HomeTitle : cat.Name,
                Padding = new Thickness(8, 3),
                CornerRadius = new CornerRadius(4),
                FontSize = 12,
                FontWeight = i == _vm.OpenRingCategories.Count - 1 ? FontWeight.SemiBold : FontWeight.Normal
            };
            btn.Click += (_, _) => { PlayClick(); _vm.NavigateToBreadcrumb(cat); };
            BreadcrumbPanel.Children.Add(btn);
        }

        Stage.Children.Clear();
        _cards.Clear();
        _nodes.Clear();
        _index = 0;

        var w = Math.Clamp(s.CarouselCardWidthPx, 120, 360);
        var h = Math.Clamp(s.CarouselCardHeightPx, 120, 420);
        var animMs = s.ReduceAnimation ? 0 : Math.Clamp(s.CarouselAnimationMs, 0, 600);

        var nodes = _vm.CurrentItems.Where(n => n.IsEnabled).Take(200).ToList();
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var card = BuildCard(node, i, w, h, s);
            var cardIndex = i;
            card.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) return;
                if (cardIndex == _index) Activate(node);
                else { _index = cardIndex; LayoutCards(animate: true); PlayHover(); }
            };

            // Cards stay hidden until LayoutCards has put them in place: before the first layout pass they would
            // otherwise sit (and animate from) the top-left corner of the stage.
            card.IsVisible = false;
            _cardAnimMs = animMs;
            card.Transitions = MakeCardTransitions(animMs);

            Stage.Children.Add(card);
            _cards.Add(card);
            _nodes.Add(node);
        }

        LayoutCards(animate: false);
    }

    private int _cardAnimMs;

    private static Transitions? MakeCardTransitions(int animMs)
    {
        if (animMs <= 0)
            return null;

        var dur = TimeSpan.FromMilliseconds(animMs);
        return new Transitions
        {
            new DoubleTransition { Property = Canvas.LeftProperty, Duration = dur },
            new DoubleTransition { Property = Canvas.TopProperty, Duration = dur },
            new DoubleTransition { Property = OpacityProperty, Duration = dur },
            new TransformOperationsTransition { Property = RenderTransformProperty, Duration = dur }
        };
    }

    private Border BuildCard(MenuNode node, int index, int w, int h, AppSettings s)
    {
        Control icon;
        var iconSize = Math.Min(w, h) * 0.38;
        var coverFill = RadialLauncher.App.Services.CoverArt.CreateFill(node, w);
        var bmp = GetCachedBitmap(node.IconPath);
        if (bmp is not null)
        {
            icon = new Image { Source = bmp, Width = iconSize, Height = iconSize, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
        else
        {
            var key = node.Type == MenuNodeType.Category
                ? (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "builtin:folder")
                : (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "ui:app");
            icon = new PathIcon
            {
                Data = BuiltInIcons.GetGeometry(key),
                Width = iconSize * 0.85,
                Height = iconSize * 0.85,
                Foreground = s.CarouselUseTileColors ? Brushes.White : null,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        var content = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        content.Children.Add(icon);

        if (s.CarouselShowLabels)
        {
            var label = new StackPanel { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Center };
            label.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(node.ShortcutKey) ? node.Name : $"[{node.ShortcutKey}] {node.Name}",
                FontWeight = FontWeight.SemiBold,
                FontSize = 15,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = s.CarouselUseTileColors ? Brushes.White : null
            });
            if (node.Type == MenuNodeType.Category && s.CarouselShowItemCount)
                label.Children.Add(new TextBlock
                {
                    Text = $"{node.Children.Count}",
                    FontSize = 12,
                    Opacity = 0.75,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Foreground = s.CarouselUseTileColors ? Brushes.White : null
                });
            Grid.SetRow(label, 1);
            content.Children.Add(label);
        }

        IBrush background = s.CarouselUseTileColors
            ? new SolidColorBrush(ColorFor(node, index, s))
            : (Application.Current?.FindResource("ThemeCardBrush") as IBrush ?? Brushes.Gray);

        var available = _vm?.IsNodeAvailable(node) ?? true;
        var card = new Border
        {
            Width = w,
            Height = h,
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(Math.Clamp(s.CarouselCardCornerRadiusPx, 0, 40)),
            Background = background,
            BorderThickness = new Thickness(0),
            BorderBrush = Application.Current?.FindResource("ThemeAccentBrush") as IBrush ?? Brushes.Orange,
            RenderTransformOrigin = RelativePoint.Center,
            Cursor = new Cursor(StandardCursorType.Hand),
            IsEnabled = available,
            Child = content
        };
        if (coverFill is not null)
        {
            // Cover art is the whole card's picture; the icon steps aside and the name stays on top.
            icon.IsVisible = false;
            card.Padding = new Thickness(0);
            card.ClipToBounds = true;
            content.Margin = new Thickness(14);
            card.Child = null;                  // a control can only have one parent
            var badge = new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(17),
                Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(10),
                Child = bmp is not null
                    ? new Image { Source = bmp, Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    : new PathIcon { Data = BuiltInIcons.GetGeometry(node.Type == MenuNodeType.Category ? (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "builtin:folder") : (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "ui:app")), Width = 20, Height = 20, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            card.Child = new Grid { Children = { coverFill, content, badge } };
        }

        return card;
    }

    private Color ColorFor(MenuNode node, int index, AppSettings s)
    {
        var brightness = Math.Clamp(s.TileBrightnessPercent / 100.0, 0.5, 1.3);
        Color c;
        if (!string.IsNullOrWhiteSpace(node.CustomColorHex) && Color.TryParse(node.CustomColorHex.Trim(), out var custom))
            c = custom;
        else if (s.TileRandomColors)
        {
            if (!_colors.TryGetValue(node.Id, out c))
                _colors[node.Id] = c = Palette[Random.Shared.Next(Palette.Length)];
        }
        else
            c = Palette[index % Palette.Length];

        byte Scale(byte v) => (byte)Math.Clamp(Math.Round(v * brightness), 0, 255);
        return Color.FromArgb(c.A, Scale(c.R), Scale(c.G), Scale(c.B));
    }

    // ── layout ──────────────────────────────────────────────────────────

    private void LayoutCards(bool animate)
    {
        if (_vm is null || Stage.Bounds.Width < 10)
            return;

        var s = _vm.Settings;
        var w = Math.Clamp(s.CarouselCardWidthPx, 120, 360);
        var h = Math.Clamp(s.CarouselCardHeightPx, 120, 420);
        var spacing = Math.Clamp(s.CarouselSpacingPx, -40, 80);
        var centerScale = Math.Clamp(s.CarouselCenterScalePercent, 100, 200) / 100.0;
        var sideOpacity = Math.Clamp(s.CarouselSideOpacityPercent, 20, 100) / 100.0;
        var half = Math.Clamp(s.CarouselVisibleCards, 3, 9) / 2;
        var cx = Stage.Bounds.Width / 2.0;
        var cy = Stage.Bounds.Height * Math.Clamp(s.CarouselVerticalPositionPercent, 20, 80) / 100.0;

        // A non-animated layout (first show, resize) must jump straight to the final positions instead of gliding there
        // from wherever the cards were, so switch the transitions off for this pass.
        if (!animate)
        {
            foreach (var c in _cards)
                c.Transitions = null;
        }

        for (var i = 0; i < _cards.Count; i++)
        {
            var card = _cards[i];
            var d = i - _index;
            var abs = Math.Abs(d);
            var visible = abs <= half;
            card.IsVisible = visible;
            card.ZIndex = 100 - abs;
            if (!visible)
                continue;

            var scale = d == 0 ? centerScale : Math.Max(0.55, 1.0 - (0.08 * abs));
            var x = cx + (d * (w + spacing)) + (Math.Sign(d) * w * (centerScale - 1.0) / 2.0);
            card.SetValue(Canvas.LeftProperty, x - (w / 2.0));
            card.SetValue(Canvas.TopProperty, cy - (h / 2.0));
            card.Opacity = d == 0 ? 1.0 : Math.Max(0.15, sideOpacity * (1.0 - (0.12 * (abs - 1))));
            card.RenderTransform = TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"scale({scale:0.####})"));
            card.BorderThickness = new Thickness(d == 0 ? Math.Clamp(s.CarouselFocusBorderPx, 0, 8) : 0);
        }

        PositionText.Text = _cards.Count == 0 || !s.CarouselShowPosition ? string.Empty : $"{_index + 1} / {_cards.Count}";

        if (!animate)
        {
            var ms = _cardAnimMs;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                foreach (var c in _cards)
                    c.Transitions = MakeCardTransitions(ms);
            }, Avalonia.Threading.DispatcherPriority.Render);
        }
    }

    private void Move(int delta)
    {
        if (_cards.Count == 0)
            return;
        var next = _vm?.Settings.CarouselWrapAround == false
            ? Math.Clamp(_index + delta, 0, _cards.Count - 1)
            : ((_index + delta) % _cards.Count + _cards.Count) % _cards.Count;
        if (next == _index)
            return;
        _index = next;
        PlayHover();
        LayoutCards(animate: true);
    }

    // ── actions ─────────────────────────────────────────────────────────

    private void Activate(MenuNode node)
    {
        if (_vm is null || !_vm.IsNodeAvailable(node))
            return;

        PlayClick();
        if (node.Type == MenuNodeType.Category)
            _vm.OpenCategory(node);
        else if (node.KeepsMenuOpen())
            AppLaunchRequested?.Invoke(node);
        else
            AnimatedClose(() => AppLaunchRequested?.Invoke(node));
    }

    private void PlayHover()
    {
        if (_vm?.Settings.EnableSoundFeedback == true) _soundFeedback?.PlayHover();
    }

    private void PlayClick()
    {
        if (_vm?.Settings.EnableSoundFeedback == true) _soundFeedback?.PlayClick();
    }

    private void OnBackClicked(object? sender, RoutedEventArgs e) { PlayClick(); _vm?.GoBack(); }
    private void OnManageClicked(object? sender, RoutedEventArgs e) { PlayClick(); AnimatedClose(() => ManageRequested?.Invoke()); }
    private void OnSettingsClicked(object? sender, RoutedEventArgs e) { PlayClick(); AnimatedClose(() => SettingsRequested?.Invoke()); }
    private void OnCloseClicked(object? sender, RoutedEventArgs e) { PlayClick(); AnimatedClose(); }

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

        if (_cards.Count == 0)
            return;

        switch (action)
        {
            case MenuNavAction.Right or MenuNavAction.Down:
                Move(1);
                e.Handled = true;
                break;
            case MenuNavAction.Left or MenuNavAction.Up:
                Move(-1);
                e.Handled = true;
                break;
            case MenuNavAction.Confirm:
                Activate(_nodes[_index]);
                e.Handled = true;
                break;
        }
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
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelPropertyChanged;
        foreach (var bmp in _iconCache.Values) bmp?.Dispose();
        _iconCache.Clear();
        base.OnClosed(e);
    }
}
