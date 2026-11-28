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
        _vm?.ResetToRoot();
        RebuildDock();
        UpdateTimerBadge();
        if (_vm is not null)
            UiScale.Apply(this, _vm.Settings);
        PositionBottomCenter();
        if (_vm is not null)
            ConfigureTransparency(_vm.Settings);
        _clockTimer?.Stop();
        _clockTimer = MenuClockHelper.AttachClock(ClockBadgeText, ClockBadge, _vm?.Settings.ShowDateAndTime == true, _vm?.Settings.ClockScalePercent ?? 100, 14.0);
        Show();
        PositionBottomCenter();
        Dispatcher.UIThread.Post(PositionBottomCenter, DispatcherPriority.Loaded);
        WindowFocusHelper.BringToFront(this, this);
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
        var y = area.Y + Math.Max(0, area.Height - winH - (int)Math.Round(16 * scale));
        Position = new PixelPoint(x, y);
    }

    private void ConfigureTransparency(AppSettings settings) =>
        WindowFocusHelper.ConfigureWindowBlur(this, SurfaceBorder, settings, _capabilities);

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
        DockItemsPanel.Children.Clear();
        _dockButtons.Clear();
        _dockNodes.Clear();
        _selectedIndex = -1;

        foreach (var node in _vm.CurrentItems)
        {
            var available = _vm.IsNodeAvailable(node);
            var bmp = GetCachedBitmap(node.IconPath);
            Control icon = bmp is not null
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

            var btn = new Button
            {
                Content = icon,
                IsEnabled = available,
                Opacity = available ? 1.0 : 0.45
            };
            btn.Classes.Add("dock-item");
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
