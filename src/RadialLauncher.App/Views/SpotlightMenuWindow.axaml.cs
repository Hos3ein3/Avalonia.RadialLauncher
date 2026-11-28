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

            var bmp = GetCachedBitmap(entry.Node.IconPath);
            Control iconControl = bmp is not null
                ? new Image { Source = bmp, Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center }
                : new PathIcon
                {
                    Data = BuiltInIcons.GetGeometry(
                        entry.Node.Type == MenuNodeType.Category
                            ? (entry.Node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? entry.Node.IconPath : "builtin:folder")
                            : (entry.Node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? entry.Node.IconPath : "ui:app")),
                    Width = 18,
                    Height = 18,
                    VerticalAlignment = VerticalAlignment.Center
                };

            var stack = new StackPanel
            {
                Spacing = 1,
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = entry.Node.Name, FontWeight = FontWeight.SemiBold, FontSize = 14 },
                    new TextBlock { Text = entry.PathLabel, FontSize = 11, Opacity = 0.65 }
                }
            };

            var badge = new TextBlock
            {
                Text = entry.BadgeLabel,
                FontSize = 10,
                FontWeight = FontWeight.Bold,
                Opacity = 0.7,
                VerticalAlignment = VerticalAlignment.Center
            };

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                ColumnSpacing = 10,
                Margin = new Thickness(4, 3),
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
        _vm?.ResetToRoot();
        if (_vm is not null)
        {
            UiScale.Apply(this, _vm.Settings, baseWidth: 580);
            ConfigureTransparency(_vm.Settings);
        }
        _clockTimer?.Stop();
        _clockTimer = MenuClockHelper.AttachClock(ClockBadgeText, ClockBadge, _vm?.Settings.ShowDateAndTime == true, _vm?.Settings.ClockScalePercent ?? 100, 15.0);
        RefreshResults();
        UpdateTimerBadge();
        Show();
        WindowFocusHelper.BringToFront(this, SearchBox);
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

        if (string.IsNullOrEmpty(q))
        {
            var currentPath = _vm.CenterTitle;
            foreach (var child in _vm.CurrentItems)
            {
                if (!child.IsEnabled) continue;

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

        ResultsList.ItemsSource = results.Take(40).ToList();
        if (results.Count > 0)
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
