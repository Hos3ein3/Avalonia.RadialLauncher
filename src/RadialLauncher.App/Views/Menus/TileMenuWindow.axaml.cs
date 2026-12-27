using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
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
    // A scope is a group of tiles that arrow keys move within: the main grid, or a folder expanded below a row.
    private sealed class TileScope
    {
        public required Panel Panel { get; init; }
        public List<Button> Buttons { get; } = new();
        public List<MenuNode> Nodes { get; } = new();
        public int Selected { get; set; } = -1;
        public Button? Anchor { get; init; }
        public Border? Block { get; init; }
        public MenuNode? Folder { get; init; }
    }

    private TileScope? _main;
    private TileScope Main => _main ??= new TileScope { Panel = TilesPanel };
    private List<Button> _tileButtons => Main.Buttons;
    private List<MenuNode> _tileNodes => Main.Nodes;
    private readonly List<TileScope> _stack = new();   // expanded folders; _stack[0] hangs off the main grid
    private int _activeDepth;                          // 0 = main grid, n = _stack[n-1]
    private TileScope Active => _activeDepth <= 0 || _activeDepth > _stack.Count ? Main : _stack[_activeDepth - 1];
    private int DepthOf(TileScope scope) => ReferenceEquals(scope, Main) ? 0 : _stack.IndexOf(scope) + 1;
    private readonly ICapabilityService? _capabilities;
    private readonly ISoundFeedbackService? _soundFeedback;
    private RadialMenuViewModel? _vm;
    private int _selectedTileIndex { get => Main.Selected; set => Main.Selected = value; }

    private bool _isClosing;

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;

    public TileMenuWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        TilesScrollViewer.SizeChanged += (_, e) => UpdateWrapWidths(e.NewSize.Width);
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
        _randomColors.Clear(); // new random tile colors every time the menu opens
        _isClosing = false;
        SearchBox.Text = string.Empty;
        if (_vm?.Settings.RememberLastFolder != true)
            _vm?.ResetToRoot();
        if (_vm is not null)
        {
            PositionFullScreen(_vm.Settings);
            ScreenScale.ResolveInto(this, _vm.Settings);
            SurfaceBorder.RenderTransform = new ScaleTransform(1, 1);
            ConfigureTransparencyAndBlur(_vm.Settings);
            _clockTimer?.Stop();
            ProfileBadgeText.Text = $"Profile: {_vm.ActiveProfileName}";
            _clockTimer = MenuClockHelper.AttachClock(ClockBadgeText, ClockBadge, _vm.Settings.ShowDateAndTime, _vm.Settings.ClockScalePercent, 18.0, format: _vm.Settings.ClockFormat);
        }
        RebuildTiles();
        UpdateTimerBadge();
        if (_vm is not null)
            WindowFocusHelper.ApplyHideShell(this, _vm.Settings);
        Show();
        WindowFocusHelper.BringToFront(this, this);
        _ = AnimateOpenAsync();
    }

    private void PositionFullScreen(AppSettings settings)
    {
        var targetScreen = ScreenScale.ResolveTargetScreen(Screens, settings);
        if (targetScreen is null)
            return;

        var scale = WindowFocusHelper.UnitsPerDip(targetScreen.Scaling);
        var bounds = targetScreen.Bounds;
        var w = Math.Max(480, bounds.Width / scale);
        var h = Math.Max(400, (bounds.Height / scale) - 1);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(bounds.X, bounds.Y);
        MaxWidth = w;
        MaxHeight = h;
        Width = w;
        Height = h;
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
        BackButton.IsVisible = _vm.CanGoBack;            // no Back button on the Home screen
        SearchBox.IsVisible = _vm.Settings.TileShowSearchBox;
        TileTitleText.IsVisible = _vm.Settings.TileShowTitle;
        var tm = Math.Clamp(_vm.Settings.TileContentMarginPx, 0, 120);
        ContentRoot.Margin = new Thickness(tm, Math.Round(tm * 0.82));
        var viewportW = TilesScrollViewer.Bounds.Width > 0 ? TilesScrollViewer.Bounds.Width : (Width - (tm * 2));
        UpdateWrapWidths(viewportW);
        TileTitleText.FontSize = Math.Clamp(_vm.Settings.TileHeaderFontSize, 16, 48);
        HdrManageBtn.IsVisible = HdrSettingsBtn.IsVisible = _vm.Settings.TileShowHeaderButtons;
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
        _stack.Clear();
        _activeDepth = 0;

        var query = SearchBox.Text?.Trim() ?? string.Empty;
        var items = string.IsNullOrEmpty(query)
            ? _vm.CurrentItems
            : _vm.CurrentItems.Where(n => n.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        for (var i = 0; i < items.Count; i++)
        {
            var node = items[i];
            var available = _vm.IsNodeAvailable(node);
            var button = CreateTileButton(node, i, available);

            HookTile(Main, button, node, available);
            button.Click += (_, _) => ActivateTile(node, available);
            TilesPanel.Children.Add(button);
        }

        if (_tileButtons.Count > 0)
            UpdateTileSelection(0, playSound: false);
    }

    /// <summary>Registers a tile in a scope and makes hover select it.</summary>
    private void HookTile(TileScope scope, Button button, MenuNode node, bool available)
    {
        var idx = scope.Buttons.Count;
        button.PointerEntered += (_, _) =>
        {
            if (available && scope.Selected != idx)
            {
                var depth = DepthOf(scope);
                if (depth >= 0)
                    _activeDepth = depth;
                SelectIn(scope, idx, playSound: true);
            }
        };
        scope.Buttons.Add(button);
        scope.Nodes.Add(node);
    }

    /// <summary>
    /// Expands <paramref name="folder"/> as a full-width block directly below the row holding <paramref name="anchor"/>.
    /// Clicking the same folder again collapses it; opening another folder at the same level replaces it.
    /// The new block becomes the active keyboard scope.
    /// </summary>
    private void ToggleInlineFolder(TileScope parent, Button anchor, MenuNode folder)
    {
        if (_vm is null)
            return;

        var panel = parent.Panel;
        var anchorIndex = panel.Children.IndexOf(anchor);
        var parentDepth = DepthOf(parent);
        if (anchorIndex < 0 || parentDepth < 0)
            return;

        // Last tile that shares the anchor's row (children are laid out in order).
        var rowY = anchor.Bounds.Y;
        var insertAt = anchorIndex;
        for (var i = anchorIndex + 1; i < panel.Children.Count; i++)
        {
            if (panel.Children[i] is not Button b || Math.Abs(b.Bounds.Y - rowY) > 2)
                break;
            insertAt = i;
        }
        insertAt++;

        var sameOpen = _stack.Count > parentDepth && _stack[parentDepth].Folder?.Id == folder.Id;
        if (_stack.Count > parentDepth)
        {
            var old = _stack[parentDepth];
            if (old.Block is not null)
            {
                var oldIdx = panel.Children.IndexOf(old.Block);
                if (oldIdx >= 0)
                {
                    panel.Children.RemoveAt(oldIdx);
                    if (oldIdx < insertAt)
                        insertAt--;
                }
            }
            _stack.RemoveRange(parentDepth, _stack.Count - parentDepth);
        }

        foreach (var b in panel.Children.OfType<Button>())
            b.Classes.Set("expanded", false);

        _activeDepth = parentDepth;
        if (sameOpen)
        {
            SelectIn(parent, parent.Buttons.IndexOf(anchor), playSound: false);
            return;
        }

        anchor.Classes.Set("expanded", true);

        var viewportWidth = TilesScrollViewer.Bounds.Width > 0 ? TilesScrollViewer.Bounds.Width : (Width - 88);
        var inner = new WrapPanel { Orientation = Orientation.Horizontal, MaxWidth = Math.Max(220, viewportWidth - 40) };
        var accent = Application.Current?.FindResource("ThemeAccentBrush") as IBrush ?? Brushes.Orange;
        var block = new Border
        {
            Width = Math.Max(240, viewportWidth - 16),
            Margin = new Thickness(5, 0, 5, 8),
            Padding = new Thickness(10, 8),
            BorderThickness = new Thickness(0, 2, 0, 0),
            BorderBrush = accent,
            RenderTransformOrigin = new RelativePoint(0.5, 0.0, RelativeUnit.Relative),
            Child = new StackPanel
            {
                Spacing = 4,
                Children =
                {
                    new TextBlock { Text = folder.Name, FontSize = 15, FontWeight = FontWeight.SemiBold, Margin = new Thickness(6, 0) },
                    inner
                }
            }
        };

        var scope = new TileScope { Panel = inner, Anchor = anchor, Block = block, Folder = folder };
        var children = folder.Children.Where(c => c.IsEnabled).ToList();
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            var available = _vm.IsNodeAvailable(child);
            var btn = CreateTileButton(child, i, available);
            var childIndex = scope.Buttons.Count;
            HookTile(scope, btn, child, available);
            btn.Click += (_, _) => ActivateScopeItem(scope, childIndex);
            inner.Children.Add(btn);
        }

        if (children.Count == 0)
            inner.Children.Add(new TextBlock { Text = "This folder is empty.", Opacity = 0.7, Margin = new Thickness(8) });

        panel.Children.Insert(Math.Min(insertAt, panel.Children.Count), block);
        _stack.Add(scope);
        _ = AnimateInlineFolderOpenAsync(block);
        ScrollFolderIntoView(block);

        if (scope.Buttons.Count > 0)
        {
            _activeDepth = _stack.Count;
            SelectIn(scope, 0, playSound: false);
        }
    }

    /// <summary>
    /// After a folder opens (possibly several levels deep), scroll the tile area so the folder and its first tiles are
    /// on screen instead of leaving them below the fold. Runs once layout is done and again when the open animation ends.
    /// </summary>
    private void ScrollFolderIntoView(Border block)
    {
        void Scroll()
        {
            if (_isClosing || block.GetVisualParent() is null || !block.IsVisible)
                return;

            TilesScrollViewer.UpdateLayout();
            if (TilesScrollViewer.Content is not Visual content)
                return;

            var origin = block.TranslatePoint(new Point(0, 0), content);
            if (origin is null)
                return;

            var viewportH = TilesScrollViewer.Viewport.Height;
            if (viewportH <= 0)
                return;

            var top = origin.Value.Y;
            var bottom = top + block.Bounds.Height;
            var offset = TilesScrollViewer.Offset.Y;
            double target;

            if (block.Bounds.Height >= viewportH - 24)
                target = top - 12;                         // taller than the view: start at the folder's title
            else if (bottom + 16 > offset + viewportH)
                target = bottom + 16 - viewportH;          // fits: scroll just enough to show all of it
            else if (top - 12 < offset)
                target = top - 12;
            else
                return;

            var max = Math.Max(0, TilesScrollViewer.Extent.Height - viewportH);
            TilesScrollViewer.Offset = new Vector(TilesScrollViewer.Offset.X, Math.Clamp(target, 0, max));
        }

        Avalonia.Threading.Dispatcher.UIThread.Post(Scroll, Avalonia.Threading.DispatcherPriority.Loaded);
        Avalonia.Threading.DispatcherTimer.RunOnce(Scroll, TimeSpan.FromMilliseconds(260));
    }

    private void UpdateWrapWidths(double viewportW)
    {
        if (viewportW <= 0)
            return;

        TilesPanel.MaxWidth = Math.Max(240, viewportW - 32);
        foreach (var scope in _stack)
        {
            if (scope.Block is not null)
                scope.Block.Width = Math.Max(240, viewportW - 16);
            scope.Panel.MaxWidth = Math.Max(220, viewportW - 40);
        }
    }

    private Task AnimateInlineFolderOpenAsync(Border block)
    {
        if (_vm?.Settings.ReduceAnimation == true)
        {
            block.Opacity = 1.0;
            block.RenderTransform = new TranslateTransform(0, 0);
            return Task.CompletedTask;
        }

        var translate = new TranslateTransform(0, -20);
        var scale = new ScaleTransform(0.96, 0.96);
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(translate);

        block.Opacity = 0.0;
        block.RenderTransform = group;

        var tcs = new TaskCompletionSource();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        const double durationMs = 220.0;
        var timer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) =>
        {
            if (_isClosing)
            {
                timer.Stop();
                tcs.TrySetResult();
                return;
            }

            var t = Math.Clamp(sw.Elapsed.TotalMilliseconds / durationMs, 0.0, 1.0);
            var eased = 1.0 - Math.Pow(1.0 - t, 3);
            block.Opacity = eased;
            translate.Y = -20.0 * (1.0 - eased);
            var s = 0.96 + (0.04 * eased);
            scale.ScaleX = s;
            scale.ScaleY = s;

            if (t >= 1.0)
            {
                timer.Stop();
                tcs.TrySetResult();
            }
        };
        timer.Start();
        return tcs.Task;
    }

    private void ActivateScopeItem(TileScope scope, int index)
    {
        if (_vm is null || index < 0 || index >= scope.Nodes.Count)
            return;

        var node = scope.Nodes[index];
        if (!_vm.IsNodeAvailable(node))
            return;

        PlayClickSound();
        if (node.Type == MenuNodeType.Category)
            ToggleInlineFolder(scope, scope.Buttons[index], node);
        else if (node.KeepsMenuOpen())
            AppLaunchRequested?.Invoke(node);
        else
            AnimatedClose(() => AppLaunchRequested?.Invoke(node));
    }

    /// <summary>Collapses the expanded folder that currently has keyboard focus (or the outermost one).</summary>
    private bool CollapseInlineFolder()
    {
        if (_stack.Count == 0)
            return false;

        var depth = _activeDepth > 0 ? _activeDepth : 1;
        var scope = _stack[depth - 1];
        var parent = depth == 1 ? Main : _stack[depth - 2];
        if (scope.Anchor is null || scope.Folder is null)
            return false;

        ToggleInlineFolder(parent, scope.Anchor, scope.Folder);
        return true;
    }

    /// <summary>Nearest enabled tile in the next row up (dir &lt; 0) or down (dir &gt; 0), by horizontal distance.</summary>
    private static int FindVertical(TileScope scope, int current, int dir)
    {
        var cur = scope.Buttons[current];
        var cx = cur.Bounds.Center.X;
        var y = cur.Bounds.Y;
        var best = -1;
        var bestRow = double.MaxValue;
        var bestDx = double.MaxValue;
        for (var i = 0; i < scope.Buttons.Count; i++)
        {
            var b = scope.Buttons[i];
            if (!b.IsEnabled)
                continue;
            var dy = b.Bounds.Y - y;
            if (dir > 0 ? dy <= 2 : dy >= -2)
                continue;
            var row = Math.Abs(dy);
            var dx = Math.Abs(b.Bounds.Center.X - cx);
            if (best < 0 || row < bestRow - 2 || (Math.Abs(row - bestRow) <= 2 && dx < bestDx))
            {
                best = i;
                bestRow = row;
                bestDx = dx;
            }
        }
        return best;
    }

    private Button CreateTileButton(MenuNode node, int i, bool available)
    {
        var (tileWidth, tileHeight) = ResolveTileDimensions(node, _vm.Settings.EnableCustomLayoutSizing, _vm.Settings.TileScalePercent / 100.0);
        var tileBg = ResolveMetroColor(node, i);

        var coverFill = RadialLauncher.App.Services.CoverArt.CreateFill(node, tileWidth);
        var bmp = GetCachedBitmap(node.IconPath);
        Control iconControl;
        if (bmp is not null)
        {
            iconControl = new Image
            {
                Source = bmp,
                Width = Math.Clamp(_vm?.Settings.TileIconSizePx ?? 40, 20, 80),
                Height = Math.Clamp(_vm?.Settings.TileIconSizePx ?? 40, 20, 80),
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
                Width = Math.Round(Math.Clamp(_vm?.Settings.TileIconSizePx ?? 40, 20, 80) * 0.86),
                Height = Math.Round(Math.Clamp(_vm?.Settings.TileIconSizePx ?? 40, 20, 80) * 0.86),
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        var footerText = string.IsNullOrWhiteSpace(node.ShortcutKey) || _vm?.Settings.TileShowShortcutKeys == false
            ? node.Name
            : $"[{node.ShortcutKey}] {node.Name}";

        var badgeText = node.Type == MenuNodeType.Category
            ? (_vm?.Settings.TileShowItemCount == false ? string.Empty : $"{node.Children.Count} items")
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
                    FontSize = Math.Clamp(_vm?.Settings.TileLabelFontSize ?? 13, 10, 20),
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
            CornerRadius = new CornerRadius(Math.Clamp(_vm?.Settings.TileCornerRadiusPx ?? 3, 0, 20)),
            Padding = new Thickness(14),
            Background = new SolidColorBrush(tileBg),
            Child = tileGrid
        };
        if (coverFill is not null)
        {
            // Cover art is the picture of the whole tile; the icon steps aside and the name stays on top of it.
            iconControl.IsVisible = false;
            tileSurface.Padding = new Thickness(0);
            tileSurface.ClipToBounds = true;
            tileGrid.Margin = new Thickness(14);
            tileSurface.Child = null;           // a control can only have one parent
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
            tileSurface.Child = new Grid { Children = { coverFill, tileGrid, badge } };
        }

        ProtonBadge.AddTo(tileSurface, node, _vm?.Settings);          // ProtonDB rating of Steam games
        if (RadialLauncher.App.Services.GameInfoDisplay.Both(node) is { } gameTip)
            ToolTip.SetTip(tileSurface, node.Name + "\n" + gameTip + (RadialLauncher.App.Services.GameInfoDisplay.Summary(node) is { } sum ? "\n\n" + sum : string.Empty));
        var button = new Button
        {
            Width = tileWidth,
            Height = tileHeight,
            Margin = new Thickness(Math.Clamp(_vm?.Settings.TileSpacingPx ?? 5, 0, 20)),
            Background = Brushes.Transparent,
            IsEnabled = available,
            Opacity = available ? 1.0 : 0.45,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = tileSurface
        };
        button.Classes.Add("metro-tile");
        return button;
    }

    private static (double Width, double Height) ResolveTileDimensions(MenuNode node, bool customSizing, double scale = 1.0)
    {
        var (w, h) = ResolveBaseTileDimensions(node, customSizing);
        scale = Math.Clamp(scale, 0.6, 1.6);
        return (Math.Round(w * scale), Math.Round(h * scale));
    }

    private static (double Width, double Height) ResolveBaseTileDimensions(MenuNode node, bool customSizing)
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

    private readonly Dictionary<Guid, Color> _randomColors = new();

    private Color ResolveMetroColor(MenuNode node, int index)
    {
        var c = ResolveMetroColorRaw(node, index);
        var k = Math.Clamp((_vm?.Settings.TileBrightnessPercent ?? 100) / 100.0, 0.5, 1.3);
        if (Math.Abs(k - 1.0) < 0.01)
            return c;
        byte Scale(byte v) => (byte)Math.Clamp(Math.Round(v * k), 0, 255);
        return Color.FromArgb(c.A, Scale(c.R), Scale(c.G), Scale(c.B));
    }

    private Color ResolveMetroColorRaw(MenuNode node, int index)
    {
        if (!string.IsNullOrWhiteSpace(node.CustomColorHex) &&
            Color.TryParse(node.CustomColorHex.Trim(), out var parsed))
        {
            return parsed;
        }

        if (_vm?.Settings.TileRandomColors == true)
        {
            if (!_randomColors.TryGetValue(node.Id, out var random))
            {
                random = MetroPalette[Random.Shared.Next(MetroPalette.Length)];
                _randomColors[node.Id] = random;
            }
            return random;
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
            if (!_vm.Settings.TileOpenFoldersInNewPage)
            {
                // Windows 8 style: expand the folder as a row of tiles below the clicked tile's row.
                var idx = _tileNodes.IndexOf(node);
                if (idx >= 0 && idx < _tileButtons.Count)
                    ToggleInlineFolder(Main, _tileButtons[idx], node);
                return;
            }

            SearchBox.Text = string.Empty;
            _vm.OpenCategory(node);
        }
        else if (node.KeepsMenuOpen())
        {
            AppLaunchRequested?.Invoke(node);
        }
        else
        {
            AnimatedClose(() => AppLaunchRequested?.Invoke(node));
        }
    }

    private void UpdateTileSelection(int index, bool playSound = true) => SelectIn(Active, index, playSound);

    private void SelectIn(TileScope scope, int index, bool playSound)
    {
        if (scope.Buttons.Count == 0 || index < 0)
        {
            scope.Selected = -1;
            return;
        }

        var next = Math.Clamp(index, 0, scope.Buttons.Count - 1);
        var changed = next != scope.Selected;
        scope.Selected = next;
        for (var i = 0; i < scope.Buttons.Count; i++)
            scope.Buttons[i].Classes.Set("selected", i == next);
        scope.Buttons[next].BringIntoView();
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
            if (CollapseInlineFolder())
            {
                PlayClickSound();
            }
            else if (_vm?.CanGoBack == true)
            {
                PlayClickSound();
                _vm.GoBack();
            }
            else
                AnimatedClose();
            e.Handled = true;
            return;
        }

        var scope = Active;
        if (scope.Buttons.Count == 0)
            return;

        var current = scope.Selected >= 0 ? scope.Selected : 0;

        if (navAction == MenuNavAction.Confirm)
        {
            if (ReferenceEquals(scope, Main))
            {
                var node = scope.Nodes[current];
                ActivateTile(node, _vm?.IsNodeAvailable(node) ?? true);
            }
            else
            {
                ActivateScopeItem(scope, current);
            }
            e.Handled = true;
            return;
        }

        var allowLeftRight = !SearchBox.IsFocused || string.IsNullOrEmpty(SearchBox.Text);

        switch (navAction)
        {
            case MenuNavAction.Down:
            {
                // From the row that holds the opened folder, Down enters the folder's tiles.
                var depth = DepthOf(scope);
                if (depth >= 0 && _stack.Count > depth && _stack[depth].Buttons.Count > 0 &&
                    _stack[depth].Anchor is { } childAnchor &&
                    Math.Abs(childAnchor.Bounds.Y - scope.Buttons[current].Bounds.Y) <= 2)
                {
                    _activeDepth = depth + 1;
                    SelectIn(_stack[depth], 0, playSound: true);
                }
                else
                {
                    var next = FindVertical(scope, current, +1);
                    if (next >= 0)
                        SelectIn(scope, next, playSound: true);
                }
                e.Handled = true;
                break;
            }
            case MenuNavAction.Up:
            {
                var next = FindVertical(scope, current, -1);
                if (next >= 0)
                {
                    SelectIn(scope, next, playSound: true);
                }
                else if (_activeDepth > 0 && scope.Anchor is not null)
                {
                    // Top row of an opened folder: Up returns to the folder tile it hangs from.
                    var parent = _activeDepth == 1 ? Main : _stack[_activeDepth - 2];
                    _activeDepth--;
                    SelectIn(parent, parent.Buttons.IndexOf(scope.Anchor), playSound: true);
                }
                e.Handled = true;
                break;
            }
            case MenuNavAction.Right when allowLeftRight:
                SelectIn(scope, (current + 1) % scope.Buttons.Count, playSound: true);
                e.Handled = true;
                break;
            case MenuNavAction.Left when allowLeftRight:
                SelectIn(scope, (current - 1 + scope.Buttons.Count) % scope.Buttons.Count, playSound: true);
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
