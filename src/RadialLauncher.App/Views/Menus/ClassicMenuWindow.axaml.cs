using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Resources;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

public partial class ClassicMenuWindow : Window
{
    private readonly Dictionary<string, Bitmap?> _iconCache = new(StringComparer.Ordinal);
    private readonly List<Button> _tileButtons = new();
    private readonly List<MenuNode> _tileNodes = new();
    private readonly ISoundFeedbackService? _soundFeedback;
    private RadialMenuViewModel? _vm;
    private int _selectedTileIndex = -1;
    private Avalonia.Threading.DispatcherTimer? _clockTimer;

    public event Action<MenuNode>? AppLaunchRequested;
    public event Action? ManageRequested;
    public event Action? SettingsRequested;

    public ClassicMenuWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
    }

    public ClassicMenuWindow(RadialMenuViewModel viewModel, ISoundFeedbackService? soundFeedback = null) : this()
    {
        _vm = viewModel;
        _soundFeedback = soundFeedback;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        RebuildItems();
    }

    public void PrepareAndShow(string? fallbackReason = null)
    {
        if (!string.IsNullOrWhiteSpace(fallbackReason))
        {
            FallbackNoticeText.Text = fallbackReason;
            FallbackNoticeBanner.IsVisible = true;
        }
        else
        {
            FallbackNoticeBanner.IsVisible = false;
        }

        SearchBox.Text = string.Empty;
        if (_vm?.Settings.RememberLastFolder != true)
            _vm?.ResetToRoot();
        Opacity = _vm is not null
            ? Math.Clamp(_vm.Settings.OpacityPercent / 100.0, 0.30, 1.0)
            : 1.0;
        _clockTimer?.Stop();
        ProfileBadgeText.Text = $"Profile: {_vm?.ActiveProfileName ?? "Default"}";
        _clockTimer = MenuClockHelper.AttachClock(ClockBadgeText, ClockBadge, _vm?.Settings.ShowDateAndTime == true, _vm?.Settings.ClockScalePercent ?? 100, 16.0, format: _vm?.Settings.ClockFormat ?? ClockFormat.Full);
        RebuildItems();
        if (_vm is not null)
        {
            WindowFocusHelper.PositionFullScreen(this, _vm.Settings);
            UiScale.Apply(this, _vm.Settings);
            WindowFocusHelper.ConfigureClassicBlur(this, _vm.Settings);
        }
        if (_vm is not null)
            WindowFocusHelper.ApplyHideShell(this, _vm.Settings);
        Show();
        WindowFocusHelper.BringToFront(this, SearchBox);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RadialMenuViewModel.VersionTick))
            RebuildItems();
    }

    private void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        RebuildItems();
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

    private void RebuildItems()
    {
        if (_vm is null)
            return;

        BackButton.IsEnabled = _vm.CanGoBack;
        BackButton.IsVisible = _vm.CanGoBack;            // no Back button on the Home screen
        BreadcrumbScroll.IsVisible = _vm.Settings.ClassicShowBreadcrumbs;
        SearchBox.IsVisible = _vm.Settings.ClassicShowSearchBox;
        ContentRoot.Margin = new Thickness(Math.Clamp(_vm.Settings.ClassicContentMarginPx, 0, 60));
        HeaderBorder.CornerRadius = new CornerRadius(Math.Clamp(_vm.Settings.ClassicHeaderCornerRadiusPx, 0, 28));
        HdrManageBtn.IsVisible = HdrSettingsBtn.IsVisible = _vm.Settings.ClassicShowHeaderButtons;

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
                    Opacity = 0.55,
                    Margin = new Thickness(2, 0)
                });
            }

            var isCurrent = i == _vm.OpenRingCategories.Count - 1;
            var crumbText = i == 0 ? AppStrings.HomeTitle : (string.IsNullOrWhiteSpace(cat.Name) ? AppStrings.HomeTitle : cat.Name);
            var crumbIconKey = i == 0 ? "builtin:home" : (cat.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? cat.IconPath : "builtin:folder");
            var btn = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 6,
                    Children =
                    {
                        new PathIcon
                        {
                            Data = BuiltInIcons.GetGeometry(crumbIconKey),
                            Width = 14,
                            Height = 14,
                            VerticalAlignment = VerticalAlignment.Center
                        },
                        new TextBlock
                        {
                            Text = crumbText,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    }
                },
                MinHeight = 40,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 6),
                FontWeight = isCurrent ? FontWeight.SemiBold : FontWeight.Normal
            };
            btn.Click += (_, _) =>
            {
                PlayClickSound();
                _vm.NavigateToBreadcrumb(cat);
            };
            BreadcrumbPanel.Children.Add(btn);
        }

        ItemsPanel.Children.Clear();
        _tileButtons.Clear();
        _tileNodes.Clear();
        _selectedTileIndex = -1;
        var hitSize = Math.Max(48, _vm.Settings.HitTargetSizePx);
        var query = SearchBox.Text?.Trim() ?? string.Empty;

        IReadOnlyList<MenuNode> items;
        if (string.IsNullOrEmpty(query))
        {
            items = _vm.CurrentItems;
        }
        else if (_vm.Settings.ClassicSearchSubfolders && _vm.OpenRingCategories.Count > 0)
        {
            // Search the current folder and everything below it.
            var found = new List<MenuNode>();
            void Collect(MenuNode parent)
            {
                foreach (var child in parent.Children)
                {
                    if (!child.IsEnabled) continue;
                    if (child.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                        found.Add(child);
                    if (child.Type == MenuNodeType.Category)
                        Collect(child);
                }
            }
            Collect(_vm.OpenRingCategories[^1]);
            items = found;
        }
        else
        {
            items = _vm.CurrentItems.Where(n => n.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        foreach (var node in items)
        {
            var available = _vm.IsNodeAvailable(node);
            var bmp = GetCachedBitmap(node.IconPath);       // lists show icons only: cover art is a different thing

            Control iconView;
            if (bmp is not null)
            {
                iconView = new Image
                {
                    Source = bmp,
                    Width = Math.Clamp(_vm.Settings.ClassicIconSizePx, 20, 80),
                    Height = Math.Clamp(_vm.Settings.ClassicIconSizePx, 20, 80),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
            }
            else
            {
                var iconKey = node.Type == MenuNodeType.Category
                    ? (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "builtin:folder")
                    : (node.IconPath?.StartsWith("builtin:", StringComparison.OrdinalIgnoreCase) == true ? node.IconPath : "ui:app");

                iconView = new PathIcon
                {
                    Data = BuiltInIcons.GetGeometry(iconKey),
                    Width = Math.Round(Math.Clamp(_vm.Settings.ClassicIconSizePx, 20, 80) * 0.83),
                    Height = Math.Round(Math.Clamp(_vm.Settings.ClassicIconSizePx, 20, 80) * 0.83),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
            }

            var topBadges = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 4
            };

            if (node.Type == MenuNodeType.Category && _vm.Settings.ClassicShowFolderBadge)
            {
                topBadges.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 2),
                    Opacity = 0.75,
                    Child = new TextBlock { Text = "FOLDER", FontSize = 9, FontWeight = FontWeight.Bold }
                });
            }

            var labelRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 6
            };

            if (!string.IsNullOrWhiteSpace(node.ShortcutKey) && _vm.Settings.ClassicShowShortcutBadges)
            {
                labelRow.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 1),
                    VerticalAlignment = VerticalAlignment.Center,
                    BorderThickness = new Thickness(1),
                    BorderBrush = Application.Current?.FindResource("ThemeAccentBrush") as IBrush ?? Brushes.Orange,
                    Child = new TextBlock { Text = node.ShortcutKey, FontSize = 10, FontWeight = FontWeight.Bold }
                });
            }

            labelRow.Children.Add(new TextBlock
            {
                Text = node.Name,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = Math.Clamp(_vm.Settings.ClassicLabelMaxLines, 1, 4),
                TextAlignment = TextAlignment.Center,
                FontWeight = FontWeight.SemiBold,
                FontSize = Math.Clamp(_vm.Settings.ClassicLabelFontSize, 11, 22),
                VerticalAlignment = VerticalAlignment.Center
            });

            var cardGrid = new Grid
            {
                RowDefinitions = new RowDefinitions("Auto,*,Auto"),
                RowSpacing = 6,
                Children =
                {
                    topBadges,
                    iconView,
                    labelRow
                }
            };
            Grid.SetRow(topBadges, 0);
            Grid.SetRow(iconView, 1);
            Grid.SetRow(cardGrid.Children[2], 2);
            if (RadialLauncher.App.Controls.ProtonBadge.For(node, _vm.Settings, 0.9) is { } proton)
            {
                Grid.SetRow(proton, 0);
                cardGrid.Children.Add(proton);               // ProtonDB rating of Steam games
            }

            var button = new Button
            {
                Width = Math.Clamp(_vm.Settings.ClassicCardWidthPx, 110, 300),
                Height = Math.Max(Math.Clamp(_vm.Settings.ClassicCardHeightPx, 90, 260), hitSize + 60),
                Margin = new Thickness(Math.Clamp(_vm.Settings.ClassicCardSpacingPx, 0, 30)),
                IsEnabled = available,
                Opacity = available ? 1.0 : 0.45,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                Content = cardGrid
            };
            if (RadialLauncher.App.Services.GameInfoDisplay.Both(node) is { } gameTip)
                ToolTip.SetTip(button, node.Name + "\n" + gameTip + (RadialLauncher.App.Services.GameInfoDisplay.Summary(node) is { } sum ? "\n\n" + sum : string.Empty));
            button.Classes.Add("tile");
            button.BorderThickness = new Thickness(Math.Clamp(_vm.Settings.ClassicCardBorderWidthPx, 0, 5));
            button.CornerRadius = new CornerRadius(Math.Clamp(_vm.Settings.ClassicCardCornerRadiusPx, 0, 28));

            var tileIndex = _tileButtons.Count;
            button.PointerEntered += (_, _) =>
            {
                if (available && _selectedTileIndex != tileIndex)
                {
                    _selectedTileIndex = tileIndex;
                    for (var j = 0; j < _tileButtons.Count; j++)
                        _tileButtons[j].Classes.Set("selected", j == _selectedTileIndex);
                    PlayHoverSound();
                }
            };
            button.Click += (_, _) => ActivateTile(node, available);

            _tileButtons.Add(button);
            _tileNodes.Add(node);
            ItemsPanel.Children.Add(button);
        }

        if (_tileButtons.Count > 0)
            UpdateTileSelection(0, playSound: false);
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
            if (!node.KeepsMenuOpen())
                Close();
            AppLaunchRequested?.Invoke(node);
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
        {
            _tileButtons[i].Classes.Set("selected", i == _selectedTileIndex);
        }
        _tileButtons[_selectedTileIndex].BringIntoView();
        if (playSound && changed)
            PlayHoverSound();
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
        Close();
        ManageRequested?.Invoke();
    }

    private void OnSettingsClicked(object? sender, RoutedEventArgs e)
    {
        PlayClickSound();
        Close();
        SettingsRequested?.Invoke();
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
        PlayClickSound();
        Close();
    }

    private void OnDismissNoticeClicked(object? sender, RoutedEventArgs e)
    {
        FallbackNoticeBanner.IsVisible = false;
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
            Close();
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
                Close();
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

        var cols = Math.Max(1, (int)Math.Floor(Math.Max(176, ItemsPanel.Bounds.Width) / 176.0));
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
