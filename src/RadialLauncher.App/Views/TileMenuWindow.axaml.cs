using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Resources;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

public partial class TileMenuWindow : Window
{
    private static readonly Color[] MetroPalette =
    [
        Color.Parse("#0078D7"), // Metro Blue
        Color.Parse("#008272"), // Metro Teal
        Color.Parse("#68217A"), // Metro Purple
        Color.Parse("#D83B01"), // Metro Orange
        Color.Parse("#107C10"), // Metro Green
        Color.Parse("#B4009E"), // Metro Magenta
        Color.Parse("#004E8C"), // Deep Blue
        Color.Parse("#4A5568")  // Slate
    ];

    private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.Ordinal);
    private Avalonia.Threading.DispatcherTimer? _clockTimer;
    private readonly List<Button> _tileButtons = new();
    private readonly List<MenuNode> _tileNodes = new();
    private readonly ICapabilityService? _capabilities;
    private readonly ISoundFeedbackService? _soundFeedback;
    private RadialMenuViewModel? _vm;
    private int _selectedTileIndex = -1;

    private bool _isClosing;

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;

    public TileMenuWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
    }

    public TileMenuWindow(
        RadialMenuViewModel viewModel,
        ICapabilityService? capabilities = null,
        ISoundFeedbackService? soundFeedback = null) : this()
    {
        _vm = viewModel;
        _capabilities = capabilities;
        _soundFeedback = soundFeedback;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        RebuildTiles();
    }

    public void PrepareAndShow()
    {
        _isClosing = false;
        SearchBox.Text = string.Empty;
        _vm?.ResetToRoot();
        if (_vm is not null)
        {
            PositionFullScreen(_vm.Settings);
            UiScale.Apply(this, _vm.Settings);
            ConfigureTransparencyAndBlur(_vm.Settings);
            _clockTimer?.Stop();
            _clockTimer = MenuClockHelper.AttachClock(ClockBadgeText, ClockBadge, _vm.Settings.ShowDateAndTime, _vm.Settings.ClockScalePercent, 18.0);
        }
        RebuildTiles();
        UpdateTimerBadge();
        Show();
        WindowFocusHelper.BringToFront(this, this);
        _ = AnimateOpenAsync();
    }

    private void PositionFullScreen(AppSettings settings)
    {
        Screen? targetScreen = null;
        if (settings.ScreenMode == ScreenPreference.SpecificScreen &&
            !string.IsNullOrWhiteSpace(settings.PreferredScreenName))
        {
            targetScreen = Screens.All.FirstOrDefault(s =>
                string.Equals(s.DisplayName, settings.PreferredScreenName, StringComparison.OrdinalIgnoreCase));
        }
        targetScreen ??= Screens.Primary;
        if (targetScreen is null)
            return;

        var scale = WindowFocusHelper.UnitsPerDip(targetScreen.Scaling);
        var bounds = targetScreen.Bounds;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(bounds.X, bounds.Y);
        Width = bounds.Width / scale;
        Height = Math.Max(400, (bounds.Height / scale) - 1);
    }

    private async Task AnimateOpenAsync()
    {
        var targetOpacity = _vm is not null
            ? Math.Clamp(_vm.Settings.OpacityPercent / 100.0, 0.30, 1.0)
            : 1.0;

        if (_vm?.Settings.ReduceAnimation == true)
        {
            SurfaceBorder.Opacity = targetOpacity;
            SurfaceBorder.RenderTransform = new ScaleTransform(1, 1);
            return;
        }

        const int steps = 10;
        for (var i = 1; i <= steps; i++)
        {
            if (_isClosing) return;
            var t = i / (double)steps;
            var eased = 1.0 - Math.Pow(1.0 - t, 3);
            SurfaceBorder.Opacity = targetOpacity * eased;
            var s = 0.94 + (0.06 * eased);
            SurfaceBorder.RenderTransform = new ScaleTransform(s, s);
            await Task.Delay(16);
        }
    }

    private async Task AnimatePageTransitionAsync()
    {
        if (_vm?.Settings.ReduceAnimation == true)
        {
            TilesPanel.Opacity = 1.0;
            TilesPanel.RenderTransform = new TranslateTransform(0, 0);
            return;
        }

        const int steps = 9;
        for (var i = 1; i <= steps; i++)
        {
            if (_isClosing) return;
            var t = i / (double)steps;
            var eased = 1.0 - Math.Pow(1.0 - t, 3);
            TilesPanel.Opacity = 0.15 + (0.85 * eased);
            TilesPanel.RenderTransform = new TranslateTransform(26.0 * (1.0 - eased), 0);
            await Task.Delay(14);
        }
    }

    private async void AnimatedClose(Action? afterClose = null)
    {
        if (_isClosing)
            return;
        _isClosing = true;

        var startOpacity = _vm is not null
            ? Math.Clamp(_vm.Settings.OpacityPercent / 100.0, 0.30, 1.0)
            : 1.0;

        if (_vm?.Settings.ReduceAnimation != true)
        {
            const int steps = 8;
            for (var i = steps - 1; i >= 0; i--)
            {
                var t = i / (double)steps;
                SurfaceBorder.Opacity = startOpacity * t;
                var s = 0.96 + (0.04 * t);
                SurfaceBorder.RenderTransform = new ScaleTransform(s, s);
                await Task.Delay(14);
            }
        }

        Close();
        afterClose?.Invoke();
    }

    private void ConfigureTransparencyAndBlur(AppSettings settings) =>
        WindowFocusHelper.ConfigureWindowBlur(this, SurfaceBorder, settings, _capabilities, fullScreenBlurBackdrop: true);

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RadialMenuViewModel.CenterSubtitle) or nameof(RadialMenuViewModel.IsTimerRunning))
        {
            UpdateTimerBadge();
            return;
        }

        if (e.PropertyName == nameof(RadialMenuViewModel.VersionTick))
        {
            RebuildTiles();
            _ = AnimatePageTransitionAsync();
        }
    }

    private void UpdateTimerBadge()
    {
        if (_vm is null)
            return;

        TimerBadge.IsVisible = _vm.IsTimerRunning;
        if (_vm.IsTimerRunning)
            TimerBadgeText.Text = _vm.CenterSubtitle;
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e) => RebuildTiles();

    private void RebuildTiles()
    {
        if (_vm is null)
            return;

        BackButton.IsEnabled = _vm.CanGoBack;
        BreadcrumbPanel.Children.Clear();
        for (var i = 0; i < _vm.OpenRingCategories.Count; i++)
        {
            var cat = _vm.OpenRingCategories[i];
            if (i > 0)
            {
                BreadcrumbPanel.Children.Add(new TextBlock
                {
                    Text = "/",
                    VerticalAlignment = VerticalAlignment.Center,
                    Opacity = 0.55
                });
            }

            var btn = new Button
            {
                Content = i == 0 ? AppStrings.HomeTitle : (string.IsNullOrWhiteSpace(cat.Name) ? AppStrings.HomeTitle : cat.Name),
                Padding = new Thickness(8, 3),
                CornerRadius = new CornerRadius(4),
                FontSize = 12,
                FontWeight = i == _vm.OpenRingCategories.Count - 1 ? FontWeight.SemiBold : FontWeight.Normal
            };
            btn.Click += (_, _) =>
            {
                PlayClickSound();
                _vm.NavigateToBreadcrumb(cat);
            };
            BreadcrumbPanel.Children.Add(btn);
        }

        TilesPanel.Children.Clear();
        _tileButtons.Clear();
        _tileNodes.Clear();
        _selectedTileIndex = -1;

        var query = SearchBox.Text?.Trim() ?? string.Empty;
        var items = string.IsNullOrEmpty(query)
            ? _vm.CurrentItems
            : _vm.CurrentItems.Where(n => n.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        for (var i = 0; i < items.Count; i++)
        {
            var node = items[i];
            var available = _vm.IsNodeAvailable(node);
            var (tileWidth, tileHeight) = ResolveTileDimensions(node, _vm.Settings.EnableCustomLayoutSizing);
            var tileBg = ResolveMetroColor(node, i);

            var bmp = GetCachedBitmap(node.IconPath);
            Control iconControl;
            if (bmp is not null)
            {
                iconControl = new Image
                {
                    Source = bmp,
                    Width = 42,
                    Height = 42,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }
            else
            {
                var iconKey = node.Type == MenuNodeType.Category
                    ? (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "builtin:folder")
                    : (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "ui:app");

                iconControl = new PathIcon
                {
                    Data = BuiltInIcons.GetGeometry(iconKey),
                    Width = 36,
                    Height = 36,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
            }

            var footerText = string.IsNullOrWhiteSpace(node.ShortcutKey)
                ? node.Name
                : $"[{node.ShortcutKey}] {node.Name}";

            var badgeText = node.Type == MenuNodeType.Category
                ? $"{node.Children.Count} items"
                : (node.AppDetails?.LaunchType == LaunchType.KeyboardShortcut ? "KEY" : string.Empty);

            var footerGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto"),
                ColumnSpacing = 6,
                Children =
                {
                    new TextBlock
                    {
                        Text = footerText,
                        Foreground = Brushes.White,
                        FontWeight = FontWeight.SemiBold,
                        FontSize = 13,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        VerticalAlignment = VerticalAlignment.Bottom
                    },
                    new TextBlock
                    {
                        Text = badgeText,
                        Foreground = Brushes.White,
                        Opacity = 0.78,
                        FontSize = 11,
                        VerticalAlignment = VerticalAlignment.Bottom
                    }
                }
            };
            Grid.SetColumn(footerGrid.Children[1], 1);

            var tileGrid = new Grid
            {
                RowDefinitions = new RowDefinitions("*,Auto"),
                Children = { iconControl, footerGrid }
            };
            Grid.SetRow(footerGrid, 1);

            var tileSurface = new Border
            {
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(14),
                Background = new SolidColorBrush(tileBg),
                Child = tileGrid
            };

            var button = new Button
            {
                Width = tileWidth,
                Height = tileHeight,
                Margin = new Thickness(5),
                Background = Brushes.Transparent,
                IsEnabled = available,
                Opacity = available ? 1.0 : 0.45,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Content = tileSurface
            };
            button.Classes.Add("metro-tile");

            var tileIdx = _tileButtons.Count;
            button.PointerEntered += (_, _) =>
            {
                if (available && _selectedTileIndex != tileIdx)
                {
                    _selectedTileIndex = tileIdx;
                    for (var j = 0; j < _tileButtons.Count; j++)
                        _tileButtons[j].Classes.Set("selected", j == _selectedTileIndex);
                    PlayHoverSound();
                }
            };
            button.Click += (_, _) => ActivateTile(node, available);

            _tileButtons.Add(button);
            _tileNodes.Add(node);
            TilesPanel.Children.Add(button);
        }

        if (_tileButtons.Count > 0)
            UpdateTileSelection(0, playSound: false);
    }

    private static (double Width, double Height) ResolveTileDimensions(MenuNode node, bool customSizing)
    {
        if (!customSizing)
            return node.Type == MenuNodeType.Category ? (248, 136) : (136, 136);

        return node.TileSize switch
        {
            TileSize.Small => (112, 112),
            TileSize.Square => (148, 148),
            TileSize.Wide => (264, 136),
            _ => node.Type == MenuNodeType.Category ? (248, 136) : (136, 136)
        };
    }

    private static Color ResolveMetroColor(MenuNode node, int index)
    {
        if (!string.IsNullOrWhiteSpace(node.CustomColorHex) &&
            Color.TryParse(node.CustomColorHex.Trim(), out var parsed))
        {
            return parsed;
        }

        return MetroPalette[index % MetroPalette.Length];
    }

    private Bitmap? GetCachedBitmap(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase))
            return null;

        if (_iconCache.TryGetValue(path, out var existing))
            return existing;

        Bitmap? loaded = null;
        try
        {
            if (File.Exists(path))
                loaded = new Bitmap(path);
        }
        catch
        {
            loaded = null;
        }

        _iconCache[path] = loaded;
        return loaded;
    }

    private void ActivateTile(MenuNode node, bool available)
    {
        if (!available || _vm is null)
            return;

        PlayClickSound();
        if (node.Type == MenuNodeType.Category)
        {
            SearchBox.Text = string.Empty;
            _vm.OpenCategory(node);
        }
        else
        {
            AnimatedClose(() => AppLaunchRequested?.Invoke(node));
        }
    }

    private void UpdateTileSelection(int index, bool playSound = true)
    {
        if (_tileButtons.Count == 0)
        {
            _selectedTileIndex = -1;
            return;
        }

        var next = Math.Clamp(index, 0, _tileButtons.Count - 1);
        var changed = next != _selectedTileIndex;
        _selectedTileIndex = next;
        for (var i = 0; i < _tileButtons.Count; i++)
            _tileButtons[i].Classes.Set("selected", i == _selectedTileIndex);
        _tileButtons[_selectedTileIndex].BringIntoView();
        if (playSound && changed)
            PlayHoverSound();
    }

    private void PlayHoverSound()
    {
        if (_vm?.Settings.EnableSoundFeedback == true)
            _soundFeedback?.PlayHover();
    }

    private void PlayClickSound()
    {
        if (_vm?.Settings.EnableSoundFeedback == true)
            _soundFeedback?.PlayClick();
    }

    private void OnBackClicked(object? sender, RoutedEventArgs e)
    {
        PlayClickSound();
        SearchBox.Text = string.Empty;
        _vm?.GoBack();
    }

    private void OnManageClicked(object? sender, RoutedEventArgs e)
    {
        PlayClickSound();
        AnimatedClose(() => ManageRequested?.Invoke());
    }

    private void OnSettingsClicked(object? sender, RoutedEventArgs e)
    {
        PlayClickSound();
        AnimatedClose(() => SettingsRequested?.Invoke());
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
        PlayClickSound();
        AnimatedClose();
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var navAction = MenuNavigationKeyHelper.ResolveAction(e.Key, e.KeyModifiers, _vm?.Settings);
        if (navAction == MenuNavAction.Close || e.Key == Key.Escape)
        {
            if (e.Key == Key.Escape && !string.IsNullOrEmpty(SearchBox.Text))
            {
                SearchBox.Text = string.Empty;
                e.Handled = true;
                return;
            }
            e.Handled = true;
            AnimatedClose();
            return;
        }
        if (navAction == MenuNavAction.Back && (!SearchBox.IsFocused || string.IsNullOrEmpty(SearchBox.Text)))
        {
            if (_vm?.CanGoBack == true)
            {
                PlayClickSound();
                _vm.GoBack();
            }
            else
                AnimatedClose();
            e.Handled = true;
            return;
        }

        if (_tileButtons.Count == 0)
            return;

        if (navAction == MenuNavAction.Confirm)
        {
            var idx = _selectedTileIndex >= 0 ? _selectedTileIndex : 0;
            var node = _tileNodes[idx];
            ActivateTile(node, _vm?.IsNodeAvailable(node) ?? true);
            e.Handled = true;
            return;
        }

        var cols = Math.Max(1, (int)Math.Floor(Math.Max(160, TilesPanel.Bounds.Width) / 160.0));
        var current = _selectedTileIndex >= 0 ? _selectedTileIndex : 0;
        var allowLeftRight = !SearchBox.IsFocused || string.IsNullOrEmpty(SearchBox.Text);

        switch (navAction)
        {
            case MenuNavAction.Down:
                UpdateTileSelection(Math.Min(_tileButtons.Count - 1, current + cols));
                e.Handled = true;
                break;
            case MenuNavAction.Up:
                UpdateTileSelection(Math.Max(0, current - cols));
                e.Handled = true;
                break;
            case MenuNavAction.Right when allowLeftRight:
                UpdateTileSelection((current + 1) % _tileButtons.Count);
                e.Handled = true;
                break;
            case MenuNavAction.Left when allowLeftRight:
                UpdateTileSelection((current - 1 + _tileButtons.Count) % _tileButtons.Count);
                e.Handled = true;
                break;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _clockTimer?.Stop();
        if (_vm is not null)
            _vm.PropertyChanged -= OnViewModelPropertyChanged;

        foreach (var bmp in _iconCache.Values)
            bmp?.Dispose();
        _iconCache.Clear();

        base.OnClosed(e);
    }
}
