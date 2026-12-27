using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.XboxX;

/// <summary>What the Guide needs from the rest of the app.</summary>
public sealed class XboxXGuideHost
{
    public Action? OpenStore { get; init; }
    public Action? OpenSettings { get; init; }
    public Action? OpenAllSettings { get; init; }
    public Action? SwitchProfile { get; init; }
    public Action? AddProfile { get; init; }
    public Action? TaskManager { get; init; }
    public Action? Power { get; init; }
    /// <summary>The programs that are running (to resume them).</summary>
    public Func<IReadOnlyList<MenuNode>> Running { get; init; } = () => Array.Empty<MenuNode>();
    public Action<MenuNode>? Resume { get; init; }
    public Func<string> UserName { get; init; } = () => "Player";
}

/// <summary>
/// The Xbox Guide: a panel about 560 px wide that slides in from the left (250 ms) over a screen dimmed by 40 %, with tabs on top - Home,
/// Notifications and Profile &amp; system. Notifications is the Notification Center: grouped Today / Earlier, each item with its text and an inline
/// Dismiss; selecting an item opens its details, Clear all empties the list. LB / RB (and left / right on the tabs) switch the tab; B closes.
/// It lists <see cref="NotificationHistory"/>, so it shows every toast whichever theme displayed it.
/// </summary>
public sealed class XboxXGuideWindow : Window
{
    private const double PanelWidth = 560;
    private const double RowHeight = 84;
    private const double ViewportHeight = 760;
    // the "Home" and "Profile & system" tabs are switched off for now (their pages, BuildHome and BuildProfile, are kept below): the Guide is the notification list
    private static readonly string[] TabNames = { /* "Home", */ "Notifications" /* , "Profile & system" */ };

    private readonly XboxXGuideHost _host;
    private readonly bool _motion;
    private readonly AppSettings _settings;
    private readonly Grid _design = new() { Width = Ps5Ui.DesignWidth, Height = Ps5Ui.DesignHeight };
    private readonly Border _panel = new();
    private readonly StackPanel _tabsRow = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly StackPanel _list = new() { Spacing = 6 };
    private readonly Border _viewport = new() { ClipToBounds = true, Height = ViewportHeight };
    private readonly Ps5FocusGrid _grid = new();
    private readonly List<Ps5Focusable> _tabItems = new();
    private readonly HashSet<Guid> _expanded = new();
    private readonly TextBlock _title;
    private readonly Ps5HintsBar _hints = new() { Ink = Brushes.White };
    private int _tab;
    private double _scroll;
    private bool _closing;

    public int Tab => _tab;
    public int FocusedRow => _grid.Row;
    public int ItemCount { get; private set; }
    public IReadOnlyList<string> Tabs => TabNames;

