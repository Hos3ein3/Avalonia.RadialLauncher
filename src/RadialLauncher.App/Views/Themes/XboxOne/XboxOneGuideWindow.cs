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

namespace RadialLauncher.App.Views.XboxOne;

/// <summary>What the Guide needs from the rest of the app.</summary>
public sealed class XboxOneGuideHost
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
public sealed class XboxOneGuideWindow : Window
{
    private const double PanelWidth = 640;
    private const double RowHeight = 84;
    private const double ViewportHeight = 760;
    private static readonly string[] TabNames = { "Notifications" };          // Xbox One: only the notification list (no Home / Profile tabs)

    private readonly XboxOneGuideHost _host;
    private readonly bool _motion;
    private readonly AppSettings _settings;
    private readonly Grid _design = new() { Width = XboxOneUi.DesignWidth, Height = XboxOneUi.DesignHeight };
    private readonly Border _panel = new();
    private readonly StackPanel _tabsRow = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    private readonly StackPanel _list = new() { Spacing = 6 };
    private readonly Border _viewport = new() { ClipToBounds = true, Height = ViewportHeight };
    private readonly XboxOneFocusGrid _grid = new();
    private readonly List<XboxOneFocusable> _tabItems = new();
    private readonly HashSet<Guid> _expanded = new();
    private readonly TextBlock _title;
    private readonly XboxOneHintsBar _hints = new() { Ink = Brushes.White };
    private int _tab;
    private double _scroll;
    private bool _closing;

    public int Tab => _tab;
    public int FocusedRow => _grid.Row;
    public int ItemCount { get; private set; }
    public IReadOnlyList<string> Tabs => TabNames;

    public XboxOneGuideWindow(AppSettings settings, XboxOneGuideHost host, int tab = 0)
    {
        Ps5Tokens.Use(XboxOneTokens.Theme);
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
        FontFamily = new FontFamily(XboxOneTokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        _title = XboxOneUi.Text(string.Empty, XboxOneTokens.TitleSize, FontWeight.SemiBold);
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
        _hints.Set(new XboxOneHintsBar.Hint("Select", "Enter", "FaceBottom"), new XboxOneHintsBar.Hint("Back", "Esc", "FaceRight"));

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
        _panel.Background = new SolidColorBrush(Color.FromArgb(255, 45, 45, 45));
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
        _title.Margin = new Thickness(36, 44, 0, 6);
        _title.FontSize = 48;
        _title.FontWeight = FontWeight.Normal;
        _panel.Child = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*"),
            Children =
            {
                SetRow(_title, 0),
                SetRow(new Border { Margin = new Thickness(24, 0, 24, 8), HorizontalAlignment = HorizontalAlignment.Right, Child = _tabsRow }, 1),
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

    private XboxOneFocusable MakeTab(int index)
    {
        var label = XboxOneUi.Text("Clear all", 24, FontWeight.SemiBold);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var underline = new Border { Height = 4, Background = new SolidColorBrush(XboxOneTokens.Green), Margin = new Thickness(0, 6, 0, 0) };
        var tab = XboxOneUi.Smooth(new Border
        {
            Padding = new Thickness(16, 10),
            CornerRadius = new CornerRadius(XboxOneTokens.CardRadius),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { Children = { label, underline } }
        }, _motion);
        AutomationProperties.SetName(tab, "Clear all");
        _tabsRow.Children.Add(tab);
        var item = new XboxOneFocusable { Visual = tab, Activate = () => NotificationHistory.Clear(), FocusScale = 1.03 };
        tab.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tab).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            NotificationHistory.Clear();
        };
        return item;
    }

    private void SlideIn() => XboxOneAnimation.SlideIn(_panel, -PanelWidth, 0, _motion, XboxOneTokens.Row);

    private async void CloseAnimated()
    {
        if (_closing)
            return;
        _closing = true;
        await XboxOneAnimation.SlideOutAsync(_panel, -PanelWidth, 0, _motion);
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
        _title.Text = "Notifications";
        BuildNotifications();

        _grid.Start(tabsFocus ? 0 : Math.Clamp(keepRow, 0, Math.Max(0, _grid.Rows.Count - 1)), 0);
        ApplyLooks();
    }

    private (Border Row, XboxOneFocusable Item) MakeRow(string text, string? sub, string icon, Action activate)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(new Border
        {
            Width = 48,
            Height = 48,
            Background = new SolidColorBrush(XboxOneTokens.Green),
            CornerRadius = new CornerRadius(3),
            Child = new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = 26, Height = 26, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { XboxOneUi.Text(text, XboxOneTokens.BodySize, FontWeight.SemiBold) } };
        if (sub is not null)
            words.Children.Add(XboxOneUi.Text(sub, XboxOneTokens.SmallSize - 2, color: XboxOneTokens.TextSecondary));
        line.Children.Add(words);
        var row = XboxOneUi.Smooth(new Border
        {
            Height = RowHeight,
            Padding = new Thickness(18, 0),
            CornerRadius = new CornerRadius(XboxOneTokens.CardRadius),
            Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = line
        }, _motion);
        AutomationProperties.SetName(row, text);
        var item = new XboxOneFocusable { Visual = row, Activate = activate, FocusScale = 1.0 };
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
        _list.Children.Add(XboxOneUi.Text(running.Count == 0 ? "Nothing is running" : "Quick Resume", XboxOneTokens.SmallSize, FontWeight.SemiBold, XboxOneTokens.TextSecondary));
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
            _list.Children.Add(XboxOneUi.Text("No notifications", XboxOneTokens.BodySize, color: XboxOneTokens.TextSecondary));
            return;
        }

        foreach (var n in items)                                   // newest first, one flat list like the console's
            BuildNotification(n);
    }

