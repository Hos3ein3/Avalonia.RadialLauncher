using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

public partial class RadialMenuWindow : Window
{
    private readonly IPlatformService? _platform;
    private readonly ICapabilityService? _capabilities;
    private readonly DispatcherTimer _autoCloseTimer;
    private DispatcherTimer? _clockTimer;
    private DateTime _shownUtc;
    private int _autoCloseSeconds;
    private bool _isClosing;

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;
    public event Action<string>? TransparencyFallbackRequested;
    public event Action? SliceCrossed;

    public RadialMenuWindow()
    {
        InitializeComponent();
        RadialControl.OutsideClicked += OnOutsideClicked;
        RadialControl.HideRequested += SafeClose;
        RadialControl.ManageRequested += () => { SafeClose(); ManageRequested?.Invoke(); };
        RadialControl.SettingsRequested += () => { SafeClose(); SettingsRequested?.Invoke(); };
        RadialControl.AppActivated += OnAppActivated;
        RadialControl.PointerActivity += ResetAutoCloseTimer;
        RadialControl.SliceCrossed += () => SliceCrossed?.Invoke();
        Deactivated += OnWindowDeactivated;
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
        Opened += OnWindowOpened;

        QuickSearchList.ItemTemplate = new FuncDataTemplate<QuickSearchEntry>((entry, _) =>
        {
            if (entry is null)
                return new Border();

            var iconKey = entry.Node.Type == MenuNodeType.Category
                ? (entry.Node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? entry.Node.IconPath : "builtin:folder")
                : (entry.Node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? entry.Node.IconPath : "ui:app");

            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                ColumnSpacing = 10,
                Margin = new Thickness(4, 3)
            };

            var icon = new PathIcon
            {
                Data = BuiltInIcons.GetGeometry(iconKey),
                Width = 16,
                Height = 16,
                VerticalAlignment = VerticalAlignment.Center
            };
            var textStack = new StackPanel
            {
                Spacing = 1,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = entry.Node.Name, FontWeight = FontWeight.SemiBold, FontSize = 13.5 },
                    new TextBlock { Text = entry.PathLabel, FontSize = 11, Opacity = 0.65 }
                }
            };
            var badge = new TextBlock
            {
                Text = entry.TypeLabel,
                FontSize = 10,
                FontWeight = FontWeight.Bold,
                Opacity = 0.7,
                VerticalAlignment = VerticalAlignment.Center
            };