    public XboxXGuideWindow(AppSettings settings, XboxXGuideHost host, int tab = 0)
    {
        Ps5Tokens.Use(XboxXTokens.Theme);
        _host = host;
        _settings = settings;
        _motion = !settings.ReduceAnimation;
        _ = tab;
        _tab = 0;

        Title = "RadialLauncher — Guide";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = new SolidColorBrush(Color.FromArgb(102, 0, 0, 0));           // the page behind dims by 40 %
        Topmost = true;
        ShowInTaskbar = false;
        Focusable = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily(XboxXTokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        _title = Ps5Ui.Text(string.Empty, XboxXTokens.TitleSize, FontWeight.SemiBold);
        BuildPanel();
        _design.Children.Add(_panel);
        Content = new Viewbox { Stretch = Stretch.Uniform, Child = _design };
        PointerPressed += (_, e) =>
        {
            // a click on the dimmed part closes the Guide
            if (e.GetPosition(_panel).X > PanelWidth * 1.02)
                Close();
        };

        _grid.FocusChanged += _ => ScrollToFocus();
        Rebuild(0);
        _hints.Set(new Ps5HintsBar.Hint("Select", "Enter", "FaceBottom"), new Ps5HintsBar.Hint("Tabs", "LB / RB", "LB"), new Ps5HintsBar.Hint("Back", "Esc", "FaceRight"));

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DialogOverlay.Register(this, always: true, HandleButton);
        NotificationHistory.Changed += OnHistoryChanged;
        Closed += (_, _) => NotificationHistory.Changed -= OnHistoryChanged;
        Opened += (_, _) =>
        {
            Activate();
            if (_motion)
                SlideIn();
            if (_tab == 0)
                NotificationHistory.MarkAllRead();
        };
    }

    private void BuildPanel()
    {
        _panel.Width = PanelWidth;
        _panel.HorizontalAlignment = HorizontalAlignment.Left;
        _panel.Background = new SolidColorBrush(Color.FromArgb(250, 26, 26, 26));
        _panel.BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
        _panel.BorderThickness = new Thickness(0, 0, 1, 0);

        for (var i = 0; i < TabNames.Length; i++)
            _tabItems.Add(MakeTab(i));

        _hints.HorizontalAlignment = HorizontalAlignment.Left;
        _hints.Margin = new Thickness(36, 0, 0, 28);
        _hints.VerticalAlignment = VerticalAlignment.Bottom;
        Grid.SetRowSpan(_hints, 3);
        _viewport.Child = _list;
        _viewport.Margin = new Thickness(24, 0);
        _title.Margin = new Thickness(36, 8, 0, 16);
        _panel.Child = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*"),
            Children =
            {
                new Border { Margin = new Thickness(24, 44, 24, 12), Child = _tabsRow },
                SetRow(_title, 1),
                SetRow(_viewport, 2),
                _hints
            }
        };
    }

    private static Control SetRow(Control c, int row)
    {
        Grid.SetRow(c, row);
        return c;
    }

