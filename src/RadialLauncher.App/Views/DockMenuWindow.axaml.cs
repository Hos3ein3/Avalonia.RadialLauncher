using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

public partial class DockMenuWindow : Window
{
    private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.Ordinal);
    private readonly List<Button> _dockButtons = new();
    private readonly List<MenuNode> _dockNodes = new();
    private readonly ICapabilityService? _capabilities;
    private readonly ISoundFeedbackService? _soundFeedback;
    private RadialMenuViewModel? _vm;
    private int _selectedIndex = -1;
    private DispatcherTimer? _clockTimer;

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;

    public DockMenuWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) => PositionBottomCenter();
        SizeChanged += (_, _) =>
        {
            if (IsVisible)
                PositionBottomCenter();
        };
    }

    public DockMenuWindow(
        RadialMenuViewModel viewModel,
        ICapabilityService? capabilities = null,
        ISoundFeedbackService? soundFeedback = null) : this()
    {
        _vm = viewModel;
        _capabilities = capabilities;
        _soundFeedback = soundFeedback;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        RebuildDock();
    }

    public void PrepareAndShow()
    {
        if (_vm?.Settings.RememberLastFolder != true)
            _vm?.ResetToRoot();
        RebuildDock();
        UpdateTimerBadge();
        if (_vm is not null)
            UiScale.Apply(this, _vm.Settings);
        SurfaceBorder.CornerRadius = new CornerRadius(Math.Clamp(_vm?.Settings.DockCornerRadiusPx ?? 22, 0, 40));
        var pad = Math.Clamp(_vm?.Settings.DockPaddingPx ?? 12, 2, 30);
        SurfaceBorder.Padding = new Thickness(pad, Math.Round(pad * 0.83));
        SurfaceBorder.BorderThickness = new Thickness(1.2 * Math.Clamp((_vm?.Settings.DockBorderWidthPercent ?? 100) / 100.0, 0.0, 3.0));
        DockSeparator.IsVisible = _vm?.Settings.DockShowSeparator != false;
        PointerPressed -= OnBackdropPressed;
        PointerPressed += OnBackdropPressed;
        _fullScreenBackdrop = _vm is not null && _vm.Settings.BlurStrengthPercent > 0 && !_vm.Settings.HighContrastTheme && (_capabilities?.IsBlurSupported() ?? false);
        PositionBottomCenter();
        if (_vm is not null)
            ConfigureTransparency(_vm.Settings);
        _clockTimer?.Stop();
        ProfileBadgeText.Text = $"Profile: {_vm?.ActiveProfileName ?? "Default"}";
        _clockTimer = MenuClockHelper.AttachClock(ClockBadgeText, ClockBadge, _vm?.Settings.ShowDateAndTime == true, _vm?.Settings.ClockScalePercent ?? 100, 14.0, compact: true);
        Show();
        PositionBottomCenter();
        Dispatcher.UIThread.Post(PositionBottomCenter, DispatcherPriority.Loaded);
        WindowFocusHelper.BringToFront(this, this);
    }

    private bool _fullScreenBackdrop;

    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!_fullScreenBackdrop || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;
        if (e.Source is Visual v && IsInsideSurface(v))
            return;
        Close();
    }

    private bool IsInsideSurface(Visual v)
    {
        for (Visual? cur = v; cur is not null; cur = cur.GetVisualParent())
            if (ReferenceEquals(cur, SurfaceBorder))
                return true;
        return false;
    }

    private void PositionBottomCenter()
    {
        Screen? screen = null;
        if (_vm?.Settings.ScreenMode == ScreenPreference.SpecificScreen &&
            !string.IsNullOrWhiteSpace(_vm.Settings.PreferredScreenName))
        {
            screen = Screens.All.FirstOrDefault(s =>
                string.Equals(s.DisplayName, _vm.Settings.PreferredScreenName, StringComparison.OrdinalIgnoreCase));
        }

        screen ??= Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen is null) return;

        var area = screen.WorkingArea;
        var scale = WindowFocusHelper.UnitsPerDip(screen.Scaling);

        if (_fullScreenBackdrop)
        {
            // Blur on: the window covers the whole screen (blurred backdrop) and the dock sits at its bottom.
            var b = screen.Bounds;
            SizeToContent = SizeToContent.Manual;
            MaxWidth = double.PositiveInfinity;
            Width = b.Width / scale;
            Height = Math.Max(400, (b.Height / scale) - 1);
            SurfaceBorder.VerticalAlignment = _vm?.Settings.DockAtTop == true ? Avalonia.Layout.VerticalAlignment.Top : Avalonia.Layout.VerticalAlignment.Bottom;
            var edge = Math.Clamp(_vm?.Settings.DockEdgeMarginPx ?? 16, 0, 80);
            var inset = Math.Max(0, (b.Height - area.Height) / scale / 2);
            SurfaceBorder.Margin = _vm?.Settings.DockAtTop == true
                ? new Thickness(10, edge + inset, 10, 10)
                : new Thickness(10, 10, 10, edge + inset);
            Position = new PixelPoint(b.X, b.Y);
            return;
        }

        // Compact mode: size to content but never wider than the screen (the item list scrolls).
        SizeToContent = SizeToContent.WidthAndHeight;
        Width = double.NaN;
        Height = double.NaN;
        MaxWidth = Math.Max(300, (area.Width / scale) - 8);
        SurfaceBorder.Margin = new Thickness(10);

        var logicalW = Bounds.Width > 1 ? Bounds.Width : DesiredSize.Width;
        var logicalH = Bounds.Height > 1 ? Bounds.Height : DesiredSize.Height;
        if (logicalW <= 1 || logicalH <= 1)
        {
            Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            logicalW = DesiredSize.Width;
            logicalH = DesiredSize.Height;
        }

        if (logicalW <= 1) logicalW = 520;
        if (logicalH <= 1) logicalH = 90;

        var winW = (int)Math.Round(logicalW * scale);
        var winH = (int)Math.Round(logicalH * scale);

        var x = area.X + Math.Max(0, (area.Width - winW) / 2);
        var y = _vm?.Settings.DockAtTop == true
            ? area.Y + (int)Math.Round(Math.Clamp(_vm?.Settings.DockEdgeMarginPx ?? 16, 0, 80) * scale)
            : area.Y + Math.Max(0, area.Height - winH - (int)Math.Round(Math.Clamp(_vm?.Settings.DockEdgeMarginPx ?? 16, 0, 80) * scale));
        Position = new PixelPoint(x, y);
    }

    private void ConfigureTransparency(AppSettings settings)
    {
        WindowFocusHelper.ConfigureWindowBlur(this, SurfaceBorder, settings, _capabilities, fullScreenBlurBackdrop: _fullScreenBackdrop);
        if (_fullScreenBackdrop)
        {
            // The full-screen layer carries the blur; the dock bar itself keeps a surface fill.
            SurfaceBorder.Background = new Avalonia.Media.SolidColorBrush(WindowFocusHelper.ResolveThemeSurfaceColor());
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RadialMenuViewModel.CenterSubtitle) or nameof(RadialMenuViewModel.IsTimerRunning))
            UpdateTimerBadge();
        else if (e.PropertyName == nameof(RadialMenuViewModel.VersionTick))
        {
            RebuildDock();
            PositionBottomCenter();
        }
    }

    private void UpdateTimerBadge()
    {
        if (_vm is null) return;
        TimerBadge.IsVisible = _vm.IsTimerRunning;
        if (_vm.IsTimerRunning)
            TimerBadgeText.Text = _vm.CenterSubtitle;
    }

    private void RebuildDock()
    {
        if (_vm is null) return;

        BackButton.IsVisible = _vm.CanGoBack;
        DockItemsPanel.Spacing = Math.Clamp(_vm.Settings.DockSpacingPx, 2, 24);
        DockHints.IsVisible = _vm.Settings.DockShowHints;
        DockScroll.HorizontalScrollBarVisibility = _vm.Settings.DockShowScrollbar ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto : Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden;
        var utility = _vm.Settings.DockShowUtilityButtons;
        var util = Math.Clamp(_vm.Settings.DockUtilitySizePx, 30, 64);
        foreach (var b in new[] { BackButton, DockManageBtn, DockSettingsBtn, DockCloseBtn })
        {
            b.Width = util;
            b.Height = util;
        }
        DockManageBtn.IsVisible = utility;
        DockSettingsBtn.IsVisible = utility;
        DockCloseBtn.IsVisible = utility;
        DockItemsPanel.Children.Clear();
        _dockButtons.Clear();
        _dockNodes.Clear();
        _selectedIndex = -1;

        foreach (var node in _vm.CurrentItems)
        {
            var available = _vm.IsNodeAvailable(node);
            var cover = RadialLauncher.App.Services.CoverArt.TryCreate(node, 36, 6);
            var bmp = cover is null ? GetCachedBitmap(node.IconPath) : null;
            Control icon = cover is not null
                ? cover
                : bmp is not null
                ? new Image { Source = bmp, Width = 30, Height = 30 }
                : new PathIcon
                {
                    Data = BuiltInIcons.GetGeometry(
                        node.Type == MenuNodeType.Category
                            ? (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "builtin:folder")
                            : (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "ui:app")),
                    Width = 24,
                    Height = 24
                };

            var iconPx = Math.Clamp(_vm.Settings.DockIconSizePx, 36, 110);
            if (icon is Image img) { img.Width = iconPx * 0.55; img.Height = iconPx * 0.55; }
            else if (icon is PathIcon pi) { pi.Width = iconPx * 0.43; pi.Height = iconPx * 0.43; }

            var btn = new Button
            {
                Width = iconPx,
                Height = iconPx,
                Content = icon,
                IsEnabled = available,
                Opacity = available ? 1.0 : 0.45
            };
            btn.Classes.Add("dock-item");
            btn.CornerRadius = new CornerRadius(Math.Clamp(_vm.Settings.DockItemCornerRadiusPx, 0, 28));
            if (_vm.Settings.DockShowTooltips)
                ToolTip.SetTip(btn, string.IsNullOrWhiteSpace(node.ShortcutKey) ? node.Name : $"[{node.ShortcutKey}] {node.Name}");

            var idx = _dockButtons.Count;
            btn.PointerEntered += (_, _) =>
            {
                if (available && _selectedIndex != idx)
                {
                    SelectIndex(idx, playSound: true);
                }
            };
            btn.Click += (_, _) => ActivateItem(node, available);

            _dockButtons.Add(btn);
            _dockNodes.Add(node);
            DockItemsPanel.Children.Add(btn);
        }

        if (_dockButtons.Count > 0)
            SelectIndex(0, playSound: false);
    }

    private void SelectIndex(int index, bool playSound)
    {
        if (_dockButtons.Count == 0) return;
        var next = Math.Clamp(index, 0, _dockButtons.Count - 1);
        var changed = next != _selectedIndex;
        _selectedIndex = next;
        for (var i = 0; i < _dockButtons.Count; i++)
            _dockButtons[i].Classes.Set("selected", i == _selectedIndex);
        _dockButtons[_selectedIndex].BringIntoView();
        if (playSound && changed && _vm?.Settings.EnableSoundFeedback == true)
            _soundFeedback?.PlayHover();
    }

    private void ActivateItem(MenuNode node, bool available)
    {
        if (!available || _vm is null) return;
        if (_vm.Settings.EnableSoundFeedback) _soundFeedback?.PlayClick();

        if (node.Type == MenuNodeType.Category)
        {
            _vm.OpenCategory(node);
            return;
        }

        Close();
        AppLaunchRequested?.Invoke(node);
    }

    private void OnBackClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.Settings.EnableSoundFeedback == true) _soundFeedback?.PlayClick();
        _vm?.GoBack();
    }

    private void OnManageClicked(object? sender, RoutedEventArgs e) { Close(); ManageRequested?.Invoke(); }
    private void OnSettingsClicked(object? sender, RoutedEventArgs e) { Close(); SettingsRequested?.Invoke(); }
    private void OnCloseClicked(object? sender, RoutedEventArgs e) => Close();

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var navAction = MenuNavigationKeyHelper.ResolveAction(e.Key, e.KeyModifiers, _vm?.Settings);
        if (navAction == MenuNavAction.Close || e.Key == Key.Escape) { e.Handled = true; Close(); return; }
        if (navAction == MenuNavAction.Back)
        {
            if (_vm?.CanGoBack == true)
            {
                if (_vm.Settings.EnableSoundFeedback) _soundFeedback?.PlayClick();
                _vm.GoBack();
            }
            else
                Close();
            e.Handled = true;
            return;
        }
        if (_dockButtons.Count == 0) return;

        var cur = _selectedIndex >= 0 ? _selectedIndex : 0;
        if (navAction == MenuNavAction.Right) { SelectIndex((cur + 1) % _dockButtons.Count, true); e.Handled = true; }
        else if (navAction == MenuNavAction.Left) { SelectIndex((cur - 1 + _dockButtons.Count) % _dockButtons.Count, true); e.Handled = true; }
        else if (navAction == MenuNavAction.Confirm) { ActivateItem(_dockNodes[cur], _vm?.IsNodeAvailable(_dockNodes[cur]) ?? true); e.Handled = true; }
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