    /// <summary>One notification as the console lists it: a round icon, the title in bold, the message under it and the time on the right; A opens it, X dismisses it.</summary>
    private void BuildNotification(NotificationEntry n)
    {
        var (glyph, tint) = XboxOneToasts.Look(n.Kind);
        var icon = new Border
        {
            Width = 84,
            Height = 84,
            CornerRadius = new CornerRadius(42),
            Background = new SolidColorBrush(tint),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new PathIcon { Data = BuiltInIcons.GetGeometry(glyph), Width = 40, Height = 40, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        var title = XboxOneUi.Text(n.Title, 30, FontWeight.SemiBold);
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var message = XboxOneUi.Text(n.Message, 24, color: XboxOneTokens.TextSecondary);
        message.TextTrimming = TextTrimming.CharacterEllipsis;
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, message } };
        var time = XboxOneUi.Text(n.TimeLocal.Date == DateTime.Today ? n.TimeLocal.ToString("HH:mm") : n.TimeLocal.ToString("d MMM"), 20, color: XboxOneTokens.TextSecondary);
        time.VerticalAlignment = VerticalAlignment.Top;
        time.Margin = new Thickness(0, 18, 0, 0);
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 22, Margin = new Thickness(26, 0) };
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(time, 2);
        line.Children.Add(icon);
        line.Children.Add(texts);
        line.Children.Add(time);
        var id = n.Id;
        var wrapper = XboxOneUi.Smooth(new Border
        {
            Height = 128,
            Background = Brushes.Transparent,
            BorderBrush = Brushes.White,
            Cursor = new Cursor(StandardCursorType.Hand),
            Tag = n.Id,
            Child = line
        }, _motion);
        AutomationProperties.SetName(wrapper, n.Title + ". " + n.Message);
        var item = new XboxOneFocusable { Visual = wrapper, Activate = () => OpenNotification(id), FocusScale = 1.0 };
        wrapper.PointerPressed += (_, e) =>
        {
            if (e.Handled || !e.GetCurrentPoint(wrapper).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            item.Activate();
        };
        _list.Children.Add(wrapper);
        _grid.AddRow(new[] { item });
    }

    /// <summary>The popup of the selected notification (icon, title, message, time, Dismiss / Close).</summary>
    public XboxOneNotificationDialog? OpenDialog { get; private set; }

    private void OpenNotification(Guid id)
    {
        if (OpenDialog is { IsVisible: true })
            return;
        var entry = NotificationHistory.Items.FirstOrDefault(x => x.Id == id);
        if (entry is null)
            return;
        var dialog = new XboxOneNotificationDialog(_settings, entry);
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
            t.Visual.BorderThickness = new Thickness(focused ? XboxOneTokens.FocusOutline : 0);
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
                    item.Visual.BorderThickness = new Thickness(0);
                    item.Visual.Background = focused ? new SolidColorBrush(Color.Parse("#4A4A4A")) : Brushes.Transparent;
                    item.Visual.BoxShadow = default;
                }
                else if (item.Visual.Child is StackPanel { Orientation: Orientation.Horizontal })
                {
                    item.Visual.BorderBrush = Brushes.White;
                    item.Visual.BorderThickness = new Thickness(focused ? XboxOneTokens.FocusOutline : 0);
                    item.Visual.BoxShadow = default;
                    item.Visual.Background = focused ? new SolidColorBrush(XboxOneTokens.SurfaceHover) : Brushes.Transparent;
                }
                else
                {
                    item.Visual.BorderBrush = Brushes.White;
                    item.Visual.BorderThickness = new Thickness(focused ? XboxOneTokens.FocusOutline : 0);
                    item.Visual.BoxShadow = default;
                }
            }
    }

    private void ScrollToFocus()
    {
        ApplyLooks();
        if (_grid.Row == 0 || _grid.Current is not { } cur)
        {
            _list.RenderTransform = XboxOneUi.Translate(0, 0);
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
        _list.RenderTransform = XboxOneUi.Translate(0, _scroll);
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