    private Ps5Focusable MakeTab(int index)
    {
        var label = Ps5Ui.Text(TabNames[index] == "Profile & system" ? "Profile" : TabNames[index], 24, FontWeight.SemiBold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var underline = new Border { Height = 4, Background = new SolidColorBrush(XboxXTokens.BrightGreen), Margin = new Thickness(0, 6, 0, 0) };
        var tab = Ps5Ui.Smooth(new Border
        {
            Padding = new Thickness(16, 10),
            CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { Children = { label, underline } }
        }, _motion);
        AutomationProperties.SetName(tab, TabNames[index]);
        _tabsRow.Children.Add(tab);
        var item = new Ps5Focusable { Visual = tab, Activate = () => SwitchTab(index), FocusScale = 1.03 };
        tab.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tab).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            SwitchTab(index);
        };
        return item;
    }

    private void SlideIn() => XboxXAnimation.SlideIn(_panel, -PanelWidth, 0, _motion, XboxXTokens.Row);

    private async void CloseAnimated()
    {
        if (_closing)
            return;
        _closing = true;
        await XboxXAnimation.SlideOutAsync(_panel, -PanelWidth, 0, _motion);
        Close();
    }

    private void OnHistoryChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (IsVisible && _tab == 0)
            Rebuild(_grid.Row);
    });

    // ── content ──────────────────────────────────────────────────────────────

    private void SwitchTab(int index)
    {
        if (index == _tab)
            return;
        _tab = Math.Clamp(index, 0, TabNames.Length - 1);
        _scroll = 0;
        Rebuild(0, tabsFocus: true);
        if (_tab == 0)
            NotificationHistory.MarkAllRead();
    }

    private void Rebuild(int keepRow, bool tabsFocus = false)
    {
        _list.Children.Clear();
        _grid.Clear();
        _grid.AddRow(_tabItems);
        for (var i = 0; i < _tabItems.Count; i++)
        {
            var stack = (StackPanel)_tabItems[i].Visual.Child!;
            ((TextBlock)stack.Children[0]).Opacity = i == _tab ? 1 : 0.6;
            stack.Children[1].Opacity = i == _tab ? 1 : 0;
        }

        _title.Text = TabNames[_tab];
        switch (_tab)
        {
            // case 0: BuildHome(); break;
            default: BuildNotifications(); break;
            // case 2: BuildProfile(); break;
        }

        _grid.Start(tabsFocus ? 0 : Math.Clamp(keepRow, 0, Math.Max(0, _grid.Rows.Count - 1)), tabsFocus ? _tab : 0);
        ApplyLooks();
    }

    private (Border Row, Ps5Focusable Item) MakeRow(string text, string? sub, string icon, Action activate)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(new Border
        {
            Width = 48,
            Height = 48,
            Background = new SolidColorBrush(XboxXTokens.Green),
            CornerRadius = new CornerRadius(3),
            Child = new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = 26, Height = 26, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ps5Ui.Text(text, XboxXTokens.BodySize, FontWeight.SemiBold) } };
        if (sub is not null)
            words.Children.Add(Ps5Ui.Text(sub, XboxXTokens.SmallSize - 2, color: XboxXTokens.TextSecondary));
        line.Children.Add(words);
        var row = Ps5Ui.Smooth(new Border
        {
            Height = RowHeight,
            Padding = new Thickness(18, 0),
            CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = line
        }, _motion);
        AutomationProperties.SetName(row, text);
        var item = new Ps5Focusable { Visual = row, Activate = activate, FocusScale = 1.0 };
        row.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            activate();
        };
        _list.Children.Add(row);
        _grid.AddRow(new[] { item });
        return (row, item);
    }

    private void BuildHome()
    {
        void Go(Action? a) { Close(); a?.Invoke(); }
        MakeRow("Home", "Back to the dashboard", "builtin:home", Close);
        MakeRow("Store", "Games, deals and prices", "builtin:store", () => Go(_host.OpenStore));
        MakeRow("Manage", "Menu, apps and everything else", "builtin:apps", () => Go(_host.OpenAllSettings));
        var running = _host.Running();
        _list.Children.Add(Ps5Ui.Text(running.Count == 0 ? "Nothing is running" : "Quick Resume", XboxXTokens.SmallSize, FontWeight.SemiBold, XboxXTokens.TextSecondary));
        foreach (var node in running.Take(8))
        {
            var captured = node;
            MakeRow(node.Name, "Resume", "builtin:games", () => Go(() => _host.Resume?.Invoke(captured)));
        }

        ItemCount = running.Count;
    }

    private void BuildProfile()
    {
        void Go(Action? a) { Close(); a?.Invoke(); }
        MakeRow(_host.UserName(), "Switch profile", "builtin:user", () => Go(_host.SwitchProfile));
        MakeRow("Add new", "Add a profile", "builtin:user_plus", () => Go(_host.AddProfile));
        MakeRow("Settings", "Controllers, sound, network and more", "builtin:settings", () => Go(_host.OpenSettings));
        MakeRow("All settings", "The full Settings of the launcher", "builtin:settings", () => Go(_host.OpenAllSettings));
        MakeRow("Task manager", "What is using the computer", "builtin:desktop", () => Go(_host.TaskManager));
        MakeRow("Power", "Sleep, restart, shut down", "builtin:power", () => Go(_host.Power));
        ItemCount = 6;
    }

    private void BuildNotifications()
    {
        var items = NotificationHistory.Items;
        ItemCount = items.Count;
        if (items.Count == 0)
        {
            _list.Children.Add(Ps5Ui.Text("No notifications", XboxXTokens.BodySize, color: XboxXTokens.TextSecondary));
            return;
        }

        // Clear all
        MakeRow("Clear all", "Remove every notification", "ui:delete", () => { NotificationHistory.Clear(); });

        void Group(string name, IEnumerable<NotificationEntry> entries)
        {
            var list = entries.ToList();
            if (list.Count == 0)
                return;
            _list.Children.Add(Ps5Ui.Text(name, XboxXTokens.SmallSize, FontWeight.SemiBold, XboxXTokens.TextSecondary));
            foreach (var n in list)
                BuildNotification(n);
        }

        Group("Today", items.Where(n => n.TimeLocal.Date == DateTime.Today));
        Group("Earlier", items.Where(n => n.TimeLocal.Date != DateTime.Today));
    }

    /// <summary>One notification: its card; A opens its details (the full text), Dismiss is inline at the right.</summary>
    private void BuildNotification(NotificationEntry n)
    {
        var expanded = false;
        var card = XboxXToasts.BuildCard(n.Title, n.Message, n.Kind, PanelWidth - 48);
        card.Height = double.NaN;
        card.MinHeight = XboxXToasts.CardHeight;
        card.BorderThickness = new Thickness(0);
        card.Background = Brushes.Transparent;
        card.BoxShadow = default;
        if (card.Child is Grid g && g.Children.OfType<StackPanel>().FirstOrDefault() is { } texts && texts.Children.Count > 1 && texts.Children[1] is TextBlock msg)
        {
            msg.TextWrapping = expanded ? TextWrapping.Wrap : TextWrapping.NoWrap;
            msg.TextTrimming = expanded ? TextTrimming.None : TextTrimming.CharacterEllipsis;
        }

        var dismissText = Ps5Ui.Text("Dismiss", XboxXTokens.SmallSize, FontWeight.SemiBold);
        var dismiss = Ps5Ui.Smooth(new Border
        {
            Padding = new Thickness(16, 8),
            CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
            Background = new SolidColorBrush(XboxXTokens.SurfaceHover),
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 6, 0, 0),
            Child = dismissText
        }, _motion);
        AutomationProperties.SetName(dismiss, "Dismiss");
        var id = n.Id;
        var itemDismiss = new Ps5Focusable { Visual = dismiss, Activate = () => NotificationHistory.Remove(id), FocusScale = 1.04 };
        dismiss.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(dismiss).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(itemDismiss);
            NotificationHistory.Remove(id);
        };

        var time = Ps5Ui.Text(n.TimeLocal.Date == DateTime.Today ? n.TimeLocal.ToString("HH:mm") : n.TimeLocal.ToString("d MMM"), XboxXTokens.SmallSize - 2, color: XboxXTokens.TextSecondary);
        time.Margin = new Thickness(0, 6, 0, 0);
        var wrapper = Ps5Ui.Smooth(new Border
        {
            Padding = new Thickness(6),
            CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Tag = n.Id,
            Child = new StackPanel { Children = { card, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { dismiss, time } } } }
        }, _motion);
        AutomationProperties.SetName(wrapper, n.Title + ". " + n.Message);
        var itemBody = new Ps5Focusable
        {
            Visual = wrapper,
            Activate = () => OpenNotification(id),
            FocusScale = 1.0
        };
        wrapper.PointerPressed += (_, e) =>
        {
            if (e.Handled || !e.GetCurrentPoint(wrapper).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(itemBody);
            itemBody.Activate();
        };
        _list.Children.Add(wrapper);
        _grid.AddRow(new[] { itemBody, itemDismiss });
    }

    /// <summary>The popup of the selected notification (icon, title, message, time, Dismiss / Close).</summary>
    public XboxXNotificationDialog? OpenDialog { get; private set; }

    private void OpenNotification(Guid id)
    {
        if (OpenDialog is { IsVisible: true })
            return;
        var entry = NotificationHistory.Items.FirstOrDefault(x => x.Id == id);
        if (entry is null)
            return;
        var dialog = new XboxXNotificationDialog(_settings, entry);
        OpenDialog = dialog;
        dialog.Closed += (_, _) =>
        {
            OpenDialog = null;
            if (IsVisible)
                Activate();
        };
        dialog.Show();
    }

    // ── focus ────────────────────────────────────────────────────────────────

    private void ApplyLooks()
    {
        foreach (var t in _tabItems)
        {
            var focused = ReferenceEquals(t, _grid.Current);
            t.Visual.BorderThickness = new Thickness(focused ? XboxXTokens.FocusOutline : 0);
            t.Visual.BoxShadow = default;
            t.Visual.Background = Brushes.Transparent;
        }

        foreach (var row in _grid.Rows.Skip(1))
            foreach (var item in row)
            {
                var focused = ReferenceEquals(item, _grid.Current);
                if (item.Visual.Tag is Guid)
                {
                    // a notification: the card gets the frame while the body is focused, the Dismiss button while it is
                    item.Visual.BorderBrush = Brushes.White;
                    item.Visual.BorderThickness = new Thickness(focused ? XboxXTokens.FocusOutline : 0);
                    item.Visual.BoxShadow = default;
                }
                else if (item.Visual.Child is StackPanel { Orientation: Orientation.Horizontal })
                {
                    item.Visual.BorderBrush = Brushes.White;
                    item.Visual.BorderThickness = new Thickness(focused ? XboxXTokens.FocusOutline : 0);
                    item.Visual.BoxShadow = default;
                    item.Visual.Background = focused ? new SolidColorBrush(XboxXTokens.SurfaceHover) : Brushes.Transparent;
                }
                else
                {
                    item.Visual.BorderBrush = Brushes.White;
                    item.Visual.BorderThickness = new Thickness(focused ? XboxXTokens.FocusOutline : 0);
                    item.Visual.BoxShadow = default;
                }
            }
    }

    private void ScrollToFocus()
    {
        ApplyLooks();
        if (_grid.Row == 0 || _grid.Current is not { } cur)
        {
            _list.RenderTransform = Ps5Ui.Translate(0, 0);
            _scroll = 0;
            return;
        }

        var visual = cur.Visual.Parent is StackPanel ? cur.Visual : (cur.Visual.Parent as Control ?? cur.Visual);
        _list.UpdateLayout();
        var anchor = _grid.Rows[_grid.Row][0].Visual;
        var top = anchor.Bounds.Top;
        var bottom = anchor.Bounds.Bottom;
        var shown = -_scroll;
        if (top < shown + 20)
            shown = Math.Max(0, top - 30);
        else if (bottom > shown + ViewportHeight - 20)
            shown = bottom - ViewportHeight + 40;
        _scroll = -shown;
        _list.RenderTransform = Ps5Ui.Translate(0, _scroll);
        _ = visual;
    }

    // ── input ────────────────────────────────────────────────────────────────

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var handled = true;
        switch (e.Key)
        {
            case Key.Up: _grid.Move(0, -1); break;
            case Key.Down: _grid.Move(0, 1); break;
            case Key.Left: if (_grid.Row == 0) SwitchTab(_tab - 1); _grid.Move(-1, 0); break;
            case Key.Right: if (_grid.Row == 0) SwitchTab(_tab + 1); _grid.Move(1, 0); break;
            case Key.Enter or Key.Space: _grid.Activate(); break;
            case Key.PageUp or Key.Tab when e.KeyModifiers.HasFlag(KeyModifiers.Shift) || e.Key == Key.PageUp: SwitchTab(_tab - 1); break;
            case Key.PageDown or Key.Tab: SwitchTab(_tab + 1); break;
            case Key.Delete: DismissFocused(); break;
            case Key.Escape or Key.Back or Key.G or Key.F1: CloseAnimated(); break;
            default: handled = false; break;
        }

        e.Handled = handled;
    }

    private void DismissFocused()
    {
        if (_tab == 0 && _grid.Current?.Visual.Tag is Guid id)
            NotificationHistory.Remove(id);
        else if (_tab == 0 && _grid.Row > 0 && _grid.Rows[_grid.Row].Count > 1 && _grid.Rows[_grid.Row][0].Visual.Tag is Guid id2)
            NotificationHistory.Remove(id2);
    }

    private bool HandleButton(string key)
    {
        switch (key)
        {
            case "DpadUp": _grid.Move(0, -1); return true;
            case "DpadDown": _grid.Move(0, 1); return true;
            case "DpadLeft": _grid.Move(-1, 0); return true;
            case "DpadRight": _grid.Move(1, 0); return true;
            case "LB": SwitchTab(_tab - 1); return true;
            case "RB": SwitchTab(_tab + 1); return true;
            case "FaceBottom": _grid.Activate(); return true;
            case "FaceLeft": DismissFocused(); return true;
            case "FaceRight" or "Back" or "Start": CloseAnimated(); return true;
        }

        return false;
    }
}
