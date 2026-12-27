using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.PS5;

/// <summary>
/// PlayStation 5 Notification Center: a tall panel on the right over a dimmed screen, the notifications grouped Today / Earlier, each with an
/// icon, title, text and time. The focused row has a white 12 % fill; A (or the round button at the top) opens a small menu to delete it or
/// clear everything. Shows <see cref="NotificationHistory"/>, so it lists what every toast said, whichever theme showed it.
/// </summary>
public sealed class Ps5NotificationCenterWindow : Window
{
    private const double PanelWidth = 820;
    private const double RowHeight = 112;
    private const double RowGap = 12;
    private const double ViewportHeight = 800;

    private readonly bool _motion;
    private readonly Grid _design = new();
    private readonly Border _panel = new();
    private readonly StackPanel _list = new() { Spacing = RowGap };
    private readonly Border _viewport = new() { ClipToBounds = true, Height = ViewportHeight };
    private readonly Ps5FocusGrid _grid = new();
    private readonly Ps5FocusGrid _menu = new();
    private readonly Border _menuHost = new() { IsVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _empty = Ps5Ui.Text("No notifications", Ps5Tokens.BodySize + 4, color: Ps5Tokens.TextSecondary);
    private readonly List<NotificationEntry> _shown = new();
    private readonly PageHintsBar _hints = new() { Ink = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 60, 26), VerticalAlignment = VerticalAlignment.Bottom };

    private bool _menuOpen;
    private Guid? _menuTarget;

    public int ItemCount => _shown.Count;
    /// <summary>0 = the round options button, then one per notification.</summary>
    public int FocusedRow => _grid.Row;
    public bool MenuOpen => _menuOpen;

    private readonly AppSettings _settings;

