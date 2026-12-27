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

namespace RadialLauncher.App.Views.Xbox360;

/// <summary>
/// The Xbox 360 Notifications screen: the whole blue screen, "Notifications" top left over a thin line, and under it one row per
/// notification - a square picture on the left (the kind of notification on navy), the title and the text, the date at the right - the chosen row
/// framed in white. X opens a notification (its popup), Triangle deletes it, Options opens the Options menu (Delete all, Close) that slides in from
/// the right (300 px), Circle goes back. It lists <see cref="NotificationHistory"/>, so it shows every toast whichever theme displayed it.
/// </summary>
public sealed class Xbox360NotificationCenterWindow : Window
{
    private const double RowHeight = 110;
    private const double ListLeft = 330;
    private const double ViewportHeight = 680;

    private readonly AppSettings _settings;
    private readonly bool _motion;
    private readonly Grid _design = new() { Width = Xbox360Ui.DesignWidth, Height = Xbox360Ui.DesignHeight };
    private readonly StackPanel _list = new() { Spacing = 6 };
    private readonly Border _viewport = new() { ClipToBounds = true, Height = ViewportHeight };
    private readonly Xbox360FocusGrid _grid = new();
    private readonly Xbox360FocusGrid _menu = new();
    private readonly Border _menuPanel = new() { Width = 340, HorizontalAlignment = HorizontalAlignment.Right, IsVisible = false };
    private readonly Xbox360HintsBar _hints = new() { Ink = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(150, 0, 0, 34) };
    private double _scroll;
    private bool _menuOpen;

    public int ItemCount { get; private set; }
    public int FocusedRow => _grid.Row;
    public bool MenuOpen => _menuOpen;
    /// <summary>The popup of the selected notification (icon, title, message, time, Dismiss / Close).</summary>
    public Xbox360NotificationDialog? OpenDialog { get; private set; }