            grid.Children.Add(icon);
            grid.Children.Add(textStack);
            grid.Children.Add(badge);
            Grid.SetColumn(textStack, 1);
            Grid.SetColumn(badge, 2);
            return grid;
        });

        _autoCloseTimer = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) =>
        {
            _autoCloseTimer?.Stop();
            SafeClose();
        });
    }

    public RadialMenuWindow(
        RadialMenuViewModel viewModel,
        IPlatformService platform,
        ICapabilityService capabilities,
        ISoundFeedbackService? soundFeedback = null) : this()
    {
        _platform = platform;
        _capabilities = capabilities;
        DataContext = viewModel;
        RadialControl.SoundFeedback = soundFeedback;
    }

    public void HighlightByDirection(double dx, double dy) => RadialControl.HighlightByDirection(dx, dy);
    public void ActivateHoveredOrExpand() => RadialControl.ActivateHoveredOrExpand();

    public void PrepareAndShow()
    {
        _isClosing = false;
        _shownUtc = DateTime.UtcNow;
        QuickSearchOverlay.IsVisible = false;
        QuickSearchBox.Text = string.Empty;

        if (DataContext is RadialMenuViewModel vm)
        {
            if (!vm.Settings.RememberLastFolder)
                vm.ResetToRoot();
            _autoCloseSeconds = vm.Settings.AutoCloseSeconds;
            PositionOnTargetScreen(vm.Settings);
            ConfigureTransparencyAndBlur(vm.Settings);
            _clockTimer?.Stop();
            ProfileBadgeText.Text = $"Profile: {vm.ActiveProfileName}";
            _clockTimer = MenuClockHelper.AttachClock(ClockBadgeText, ClockBadge, vm.Settings.ShowDateAndTime, vm.Settings.ClockScalePercent, 18.0, format: vm.Settings.ClockFormat);
        }
        else
        {
            _autoCloseSeconds = 0;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        _autoCloseTimer.Stop();
        if (_autoCloseSeconds > 0)
        {
            _autoCloseTimer.Interval = TimeSpan.FromSeconds(_autoCloseSeconds);
            _autoCloseTimer.Start();
        }

        if (DataContext is RadialMenuViewModel hideShellVm)
            WindowFocusHelper.ApplyHideShell(this, hideShellVm.Settings);
        Show();
        WindowFocusHelper.BringToFront(this, RadialControl);
        RadialControl.TriggerAnimation();

        if (DataContext is RadialMenuViewModel radialVm && radialVm.Settings.SnapCursorToCenter)
        {
            SnapCursorToWindowCenter();
        }

        // When triggered from the OS menu bar / tray, re-assert focus once the tray menu finishes closing.
        Dispatcher.UIThread.Post(() =>
        {
            if (!_isClosing)
            {
                Activate();
                Focus();
                RadialControl.Focus();
            }
        }, DispatcherPriority.Background);
    }

    private void ConfigureTransparencyAndBlur(AppSettings settings) =>
        WindowFocusHelper.ConfigureWindowBlur(this, null, settings, _capabilities);

    private async void OnWindowOpened(object? sender, EventArgs e)
    {
        if (DataContext is RadialMenuViewModel vm &&
            vm.Settings.MenuStyle == MenuStyleMode.Auto &&
            ActualTransparencyLevel == WindowTransparencyLevel.None)
        {
            SafeClose();
            TransparencyFallbackRequested?.Invoke("Transparent radial window is not supported by the current compositor; switched to Classic UI.");
            return;
        }

        // Retry activation briefly if compositor (e.g. KDE Wayland or macOS tray menu) didn't focus immediately.
        for (var attempt = 0; attempt < 3 && !IsActive && !_isClosing; attempt++)
        {
            await Task.Delay(50);
            if (_isClosing)
                return;
            Activate();
            Focus();
        }
    }

    private void PositionOnTargetScreen(AppSettings settings)
    {
        ScreenScale.ResolveInto(this, settings);
        // The window always covers the screen so the hints (bottom-left) and the battery (bottom-right) sit in the screen corners.
        var blurFullScreen = true;
        var uiScale = settings.EffectiveUiScalePercent / 100.0;
        var baseSize = 540.0 * uiScale;

        if (_platform is null)
        {
            Width = baseSize;
            Height = baseSize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }

        Screen? targetScreen = null;

        if (settings.ScreenMode == ScreenPreference.SpecificScreen &&
            !string.IsNullOrWhiteSpace(settings.PreferredScreenName))
        {
            targetScreen = Screens.All.FirstOrDefault(s =>
                string.Equals(s.DisplayName, settings.PreferredScreenName, StringComparison.OrdinalIgnoreCase));
        }

        if (targetScreen is null && settings.ScreenMode == ScreenPreference.PointerScreen)
        {
            var cursor = _platform.TryGetCursorPosition();
            if (cursor is not null)
            {
                var pt = new PixelPoint(cursor.Value.X, cursor.Value.Y);
                targetScreen = Screens.ScreenFromPoint(pt);
            }
        }

        targetScreen ??= Screens.Primary;
        if (targetScreen is null)
        {
            Width = baseSize;
            Height = baseSize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return;
        }

        var scale = WindowFocusHelper.UnitsPerDip(targetScreen.Scaling);
        if (blurFullScreen)
        {
            var bounds = targetScreen.Bounds;
            Width = bounds.Width / scale;
            Height = bounds.Height / scale;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(bounds.X, bounds.Y);
            return;
        }

        var area = targetScreen.WorkingArea;
        if (!settings.ShrinkDeepRings)
            baseSize = Math.Max(baseSize, Math.Min(area.Width, area.Height) / scale);
        Width = baseSize;
        Height = baseSize;
        var winW = (int)Math.Round(Width * scale);
        var winH = (int)Math.Round(Height * scale);
        var targetX = area.X + Math.Max(0, (area.Width - winW) / 2);
        var targetY = area.Y + Math.Max(0, (area.Height - winH) / 2);

        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(targetX, targetY);
    }

    private void SnapCursorToWindowCenter()
    {
        if (_platform is null || _platform.IsLinux)
            return;

        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        var scale = WindowFocusHelper.UnitsPerDip(screen?.Scaling ?? 1.0);
        var centerX = Position.X + (int)Math.Round((Width * scale) / 2.0);
        var centerY = Position.Y + (int)Math.Round((Height * scale) / 2.0);
        _platform.TrySnapCursorTo(centerX, centerY);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (QuickSearchOverlay.IsVisible)
        {
            if (e.Key == Key.Escape)
            {
                HideQuickSearch();
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Down && QuickSearchList.ItemCount > 0)
            {
                QuickSearchList.SelectedIndex = Math.Min(QuickSearchList.ItemCount - 1, QuickSearchList.SelectedIndex + 1);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Up && QuickSearchList.ItemCount > 0)
            {
                QuickSearchList.SelectedIndex = Math.Max(0, QuickSearchList.SelectedIndex - 1);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Enter)
            {
                ActivateSelectedQuickSearchItem();
                e.Handled = true;
                return;
            }

            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            SafeClose();
            return;
        }

        var isSearchHotkey =
            (e.Key == Key.F && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta))) ||
            (e.Key == Key.Space && e.KeyModifiers.HasFlag(KeyModifiers.Control)) ||
            (e.Key == Key.OemQuestion && e.KeyModifiers == KeyModifiers.None);

        if (isSearchHotkey)
        {
            OpenQuickSearch(string.Empty);
            e.Handled = true;
            return;
        }

        if (RadialControl.HandleKeyDown(e.Key, e.KeyModifiers))
        {
            ResetAutoCloseTimer();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers == KeyModifiers.None && e.Key >= Key.A && e.Key <= Key.Z)
        {
            OpenQuickSearch(e.Key.ToString().ToLowerInvariant());
            e.Handled = true;
        }
    }

    private void OpenQuickSearch(string initialText)
    {
        ResetAutoCloseTimer();
        QuickSearchOverlay.IsVisible = true;
        QuickSearchBox.Text = initialText;
        RefreshQuickSearchResults(initialText);
        QuickSearchBox.Focus();
        QuickSearchBox.CaretIndex = initialText.Length;
    }

    private void HideQuickSearch()
    {
        QuickSearchOverlay.IsVisible = false;
        QuickSearchBox.Text = string.Empty;
        RadialControl.Focus();
    }

    private void OnCloseQuickSearchClicked(object? sender, RoutedEventArgs e) => HideQuickSearch();

    private void OnQuickSearchTextChanged(object? sender, TextChangedEventArgs e) =>
        RefreshQuickSearchResults(QuickSearchBox.Text ?? string.Empty);

    private void OnQuickSearchDoubleTapped(object? sender, TappedEventArgs e) =>
        ActivateSelectedQuickSearchItem();

    private void RefreshQuickSearchResults(string query)
    {
        if (DataContext is not RadialMenuViewModel vm)
            return;

        var q = query.Trim();
        var results = new List<QuickSearchEntry>();

        void Collect(MenuNode parent, string prefix)
        {
            foreach (var child in parent.Children)
            {
                if (!child.IsEnabled)
                    continue;

                var matches = string.IsNullOrEmpty(q) ||
                              child.Name.Contains(q, StringComparison.OrdinalIgnoreCase);

                if (matches)
                {
                    var typeLabel = child.Type == MenuNodeType.Category
                        ? "FOLDER"
                        : (child.AppDetails?.LaunchType == LaunchType.KeyboardShortcut ? "KEY" : "APP");
                    var path = string.IsNullOrEmpty(prefix) ? "Home" : prefix;
                    results.Add(new QuickSearchEntry(child, path, typeLabel));
                }

                if (child.Type == MenuNodeType.Category && child.Children.Count > 0)
                {
                    var nextPrefix = string.IsNullOrEmpty(prefix) ? child.Name : $"{prefix} / {child.Name}";
                    Collect(child, nextPrefix);
                }
            }
        }

        if (vm.OpenRingCategories.Count > 0)
            Collect(vm.OpenRingCategories[0], string.Empty);
        QuickSearchList.ItemsSource = results.Take(30).ToList();
        if (results.Count > 0)
            QuickSearchList.SelectedIndex = 0;
    }

    private void ActivateSelectedQuickSearchItem()
    {
        if (QuickSearchList.SelectedItem is not QuickSearchEntry entry || DataContext is not RadialMenuViewModel vm)
            return;

        if (entry.Node.Type == MenuNodeType.Category)
        {
            HideQuickSearch();
            vm.OpenCategory(entry.Node);
            return;
        }

        if (!entry.Node.KeepsMenuOpen())
            SafeClose();
        AppLaunchRequested?.Invoke(entry.Node);
    }

    public sealed record QuickSearchEntry(MenuNode Node, string PathLabel, string TypeLabel);

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        // Ignore transient deactivation during the first 450ms while the OS tray menu closes and focus settles.
        if ((DateTime.UtcNow - _shownUtc).TotalMilliseconds < 450)
            return;

        // The virtual keyboard may take the focus (typing in the search box): the menu stays.
        if (OnScreenKeyboardWindow.IsShownOrJustClosed)
            return;

        SafeClose();
    }

    private void OnOutsideClicked()
    {
        SafeClose();
    }

    private void OnAppActivated(MenuNode node)
    {
        if (!node.KeepsMenuOpen())
            SafeClose();
        AppLaunchRequested?.Invoke(node);
    }

    private void ResetAutoCloseTimer()
    {
        if (_autoCloseSeconds > 0 && !_isClosing)
        {
            _autoCloseTimer.Stop();
            _autoCloseTimer.Interval = TimeSpan.FromSeconds(_autoCloseSeconds);
            _autoCloseTimer.Start();
        }
    }

    private void SafeClose()
    {
        if (_isClosing)
            return;

        _isClosing = true;
        _autoCloseTimer.Stop();
        _clockTimer?.Stop();
        Close();
    }
}