    public Ps5NotificationCenterWindow(AppSettings settings)
    {
        Ps5Tokens.Use(ThemeTokens.PlayStation5);
        _settings = settings;
        _motion = !settings.ReduceAnimation;
        Title = "RadialLauncher — notifications";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));          // the page behind stays visible, dimmed
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        FontFamily = new FontFamily(Ps5Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        BuildPanel();
        _design.Width = Ps5Ui.DesignWidth;
        _design.Height = Ps5Ui.DesignHeight;
        _design.Children.Add(_panel);
        _design.Children.Add(_menuHost);
        Content = new Viewbox { Stretch = Stretch.Uniform, Child = _design };

        Rebuild(0);
        _hints.Set(new PageHintsBar.Hint("Move", "↑ ↓", "Dpad"), new PageHintsBar.Hint("Options", "Enter", "FaceBottom"), new PageHintsBar.Hint("Delete", "Delete", "FaceLeft"), new PageHintsBar.Hint("Close", "Esc", "FaceRight"));

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DialogOverlay.Register(this, always: true, HandleButton);
        NotificationHistory.Changed += OnHistoryChanged;
        Closed += (_, _) => NotificationHistory.Changed -= OnHistoryChanged;
        Opened += (_, _) =>
        {
            Activate();
            if (_motion)
                SlideIn();
            NotificationHistory.MarkAllRead();
        };
    }

    private void OnHistoryChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (IsVisible)
            Rebuild(_grid.Row);
    });

    private void SlideIn() => Ps5Animation.SlideIn(_panel, PanelWidth * 0.18, 0, _motion);

    private void BuildPanel()
    {
        var title = Ps5Ui.Text("Notifications", 48, FontWeight.SemiBold);
        title.VerticalAlignment = VerticalAlignment.Center;
        var options = RoundButton("ui:more_vert", "Options");
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(48, 52, 48, 20) };
        Grid.SetColumn(options.Visual, 1);
        header.Children.Add(title);
        header.Children.Add(options.Visual);
        _optionsButton = options;

        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.VerticalAlignment = VerticalAlignment.Top;
        _empty.Margin = new Thickness(0, 120, 0, 0);
        _viewport.Child = _list;
        _viewport.Margin = new Thickness(36, 0, 36, 0);
        var body = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(_viewport, 1);
        body.Children.Add(header);
        body.Children.Add(_viewport);
        body.Children.Add(_empty);
        Grid.SetRow(_empty, 1);

        _panel.Width = PanelWidth;
        _panel.HorizontalAlignment = HorizontalAlignment.Right;
        _panel.CornerRadius = new CornerRadius(32, 0, 0, 32);
        _panel.Background = new SolidColorBrush(Color.FromArgb(246, 16, 20, 36));
        _panel.BorderBrush = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255));
        _panel.BorderThickness = new Thickness(1, 0, 0, 0);
        _panel.Child = new Grid { Children = { body, _hints } };
    }

    private Ps5Focusable? _optionsButton;

    private Ps5Focusable RoundButton(string icon, string name)
    {
        var b = Ps5Ui.Smooth(new Border
        {
            Width = 64,
            Height = 64,
            CornerRadius = new CornerRadius(32),
            Background = new SolidColorBrush(Ps5Tokens.Surface),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = 32, Height = 32, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        }, _motion);
        AutomationProperties.SetName(b, name);
        var item = new Ps5Focusable { Visual = b, Activate = () => OpenMenu(null), FocusScale = 1.1 };
        b.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            OpenMenu(null);
        };
        return item;
    }

    // ── list ─────────────────────────────────────────────────────────────────

    private void Rebuild(int keepRow)
    {
        _shown.Clear();
        _shown.AddRange(NotificationHistory.Items);
        _list.Children.Clear();
        _grid.Clear();
        _grid.AddRow(new[] { _optionsButton! });

        var today = _shown.Where(n => n.TimeLocal.Date == DateTime.Today).ToList();
        var earlier = _shown.Where(n => n.TimeLocal.Date != DateTime.Today).ToList();
        void Group(string name, List<NotificationEntry> items)
        {
            if (items.Count == 0)
                return;
            _list.Children.Add(Ps5Ui.Text(name, 28, FontWeight.SemiBold, Ps5Tokens.TextSecondary));
            foreach (var n in items)
            {
                var row = BuildRow(n);
                _list.Children.Add(row.Visual);
                _grid.AddRow(new[] { row });
            }
        }

        Group("Today", today);
        Group("Earlier", earlier);
        _empty.IsVisible = _shown.Count == 0;
        _grid.Start(Math.Clamp(keepRow, 0, Math.Max(0, _grid.Rows.Count - 1)));
        _grid.FocusChanged -= OnFocusChanged;
        _grid.FocusChanged += OnFocusChanged;
        OnFocusChanged(_grid.Current);
    }

    private Ps5Focusable BuildRow(NotificationEntry n)
    {
        var card = Ps5Toasts.BuildCard(n.Title, n.Message, n.Kind);
        // the same icon and texts as the toast, laid out wide, with the time on the right
        var time = Ps5Ui.Text(n.TimeLocal.Date == DateTime.Today ? n.TimeLocal.ToString("HH:mm") : n.TimeLocal.ToString("d MMM"), 24, color: Ps5Tokens.TextSecondary);
        time.VerticalAlignment = VerticalAlignment.Center;
        var inner = card.Child as Grid;
        card.Child = null;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(24, 0) };
        if (inner is not null)
            row.Children.Add(inner);
        Grid.SetColumn(time, 1);
        row.Children.Add(time);
        var visual = Ps5Ui.Smooth(new Border
        {
            Height = RowHeight,
            CornerRadius = new CornerRadius(Ps5Tokens.CardRadius),
            Background = n.Read ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)),
            Cursor = new Cursor(StandardCursorType.Hand),
            Tag = n.Id,
            Child = row
        }, _motion);
        AutomationProperties.SetName(visual, n.Title + ". " + n.Message);
        var item = new Ps5Focusable { Visual = visual, Activate = () => OpenNotification(n.Id), FocusScale = 1.0 };
        visual.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(visual).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            OpenNotification(n.Id);
        };
        return item;
    }

    private void OnFocusChanged(Ps5Focusable? current)
    {
        // the focused row gets the white 12 % fill instead of the outline; the round button keeps the outline
        foreach (var row in _grid.Rows.Skip(1))
            if (row[0].Visual is Border b)
            {
                var focused = ReferenceEquals(row[0], current);
                b.BorderThickness = new Thickness(0);
                b.BoxShadow = default;
                b.Background = focused ? new SolidColorBrush(Ps5Tokens.SurfaceFocus) : Brushes.Transparent;
            }

        if (current is null || ReferenceEquals(current, _optionsButton))
        {
            _list.RenderTransform = Ps5Ui.Translate(0, 0);
            return;
        }

        // keep the focused row inside the viewport
        _list.UpdateLayout();
        var top = current.Visual.Bounds.Top;
        var bottom = current.Visual.Bounds.Bottom;
        var offset = -(_list.RenderTransform is Avalonia.Media.Transformation.TransformOperations ? _scroll : 0);
        var shown = -offset;
        if (top < shown + 40)
            shown = Math.Max(0, top - 60);
        else if (bottom > shown + ViewportHeight - 20)
            shown = bottom - ViewportHeight + 40;
        _scroll = -shown;
        _list.RenderTransform = Ps5Ui.Translate(0, _scroll);
    }

    private double _scroll;

    /// <summary>The notification's own popup: icon, title, message, time, Dismiss and Close.</summary>
    public Ps5NotificationDialog? OpenDialog { get; private set; }

    private void OpenNotification(Guid id)
    {
        if (_menuOpen || OpenDialog is { IsVisible: true })
            return;
        var entry = NotificationHistory.Items.FirstOrDefault(x => x.Id == id);
        if (entry is null)
            return;
        NotificationHistory.MarkAllRead();
        var dialog = new Ps5NotificationDialog(_settings, entry);
        OpenDialog = dialog;
        dialog.Closed += (_, _) =>
        {
            OpenDialog = null;
            if (IsVisible)
                Activate();
        };
        dialog.Show();
    }

    // ── options menu: delete this / clear all / cancel ────────────────────────

    private void OpenMenu(Guid? target)
    {
        if (_menuOpen)
            return;
        _menuOpen = true;
        _menuTarget = target;
        _menu.Clear();

        Ps5Focusable Item(string text, Action act, bool danger = false)
        {
            var pill = Ps5Ui.Smooth(Ps5Ui.Pill(text, primary: false, width: 420), _motion);
            if (danger)
                pill.Background = new SolidColorBrush(Color.FromArgb(120, 229, 57, 63));
            var f = new Ps5Focusable { Visual = pill, Activate = act, FocusScale = 1.05 };
            pill.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(pill).Properties.IsLeftButtonPressed)
                    return;
                _menu.FocusTo(f);
                act();
            };
            return f;
        }

        var stack = new StackPanel { Spacing = 16 };
        stack.Children.Add(Ps5Ui.Text(target is null ? "Notifications" : "Notification", 36, FontWeight.SemiBold));
        var rows = new List<Ps5Focusable>();
        if (target is { } id)
            rows.Add(Item("Delete", () => { NotificationHistory.Remove(id); CloseMenu(); }));
        rows.Add(Item("Clear all", () => { NotificationHistory.Clear(); CloseMenu(); }, danger: true));
        rows.Add(Item("Cancel", CloseMenu));
        foreach (var r in rows)
        {
            stack.Children.Add(r.Visual);
            _menu.AddRow(new[] { r });
        }

        _menuHost.Child = Ps5Ui.Glass(stack, 28, width: 520, fillAlpha: 0.0).WithPadding(new Thickness(50, 40));
        ((Border)_menuHost.Child).Background = new SolidColorBrush(Color.FromArgb(250, 26, 31, 52));
        ((Border)_menuHost.Child).BorderBrush = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255));
        ((Border)_menuHost.Child).BorderThickness = new Thickness(1);
        _menuHost.IsVisible = true;
        _menu.Start(0);
        if (_motion)
        {
            _menuHost.RenderTransformOrigin = RelativePoint.Center;
            _menuHost.RenderTransform = Ps5Ui.Scale(0.94);
            _menuHost.Opacity = 0;
            Dispatcher.UIThread.Post(() =>
            {
                _menuHost.Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(200) },
                    new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(200) }
                };
                _menuHost.Opacity = 1;
                _menuHost.RenderTransform = Ps5Ui.Scale(1);
            }, DispatcherPriority.Render);
        }
    }

    private void CloseMenu()
    {
        _menuOpen = false;
        _menuHost.IsVisible = false;
        _menuHost.Child = null;
        _menuTarget = null;
    }

    // ── input ────────────────────────────────────────────────────────────────

    private void Delete()
    {
        if (_menuOpen || _grid.Row == 0 || _grid.Current?.Visual.Tag is not Guid id)
            return;
        NotificationHistory.Remove(id);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var handled = true;
        var g = _menuOpen ? _menu : _grid;
        switch (e.Key)
        {
            case Key.Up: g.Move(0, -1); break;
            case Key.Down: g.Move(0, 1); break;
            case Key.Left or Key.Right: break;
            case Key.Enter or Key.Space: g.Activate(); break;
            case Key.Delete: Delete(); break;
            case Key.Escape or Key.Back:
                if (_menuOpen) CloseMenu(); else Close();
                break;
            default: handled = false; break;
        }

        e.Handled = handled;
    }

    private bool HandleButton(string key)
    {
        var g = _menuOpen ? _menu : _grid;
        switch (key)
        {
            case "DpadUp": g.Move(0, -1); return true;
            case "DpadDown": g.Move(0, 1); return true;
            case "DpadLeft" or "DpadRight": return true;
            case "FaceBottom": g.Activate(); return true;
            case "FaceLeft": Delete(); return true;
            case "FaceTop" when !_menuOpen: OpenMenu(null); return true;
            case "FaceRight" or "Back" or "Start":
                if (_menuOpen) CloseMenu(); else Close();
                return true;
        }

        return false;
    }
}