    public Xbox360NotificationCenterWindow(AppSettings settings)
    {
        Ps5Tokens.Use(Xbox360Tokens.Theme);
        _settings = settings;
        _motion = !settings.ReduceAnimation;

        Title = "RadialLauncher — Notifications";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Background = new SolidColorBrush(ProfilePalette.For(settings, MenuStyleMode.Xbox360).Top);
        Topmost = true;
        ShowInTaskbar = false;
        Focusable = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily(Xbox360Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        var title = Xbox360Ui.Text("Notifications", 60, FontWeight.Light);
        title.Margin = new Thickness(150, 70, 0, 0);
        title.VerticalAlignment = VerticalAlignment.Top;
        title.HorizontalAlignment = HorizontalAlignment.Left;
        // the slate panel of the 360 with the list inside it
        var panel = new Border { Width = 1320, Height = 740, Margin = new Thickness(300, 180, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(240, 43, 58, 71)), IsHitTestVisible = false };
        var line = new Border { Height = 0, IsHitTestVisible = false };
        _viewport.Child = _list;
        _viewport.Margin = new Thickness(ListLeft, 210, 0, 0);
        _viewport.Width = 1260;
        _viewport.HorizontalAlignment = HorizontalAlignment.Left;
        _viewport.VerticalAlignment = VerticalAlignment.Top;
        var bottomLine = new Border { Height = 0, IsHitTestVisible = false };
        _hints.Set(new Xbox360HintsBar.Hint("Select", "Enter", "FaceBottom"), new Xbox360HintsBar.Hint("Back", "Esc", "FaceRight"), new Xbox360HintsBar.Hint("Delete", "Delete", "FaceLeft"), new Xbox360HintsBar.Hint("Options", "F2", "Start"));
        BuildMenu();
        _design.Children.Add(title);
        _design.Children.Add(panel);
        _design.Children.Add(line);
        _design.Children.Add(_viewport);
        _design.Children.Add(bottomLine);
        _design.Children.Add(_hints);
        _design.Children.Add(_menuPanel);
        Content = Xbox360Ui.Shell(_design, ProfilePalette.For(settings, MenuStyleMode.Xbox360).Top, ProfilePalette.For(settings, MenuStyleMode.Xbox360).Bottom);

        _grid.FocusChanged += _ => OnFocus();
        Rebuild(0);

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DialogOverlay.Register(this, always: true, HandleButton);
        NotificationHistory.Changed += OnHistoryChanged;
        Closed += (_, _) => NotificationHistory.Changed -= OnHistoryChanged;
        Opened += (_, _) =>
        {
            Activate();
            Xbox360Animation.SlideIn(_viewport, 0, 40, _motion);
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
            var none = Xbox360Ui.Text("There are no notifications.", 32, color: Xbox360Tokens.TextSecondary);
            none.Margin = new Thickness(12, 40, 0, 0);
            _list.Children.Add(none);
            return;
        }

        foreach (var n in items)
            _list.Children.Add(BuildRow(n));
        _grid.Start(Math.Clamp(keepRow, 0, Math.Max(0, _grid.Rows.Count - 1)), 0);
    }

    private Control BuildRow(NotificationEntry n)
    {
        var (glyph, tint) = Xbox360Toasts.Look(n.Kind);
        var picture = new Border
        {
            Width = RowHeight - 26,
            Height = RowHeight - 26,
            CornerRadius = new CornerRadius(RowHeight),
            Background = new RadialGradientBrush { GradientStops = { new GradientStop(Color.Parse("#DDF2B8"), 0), new GradientStop(Color.Parse("#8DC63F"), 0.55), new GradientStop(Color.Parse("#2F7A18"), 1) } },
            Child = new PathIcon { Data = BuiltInIcons.GetGeometry(glyph), Width = 44, Height = 44, Foreground = tint == Xbox360Tokens.Green ? Brushes.White : new SolidColorBrush(tint), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        var title = Xbox360Ui.Text(n.Title, 32, FontWeight.SemiBold);
        var message = Xbox360Ui.Text(n.Message, 24, opacity: 0.9);
        var date = Xbox360Ui.Text(n.TimeLocal.Date == DateTime.Today ? n.TimeLocal.ToString("HH:mm") : n.TimeLocal.ToString("dd/MM/yyyy"), 24);
        date.VerticalAlignment = VerticalAlignment.Center;
        date.Margin = new Thickness(0, 0, 24, 0);
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { title, message } };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 26, Margin = new Thickness(10) };
        Grid.SetColumn(texts, 1);
        Grid.SetColumn(date, 2);
        row.Children.Add(picture);
        row.Children.Add(texts);
        row.Children.Add(date);
        var id = n.Id;
        var visual = Xbox360Ui.Smooth(new Border { Height = RowHeight, Background = Brushes.Transparent, BorderBrush = Brushes.White, Cursor = new Cursor(StandardCursorType.Hand), Tag = n.Id, Child = row }, _motion);
        AutomationProperties.SetName(visual, n.Title + ". " + n.Message);
        var item = new Xbox360Focusable { Visual = visual, Activate = () => OpenNotification(id), FocusScale = 1.0 };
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
        // the chosen row is the glossy green bar; the others have a thin divider under them
        foreach (var row in _grid.Rows)
        {
            var focused = ReferenceEquals(row[0], _grid.Current);
            row[0].Visual.BorderThickness = new Thickness(0, 0, 0, focused ? 0 : 1);
            row[0].Visual.BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
            row[0].Visual.Background = focused ? Xbox360Ui.Glossy("#A9DA5E", "#8DC63F", "#3C8E1E", "#58AA2A") : Brushes.Transparent;
            row[0].Visual.CornerRadius = new CornerRadius(focused ? 8 : 0);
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
        _list.RenderTransform = Xbox360Ui.Translate(0, _scroll);
    }

    // ── a notification, the Options menu ─────────────────────────────────────

    private void OpenNotification(Guid id)
    {
        if (_menuOpen || OpenDialog is { IsVisible: true })
            return;
        var entry = NotificationHistory.Items.FirstOrDefault(x => x.Id == id);
        if (entry is null)
            return;
        var dialog = new Xbox360NotificationDialog(_settings, entry);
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
        stack.Children.Add(Xbox360Ui.Text("Options", 36, FontWeight.Light));
        Xbox360Focusable Item(string text, Action act)
        {
            var visual = Xbox360Ui.Smooth(new Border { Height = 76, Padding = new Thickness(24, 0), BorderBrush = Brushes.White, CornerRadius = new CornerRadius(8), Child = Xbox360Ui.Text(text, 28) }, _motion);
            ((TextBlock)visual.Child!).VerticalAlignment = VerticalAlignment.Center;
            var f = new Xbox360Focusable { Visual = visual, Activate = act, FocusScale = 1.0 };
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
                row[0].Visual.Background = ReferenceEquals(row[0], cur) ? Xbox360Ui.Glossy("#A9DA5E", "#8DC63F", "#3C8E1E", "#58AA2A") : Brushes.Transparent;
        };
        _menuPanel.Background = new SolidColorBrush(Color.FromArgb(250, 43, 58, 71));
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
        Xbox360Animation.SlideIn(_menuPanel, 300, 0, _motion);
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
