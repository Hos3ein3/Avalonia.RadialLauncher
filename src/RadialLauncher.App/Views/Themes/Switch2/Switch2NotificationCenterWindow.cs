using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views.PS5;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// The Switch 2 Notifications screen: the whole blue screen, "Notifications" top left over a thin line, and under it one row per
/// notification - a square picture on the left (the kind of notification on navy), the title and the text, the date at the right - the chosen row
/// framed in white. X opens a notification (its popup), Triangle deletes it, Options opens the Options menu (Delete all, Close) that slides in from
/// the right (300 px), Circle goes back. It lists <see cref="NotificationHistory"/>, so it shows every toast whichever theme displayed it.
/// </summary>
public sealed class Switch2NotificationCenterWindow : Window
{
    // the theme (light / dark) must be chosen before the fields below are built: they read its colours
    private readonly bool _themed = Switch2Tokens.Prepare();

    private const double RowHeight = 108;
    private const double SheetWidth = 760;
    private const double ListLeft = 1920 - SheetWidth + 30;
    private const double ViewportHeight = 800;

    private readonly AppSettings _settings;
    private readonly bool _motion;
    private readonly Grid _design = new() { Width = Switch2Ui.DesignWidth, Height = Switch2Ui.DesignHeight };
    private readonly StackPanel _list = new() { Spacing = 6 };
    private readonly Border _viewport = new() { ClipToBounds = true, Height = ViewportHeight };
    private readonly Switch2FocusGrid _grid = new();
    private readonly Switch2FocusGrid _menu = new();
    private readonly Border _menuPanel = new() { Width = 340, HorizontalAlignment = HorizontalAlignment.Right, IsVisible = false };
    private readonly Switch2HintsBar _hints = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 90, 30) };
    private double _scroll;
    private bool _menuOpen;

    public int ItemCount { get; private set; }
    public int FocusedRow => _grid.Row;
    public bool MenuOpen => _menuOpen;
    /// <summary>The popup of the selected notification (icon, title, message, time, Dismiss / Close).</summary>
    public Switch2NotificationDialog? OpenDialog { get; private set; }

    public Switch2NotificationCenterWindow(AppSettings settings)
    {
        Switch2Tokens.Apply(settings);
        _settings = settings;
        _motion = !settings.ReduceAnimation;

        Title = "RadialLauncher — Notifications";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Background = new SolidColorBrush(ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch2).Top);
        Topmost = true;
        ShowInTaskbar = false;
        Focusable = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily(Switch2Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        // a sheet from the right edge over a dimmed page: the title, "Clear all", then the list grouped into Today / Earlier
        var title = Switch2Ui.Text("Notifications", 44, FontWeight.SemiBold);
        title.Margin = new Thickness(1920 - SheetWidth + 50, 56, 0, 0);
        title.VerticalAlignment = VerticalAlignment.Top;
        title.HorizontalAlignment = HorizontalAlignment.Left;
        var scrim = new Border { Background = new SolidColorBrush(Color.FromArgb(Switch2Tokens.Light ? (byte)36 : (byte)90, 0, 0, 0)), IsHitTestVisible = false };
        var panel = new Border
        {
            Width = SheetWidth, Height = 1080, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
            CornerRadius = new CornerRadius(30, 0, 0, 30),
            Background = new SolidColorBrush(Switch2Tokens.Light ? Color.Parse("#F7F7F9") : Color.Parse("#26262E")),
            BoxShadow = new BoxShadows(new BoxShadow { Blur = 40, OffsetX = -6, Color = Color.FromArgb(120, 0, 0, 0) })
        };
        var line = new Border { Height = 2, Margin = new Thickness(1920 - SheetWidth + 40, 130, 40, 0), VerticalAlignment = VerticalAlignment.Top, Background = new SolidColorBrush(Switch2Tokens.Ink(60)), IsHitTestVisible = false };
        _viewport.Child = _list;
        _viewport.Margin = new Thickness(ListLeft, 160, 0, 0);
        _viewport.Width = SheetWidth - 60;
        _viewport.HorizontalAlignment = HorizontalAlignment.Left;
        _viewport.VerticalAlignment = VerticalAlignment.Top;
        var bottomLine = new Border { Height = 0, IsHitTestVisible = false };
        _hints.Set(new Switch2HintsBar.Hint("Select", "Enter", "FaceBottom"), new Switch2HintsBar.Hint("Back", "Esc", "FaceRight"), new Switch2HintsBar.Hint("Delete", "Delete", "FaceLeft"), new Switch2HintsBar.Hint("Options", "F2", "Start"));
        _hints.HorizontalAlignment = HorizontalAlignment.Left;
        _hints.Margin = new Thickness(1920 - SheetWidth + 50, 0, 0, 24);
        _design.Children.Add(scrim);
        BuildMenu();
        _design.Children.Add(panel);
        _design.Children.Add(title);
        _design.Children.Add(line);
        _design.Children.Add(_viewport);
        _design.Children.Add(bottomLine);
        _design.Children.Add(_hints);
        _design.Children.Add(_menuPanel);
        Content = Switch2Ui.Shell(_design, ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch2).Top, ProfilePalette.For(settings, MenuStyleMode.NintendoSwitch2).Bottom);

        _grid.FocusChanged += _ => OnFocus();
        Rebuild(0);

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DialogOverlay.Register(this, always: true, HandleButton);
        NotificationHistory.Changed += OnHistoryChanged;
        Closed += (_, _) => NotificationHistory.Changed -= OnHistoryChanged;
        Opened += (_, _) =>
        {
            Activate();
            Switch2Animation.SlideIn(_viewport, 0, 40, _motion);
            NotificationHistory.MarkAllRead();
        };
    }

    private void OnHistoryChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (IsVisible)
            Rebuild(_grid.Row);
    });

    // ── list ─────────────────────────────────────────────────────────────────

    private void Rebuild(int keepRow)
    {
        _list.Children.Clear();
        _grid.Clear();
        var items = NotificationHistory.Items;
        ItemCount = items.Count;
        if (items.Count == 0)
        {
            var none = Switch2Ui.Text("There are no notifications.", 32, color: Switch2Tokens.TextSecondary);
            none.Margin = new Thickness(12, 40, 0, 0);
            _list.Children.Add(none);
            return;
        }

        string? group = null;
        foreach (var n in items)
        {
            var g = n.TimeLocal.Date == DateTime.Today ? "Today" : "Earlier";
            if (g != group)
            {
                group = g;
                var header = Switch2Ui.Text(g, 24, FontWeight.SemiBold, Switch2Tokens.TextSecondary);
                header.Margin = new Thickness(8, _list.Children.Count == 0 ? 6 : 22, 0, 4);
                _list.Children.Add(header);
            }

            _list.Children.Add(BuildRow(n));
        }

        _grid.Start(Math.Clamp(keepRow, 0, Math.Max(0, _grid.Rows.Count - 1)), 0);
    }

    private Control BuildRow(NotificationEntry n)
    {
        var (glyph, tint) = Switch2Toasts.Look(n.Kind);
        var picture = new Border
        {
            Width = RowHeight - 34,
            Height = RowHeight - 34,
            CornerRadius = new CornerRadius(RowHeight),
            Background = new SolidColorBrush(tint),
            Child = new PathIcon { Data = BuiltInIcons.GetGeometry(glyph), Width = 36, Height = 36, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        var title = Switch2Ui.Text(n.Title, 28, FontWeight.SemiBold);
        var message = Switch2Ui.Text(n.Message, 22, color: Switch2Tokens.TextSecondary);
        var date = Switch2Ui.Text(n.TimeLocal.Date == DateTime.Today ? n.TimeLocal.ToString("HH:mm") : n.TimeLocal.ToString("dd/MM/yyyy"), 22, color: Switch2Tokens.TextSecondary);
        date.VerticalAlignment = VerticalAlignment.Center;
        date.Margin = new Thickness(0, 0, 24, 0);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { title, message } };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 22, Margin = new Thickness(18, 10) };
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(date, 2);
        row.Children.Add(picture);
        row.Children.Add(texts);
        row.Children.Add(date);
        var id = n.Id;
        var visual = Switch2Ui.Smooth(new Border { Height = RowHeight, CornerRadius = new CornerRadius(18), Background = Brushes.Transparent, BorderBrush = Brushes.White, Cursor = new Cursor(StandardCursorType.Hand), Tag = n.Id, Child = row }, _motion);
        AutomationProperties.SetName(visual, n.Title + ". " + n.Message);
        var item = new Switch2Focusable { Visual = visual, Activate = () => OpenNotification(id), FocusScale = 1.0 };
        visual.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(visual).Properties.IsLeftButtonPressed)
                return;
            _grid.FocusTo(item);
            OpenNotification(id);
        };
        _grid.AddRow(new[] { item });
        return visual;
    }

    private void OnFocus()
    {
        // the chosen row: a cyan frame on a lifted card; the others lie flat
        foreach (var row in _grid.Rows)
        {
            var focused = ReferenceEquals(row[0], _grid.Current);
            row[0].Visual.BorderThickness = new Thickness(focused ? 4 : 0);
            row[0].Visual.BorderBrush = new SolidColorBrush(Switch2Tokens.Cyan);
            row[0].Visual.Background = focused ? new SolidColorBrush(Switch2Tokens.Light ? Colors.White : Color.Parse("#34343F")) : Brushes.Transparent;
            row[0].Visual.BoxShadow = focused ? new BoxShadows(new BoxShadow { Blur = 22, Color = Color.FromArgb(110, 0, 195, 227) }) : default;
            row[0].Visual.CornerRadius = new CornerRadius(18);
        }

        if (_grid.Current is not { } cur)
            return;
        _list.UpdateLayout();
        var top = cur.Visual.Bounds.Top;
        var bottom = cur.Visual.Bounds.Bottom;
        var shown = -_scroll;
        if (top < shown + 6)
            shown = Math.Max(0, top - 6);
        else if (bottom > shown + ViewportHeight - 6)
            shown = bottom - ViewportHeight + 12;
        _scroll = -shown;
        _list.RenderTransform = Switch2Ui.Translate(0, _scroll);
    }

    // ── a notification, the Options menu ─────────────────────────────────────

    private void OpenNotification(Guid id)
    {
        if (_menuOpen || OpenDialog is { IsVisible: true })
            return;
        var entry = NotificationHistory.Items.FirstOrDefault(x => x.Id == id);
        if (entry is null)
            return;
        var dialog = new Switch2NotificationDialog(_settings, entry);
        OpenDialog = dialog;
        dialog.Closed += (_, _) =>
        {
            OpenDialog = null;
            if (IsVisible)
                Activate();
        };
        dialog.Show();
    }

    private void BuildMenu()
    {
        var stack = new StackPanel { Spacing = 0, Margin = new Thickness(0, 200, 0, 0) };
        stack.Children.Add(Switch2Ui.Text("Options", 36, FontWeight.SemiBold));
        Switch2Focusable Item(string text, Action act)
        {
            var visual = Switch2Ui.Smooth(new Border { Height = 76, Padding = new Thickness(24, 0), BorderBrush = Brushes.White, CornerRadius = new CornerRadius(16), Child = Switch2Ui.Text(text, 28) }, _motion);
            ((TextBlock)visual.Child!).VerticalAlignment = VerticalAlignment.Center;
            var f = new Switch2Focusable { Visual = visual, Activate = act, FocusScale = 1.0 };
            visual.PointerPressed += (_, e) => { if (e.GetCurrentPoint(visual).Properties.IsLeftButtonPressed) { _menu.FocusTo(f); act(); } };
            stack.Children.Add(visual);
            _menu.AddRow(new[] { f });
            return f;
        }

        Item("Delete", () => { DeleteFocused(); CloseMenu(); });
        Item("Delete All", () => { NotificationHistory.Clear(); CloseMenu(); });
        Item("Close", CloseMenu);
        _menu.FocusChanged += cur =>
        {
            foreach (var row in _menu.Rows)
                { row[0].Visual.Background = ReferenceEquals(row[0], cur) ? Switch2Ui.AccentFill() : Brushes.Transparent; if (row[0].Visual.Child is TextBlock t) t.Foreground = new SolidColorBrush(ReferenceEquals(row[0], cur) ? Switch2Ui.OnAccent : Switch2Tokens.TextPrimary); }
        };
        _menuPanel.Background = new SolidColorBrush(Switch2Tokens.Light ? Colors.White : Color.Parse("#2E2E38"));
        _menuPanel.CornerRadius = new CornerRadius(24, 0, 0, 24);
        _menuPanel.BoxShadow = new BoxShadows(new BoxShadow { Blur = 30, OffsetX = -4, Color = Color.FromArgb(120, 0, 0, 0) });
        _menuPanel.Child = stack;
        _menuPanel.Padding = new Thickness(26, 0);
    }

    private void OpenMenu()
    {
        if (_menuOpen)
            return;
        _menuOpen = true;
        _menuPanel.IsVisible = true;
        _menu.Start(0);
        Switch2Animation.SlideIn(_menuPanel, 300, 0, _motion);
    }

    private void CloseMenu()
    {
        _menuOpen = false;
        _menuPanel.IsVisible = false;
    }

    private void DeleteFocused()
    {
        if (_grid.Current?.Visual.Tag is Guid id)
            NotificationHistory.Remove(id);
    }

    // ── input ────────────────────────────────────────────────────────────────

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var handled = true;
        if (_menuOpen)
        {
            switch (e.Key)
            {
                case Key.Up: _menu.Move(0, -1); break;
                case Key.Down: _menu.Move(0, 1); break;
                case Key.Enter or Key.Space: _menu.Activate(); break;
                case Key.Escape or Key.Back or Key.F2: CloseMenu(); break;
                default: handled = false; break;
            }

            e.Handled = handled;
            return;
        }

        switch (e.Key)
        {
            case Key.Up: _grid.Move(0, -1); break;
            case Key.Down: _grid.Move(0, 1); break;
            case Key.Enter or Key.Space: _grid.Activate(); break;
            case Key.Delete: DeleteFocused(); break;
            case Key.F2 or Key.Apps: OpenMenu(); break;
            case Key.Escape or Key.Back: Close(); break;
            default: handled = false; break;
        }

        e.Handled = handled;
    }

    private bool HandleButton(string key)
    {
        if (_menuOpen)
        {
            switch (key)
            {
                case "DpadUp": _menu.Move(0, -1); return true;
                case "DpadDown": _menu.Move(0, 1); return true;
                case "FaceBottom": _menu.Activate(); return true;
                case "FaceRight" or "Back" or "Start": CloseMenu(); return true;
            }

            return true;
        }

        switch (key)
        {
            case "DpadUp": _grid.Move(0, -1); return true;
            case "DpadDown": _grid.Move(0, 1); return true;
            case "FaceBottom": _grid.Activate(); return true;
            case "FaceLeft" or "FaceTop": DeleteFocused(); return true;
            case "Start": OpenMenu(); return true;
            case "FaceRight" or "Back": Close(); return true;
        }

        return false;
    }
}
