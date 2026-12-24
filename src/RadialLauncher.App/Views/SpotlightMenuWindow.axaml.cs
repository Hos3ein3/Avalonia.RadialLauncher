using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

public partial class SpotlightMenuWindow : Window
{
    public sealed record SpotlightEntry(MenuNode Node, string PathLabel, string BadgeLabel);

    private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.Ordinal);
    private readonly ICapabilityService? _capabilities;
    private readonly ISoundFeedbackService? _soundFeedback;
    private RadialMenuViewModel? _vm;
    private Avalonia.Threading.DispatcherTimer? _clockTimer;

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;

    public SpotlightMenuWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);

        ResultsList.ItemTemplate = new FuncDataTemplate<SpotlightEntry>((entry, _) =>
        {
            if (entry is null)
                return new Border();

            var cover = RadialLauncher.App.Services.CoverArt.TryCreate(entry.Node, Math.Clamp(_vm?.Settings.SpotlightIconSizePx ?? 30, 20, 56), 6);
            var bmp = cover is null ? GetCachedBitmap(entry.Node.IconPath) : null;
            Control iconControl = cover is not null
                ? cover
                : bmp is not null
                ? new Image { Source = bmp, Width = Math.Clamp(_vm?.Settings.SpotlightIconSizePx ?? 30, 16, 48), Height = Math.Clamp(_vm?.Settings.SpotlightIconSizePx ?? 30, 16, 48), VerticalAlignment = VerticalAlignment.Center }
                : new PathIcon
                {
                    Data = BuiltInIcons.GetGeometry(
                        entry.Node.Type == MenuNodeType.Category
                            ? (entry.Node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? entry.Node.IconPath : "builtin:folder")
                            : (entry.Node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? entry.Node.IconPath : "ui:app")),
                    Width = Math.Round(Math.Clamp(_vm?.Settings.SpotlightIconSizePx ?? 30, 16, 48) * 0.6),
                    Height = Math.Round(Math.Clamp(_vm?.Settings.SpotlightIconSizePx ?? 30, 16, 48) * 0.6),
                    VerticalAlignment = VerticalAlignment.Center
                };

            var stack = new StackPanel
            {
                Spacing = 1,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = entry.Node.Name, FontWeight = FontWeight.SemiBold, FontSize = Math.Clamp(_vm?.Settings.SpotlightResultFontSize ?? 17, 12, 26) },
                    new TextBlock { Text = entry.PathLabel, FontSize = Math.Max(10, Math.Clamp(_vm?.Settings.SpotlightResultFontSize ?? 17, 12, 26) - 4), Opacity = 0.65, IsVisible = _vm?.Settings.SpotlightShowPath != false }
                }
            };

            var badge = new TextBlock
            {
                Text = entry.BadgeLabel,
                IsVisible = _vm?.Settings.SpotlightShowBadges != false,
                FontSize = 10,
                FontWeight = FontWeight.Bold,
                Opacity = 0.7,
                VerticalAlignment = VerticalAlignment.Center
            };

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                ColumnSpacing = 10,
                Margin = new Thickness(4, Math.Clamp(_vm?.Settings.SpotlightRowPaddingPx ?? 3, 0, 16)),
                Children = { iconControl, stack, badge }
            };
            Grid.SetColumn(stack, 1);
            Grid.SetColumn(badge, 2);
            return row;
        });
    }

    public SpotlightMenuWindow(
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
        SearchBox.Text = string.Empty;
        if (_vm?.Settings.RememberLastFolder != true)
            _vm?.ResetToRoot();
        if (_vm is not null)
        {
            UiScale.Apply(this, _vm.Settings, baseWidth: Math.Clamp(_vm.Settings.SpotlightWidthPx, 520, 1400));
            ConfigureTransparency(_vm.Settings);
            SearchBox.FontSize = Math.Clamp(_vm.Settings.SpotlightSearchFontSize, 12, 30);
            SurfaceBorder.CornerRadius = new CornerRadius(Math.Clamp(_vm.Settings.SpotlightCornerRadiusPx, 0, 40));
            SpotlightHints.IsVisible = _vm.Settings.SpotlightShowHints;
            if (!string.IsNullOrWhiteSpace(_vm.Settings.SpotlightPlaceholderText))
                SearchBox.Watermark = _vm.Settings.SpotlightPlaceholderText;
            SpotlightSearchIcon.IsVisible = _vm.Settings.SpotlightShowSearchIcon;
            ResultsList.MaxHeight = Math.Clamp(_vm.Settings.SpotlightMaxListHeightPx, 200, 900);
            SurfaceBorder.BorderThickness = new Thickness(Math.Clamp(_vm.Settings.SpotlightBorderWidthPx, 0, 6));
            SurfaceBorder.Padding = new Thickness(Math.Clamp(_vm.Settings.SpotlightPaddingPx, 4, 40));
            var utility = _vm.Settings.SpotlightShowUtilityButtons;
            SpotlightManageBtn.IsVisible = utility;
            SpotlightSettingsBtn.IsVisible = utility;
            SpotlightCloseBtn.IsVisible = utility;
        }
        _clockTimer?.Stop();
        ProfileBadgeText.Text = $"Profile: {_vm?.ActiveProfileName ?? "Default"}";
        _clockTimer = MenuClockHelper.AttachClock(ClockBadgeText, ClockBadge, _vm?.Settings.ShowDateAndTime == true, _vm?.Settings.ClockScalePercent ?? 100, 15.0);
        RefreshResults();
        UpdateTimerBadge();
        Show();
        if (_vm?.Settings.SpotlightUpperPosition == true)
            Avalonia.Threading.Dispatcher.UIThread.Post(PositionUpperThird, Avalonia.Threading.DispatcherPriority.Loaded);
        WindowFocusHelper.BringToFront(this, SearchBox);
    }

    /// <summary>Spotlight-style placement: horizontally centered, in the upper part of the screen.</summary>
    private void PositionUpperThird()
    {
        if (_vm is null || ScreenScale.ResolveTargetScreen(Screens, _vm.Settings) is not { } screen)
            return;

        var scale = WindowFocusHelper.UnitsPerDip(screen.Scaling);
        var area = screen.WorkingArea;
        var winW = (int)Math.Round(Bounds.Width * scale);
        Position = new PixelPoint(
            area.X + Math.Max(0, (area.Width - winW) / 2),
            area.Y + (int)Math.Round(area.Height * 0.14));
    }

    private void ConfigureTransparency(AppSettings settings) =>
        WindowFocusHelper.ConfigureWindowBlur(this, SurfaceBorder, settings, _capabilities);

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RadialMenuViewModel.CenterSubtitle) or nameof(RadialMenuViewModel.IsTimerRunning))
            UpdateTimerBadge();
        else if (e.PropertyName == nameof(RadialMenuViewModel.VersionTick))
            RefreshResults();
    }

    private void UpdateTimerBadge()
    {
        if (_vm is null) return;
        TimerBadge.IsVisible = _vm.IsTimerRunning;
        if (_vm.IsTimerRunning)
            TimerBadgeText.Text = _vm.CenterSubtitle;
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e) => RefreshResults();

    private void RefreshResults()
    {
        if (_vm is null || _vm.OpenRingCategories.Count == 0)
            return;

        BackButton.IsVisible = _vm.CanGoBack;
        var q = SearchBox.Text?.Trim() ?? string.Empty;
        var results = new List<SpotlightEntry>();

        if (string.IsNullOrEmpty(q) || !_vm.Settings.SpotlightSearchAllFolders)
        {
            var currentPath = _vm.CenterTitle;
            foreach (var child in _vm.CurrentItems)
            {
                if (!child.IsEnabled) continue;
                if (!string.IsNullOrEmpty(q) && !child.Name.Contains(q, StringComparison.OrdinalIgnoreCase)) continue;

                var badge = child.Type == MenuNodeType.Category
                    ? $"{child.Children.Count} items"
                    : (child.AppDetails?.LaunchType == LaunchType.KeyboardShortcut ? "KEY" : "APP");
                results.Add(new SpotlightEntry(child, currentPath, badge));
            }
        }
        else
        {
            void Collect(MenuNode parent, string prefix)
            {
                foreach (var child in parent.Children)
                {
                    if (!child.IsEnabled) continue;

                    if (child.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                    {
                        var badge = child.Type == MenuNodeType.Category
                            ? $"{child.Children.Count} items"
                            : (child.AppDetails?.LaunchType == LaunchType.KeyboardShortcut ? "KEY" : "APP");
                        results.Add(new SpotlightEntry(child, string.IsNullOrEmpty(prefix) ? "Home" : prefix, badge));
                    }

                    if (child.Type == MenuNodeType.Category && child.Children.Count > 0)
                        Collect(child, string.IsNullOrEmpty(prefix) ? child.Name : $"{prefix} / {child.Name}");
                }
            }

            Collect(_vm.OpenRingCategories[0], string.Empty);
        }

        ResultsList.ItemsSource = results.Take(Math.Clamp(_vm.Settings.SpotlightMaxResults, 5, 60)).ToList();
        if (results.Count > 0 && _vm.Settings.SpotlightAutoSelectFirst)
            ResultsList.SelectedIndex = 0;
    }

    private void ActivateSelected()
    {
        if (ResultsList.SelectedItem is not SpotlightEntry entry || _vm is null)
            return;

        if (_vm.Settings.EnableSoundFeedback)
            _soundFeedback?.PlayClick();

        if (entry.Node.Type == MenuNodeType.Category)
        {
            _vm.OpenCategory(entry.Node);
            SearchBox.Text = string.Empty;
            RefreshResults();
            return;
        }

        Close();
        AppLaunchRequested?.Invoke(entry.Node);
    }

    private void OnBackClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm?.Settings.EnableSoundFeedback == true) _soundFeedback?.PlayClick();
        _vm?.GoBack();
        SearchBox.Text = string.Empty;
        RefreshResults();
    }

    private void OnResultDoubleTapped(object? sender, TappedEventArgs e) => ActivateSelected();
    private void OnManageClicked(object? sender, RoutedEventArgs e) { Close(); ManageRequested?.Invoke(); }
    private void OnSettingsClicked(object? sender, RoutedEventArgs e) { Close(); SettingsRequested?.Invoke(); }
    private void OnCloseClicked(object? sender, RoutedEventArgs e) => Close();

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var navAction = MenuNavigationKeyHelper.ResolveAction(e.Key, e.KeyModifiers, _vm?.Settings);
        if (navAction == MenuNavAction.Close || e.Key == Key.Escape) { e.Handled = true; Close(); return; }
        if (navAction == MenuNavAction.Back && string.IsNullOrEmpty(SearchBox.Text))
        {
            if (_vm?.CanGoBack == true)
            {
                if (_vm.Settings.EnableSoundFeedback) _soundFeedback?.PlayClick();
                _vm.GoBack();
                RefreshResults();
            }
            else
            {
                Close();
            }
            e.Handled = true;
            return;
        }
        if (navAction == MenuNavAction.Down && ResultsList.ItemCount > 0)
        {
            ResultsList.SelectedIndex = Math.Min(ResultsList.ItemCount - 1, ResultsList.SelectedIndex + 1);
            if (_vm?.Settings.EnableSoundFeedback == true) _soundFeedback?.PlayHover();
            e.Handled = true;
            return;
        }
        if (navAction == MenuNavAction.Up && ResultsList.ItemCount > 0)
        {
            ResultsList.SelectedIndex = Math.Max(0, ResultsList.SelectedIndex - 1);
            if (_vm?.Settings.EnableSoundFeedback == true) _soundFeedback?.PlayHover();
            e.Handled = true;
            return;
        }
        if (navAction == MenuNavAction.Confirm) { ActivateSelected(); e.Handled = true; }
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
