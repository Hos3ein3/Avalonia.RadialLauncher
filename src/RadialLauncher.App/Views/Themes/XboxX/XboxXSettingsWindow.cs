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
using static RadialLauncher.App.Views.QuickSettingsModel;
using Slider = RadialLauncher.App.Views.QuickSettingsModel.Slider;

namespace RadialLauncher.App.Views.XboxX;

/// <summary>
/// Xbox Series X|S quick Settings (not the full Settings of the launcher), like the console's own: a flat dark-grey page with a left pane (a gear,
/// the profile picture and name, then the categories as full-width bars - the chosen one is a bar in the highlight colour) and, on the right, the
/// title of the category over two columns of dark tiles, each with its icon and label and its state on the right (a switch with a green ON, a slider, a
/// choice with its value). A presses a tile; left / right changes a slider or a choice; B steps back to the list and then closes.
/// What the tiles are and what they change is the shared <see cref="QuickSettingsModel"/>; this is its Xbox page.
/// </summary>
public sealed class XboxXSettingsWindow : Window
{
    private const double LeftWidth = 480;
    private const double TileWidth = 438;
    private const double TileHeight = 132;
    private const double TileGap = 16;
    private const double ViewportHeight = 800;
    private const double CategoryHeight = 68;

    private readonly QuickSettingsModel _model;
    private readonly bool _motion;
    private readonly Grid _design = new() { Width = Ps5Ui.DesignWidth, Height = Ps5Ui.DesignHeight };
    private readonly StackPanel _catList = new();
    private readonly Canvas _tiles = new();
    private readonly Border _viewport = new() { ClipToBounds = true, Height = ViewportHeight };
    private readonly TextBlock _title = XboxXUi.Text(string.Empty, 56, FontWeight.Normal);
    private readonly XboxXFocusGrid _cats = new();
    private readonly XboxXFocusGrid _grid = new();
    private readonly List<Border> _catBars = new();
    private readonly Dictionary<Row, (XboxXFocusable Item, Action Refresh)> _views = new();
    private Color _accent;
    private bool _inTiles;
    private int _category = -1;
    private double _scroll;

    public bool Changed => _model.Changed;
    public int CategoryIndex => Math.Max(0, _cats.Row);
    public bool InDetails => _inTiles;
    public IReadOnlyList<string> CategoryNames => _model.Categories.Select(c => c.Name).ToList();

    public XboxXSettingsWindow(AppSettings settings, Ps5SettingsHost host) : this(settings, host, "Settings", null, null)
    {
    }

    internal XboxXSettingsWindow(AppSettings settings, Ps5SettingsHost host, string title, Func<QuickSettingsModel, List<Category>>? build, Action<bool>? onClosed)
    {
        Ps5Tokens.Use(XboxXTokens.Theme);
        _motion = !settings.ReduceAnimation;
        _model = new QuickSettingsModel(settings, host);
        _model.DisplayLines = () =>
        {
            var lines = new List<string>();
            try
            {
                var screens = Screens.All;
                for (var i = 0; i < screens.Count; i++)
                    lines.Add($"Display {i + 1} · {screens[i].Bounds.Width}×{screens[i].Bounds.Height}{(screens[i].IsPrimary ? " · main" : string.Empty)}");
            }
            catch
            {
                // no screen list in this environment
            }

            return lines;
        };
        _model.PromptText = (t, initial, accepted, max) => XboxXTextPrompt.Show(settings, t, initial, accepted, max);
        _model.LiveFactory = (pad, device) => new XboxXControllerLive(pad, device);
        _model.PageRequested = (t, b, closed) => new XboxXSettingsWindow(settings, host, t, b, closed).Show();
        _model.RowsChanged += OnRowsChanged;
        _model.ThemeChanged += ApplyAccent;
        _model.Categories = build is null ? _model.BuildCategories() : build(_model);
        if (onClosed is not null)
            Closed += (_, _) => onClosed(Changed);

        Title = "RadialLauncher — " + title.ToLowerInvariant();
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(Color.Parse("#2D2D2D"));              // flat, fully opaque: nothing shows through
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        FontFamily = new FontFamily(XboxXTokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);
        ApplyAccent();

        // left pane: gear, picture, name, the categories
        var left = new Border { Width = LeftWidth, Background = new SolidColorBrush(Color.Parse("#2B2B2B")), HorizontalAlignment = HorizontalAlignment.Left, BorderBrush = new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), BorderThickness = new Thickness(0, 0, 2, 0) };
        var name = HeaderActions.UserName?.Invoke() is { Length: > 0 } n ? n : "Player";
        var head = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            Margin = new Thickness(108, 78, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Left,
            Children =
            {
                new PathIcon { Data = BuiltInIcons.GetGeometry("builtin:settings"), Width = 36, Height = 36, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center },
                XboxXUi.Avatar(HeaderActions.Avatar?.Invoke(), name, 40),
                XboxXUi.Text(name, 28)
            }
        };
        _catList.Width = LeftWidth;
        _catList.HorizontalAlignment = HorizontalAlignment.Left;
        _catList.Margin = new Thickness(0, 200, 0, 0);
        _catList.VerticalAlignment = VerticalAlignment.Top;
        BuildCategoryList();

        _title.Margin = new Thickness(552, 58, 0, 0);
        _title.VerticalAlignment = VerticalAlignment.Top;
        _tiles.Width = 2 * TileWidth + TileGap + 40;
        _viewport.Child = _tiles;
        _viewport.Margin = new Thickness(534, 190, 0, 0);
        _viewport.Width = 2 * TileWidth + TileGap + 40;
        _viewport.HorizontalAlignment = HorizontalAlignment.Left;
        _viewport.VerticalAlignment = VerticalAlignment.Top;

        var hints = new XboxXHintsBar { Ink = Brushes.White, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 80, 30) };
        var baseHints = new[] { new XboxXHintsBar.Hint("Select", "Enter", "FaceBottom"), new XboxXHintsBar.Hint("Back", "Esc", "FaceRight") };
        hints.Set(baseHints);
        // while a theme is picked and not applied, the hint bar offers "Apply and restart" (Y / F6)
        _model.PendingChanged += () => hints.Set(_model.PendingMenuStyle is null ? baseHints : baseHints.Append(new XboxXHintsBar.Hint("Apply and restart", "F6", "FaceTop")).ToArray());
        _design.Children.Add(left);
        _design.Children.Add(head);
        _design.Children.Add(_catList);
        _design.Children.Add(_title);
        _design.Children.Add(_viewport);
        _design.Children.Add(hints);
        Content = new Viewbox { Stretch = Stretch.Uniform, Child = _design };

        _cats.FocusChanged += OnCategoryFocus;
        _grid.FocusChanged += _ => OnTileFocus();
        _cats.Start(0);

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) =>
        {
            Activate();
            _ = _model.LoadWifiStateAsync();
        };
    }

    /// <summary>The highlight colour of the theme (Settings → Theme changes it at once).</summary>
    private void ApplyAccent()
    {
        var p = ProfilePalette.For(_model?.Settings ?? new AppSettings(), MenuStyleMode.XboxSeriesX);
        _accent = p.Accent;
        if (_catBars is { Count: > 0 })
            PaintCategories();
        foreach (var (_, view) in _views)
            view.Refresh();
    }

    // ── categories ───────────────────────────────────────────────────────────

    private void BuildCategoryList()
    {
        var items = new List<XboxXFocusable>();
        for (var i = 0; i < _model.Categories.Count; i++)
        {
            var c = _model.Categories[i];
            var label = XboxXUi.Text(c.Name, 30, FontWeight.Normal);
            label.VerticalAlignment = VerticalAlignment.Center;
            var bar = new Border
            {
                Height = CategoryHeight,
                Padding = new Thickness(108, 0, 20, 0),
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = label
            };
            AutomationProperties.SetName(bar, c.Name);
            _catList.Children.Add(bar);
            _catBars.Add(bar);
            var item = new XboxXFocusable { Visual = bar, Activate = EnterTiles, FocusScale = 1.0 };
            var index = i;
            bar.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(bar).Properties.IsLeftButtonPressed)
                    return;
                _inTiles = false;
                _cats.FocusTo(item);
                ShowCategory(index);
                EnterTiles();
            };
            items.Add(item);
            _cats.AddRow(new[] { item });
        }
    }

    private void PaintCategories()
    {
        for (var i = 0; i < _catBars.Count; i++)
        {
            var current = i == _category;
            var focused = current && !_inTiles;
            _catBars[i].Background = new SolidColorBrush(focused ? _accent : current ? Color.FromArgb(120, _accent.R, _accent.G, _accent.B) : Colors.Transparent);
            _catBars[i].BoxShadow = default;
            _catBars[i].BorderThickness = new Thickness(0);
            _catBars[i].ZIndex = focused ? 2 : 0;
            if (_catBars[i].Child is TextBlock t)
                t.Opacity = current ? 1 : 0.85;
        }
    }

    private void OnCategoryFocus(XboxXFocusable? current)
    {
        var index = Math.Max(0, _cats.Row);
        if (index != _category)
            ShowCategory(index);
        PaintCategories();
    }

    private void OnRowsChanged(string name)
    {
        if (_category >= 0 && _category < _model.Categories.Count && _model.Categories[_category].Name == name)
            ShowCategory(_category, keepRow: _grid.Row, force: true);
    }

    // ── tiles ────────────────────────────────────────────────────────────────

    private void ShowCategory(int index, int keepRow = 0, bool force = false)
    {
        if (index == _category && !force)
            return;
        _category = index;
        var cat = _model.Categories[index];
        _title.Text = cat.Name;
        _tiles.Children.Clear();
        _grid.Clear();
        _views.Clear();
        if (keepRow == 0)
            _scroll = 0;
        _tiles.RenderTransform = XboxXUi.Translate(0, _scroll);

        var y = 12.0;
        var pending = new List<XboxXFocusable>();
        void FlushPair()
        {
            if (pending.Count > 0)
            {
                _grid.AddRow(pending.ToList());
                pending.Clear();
                y += TileHeight + TileGap;
            }
        }

        foreach (var row in cat.Rows)
        {
            var wide = row is Slider or Choice or TextRow or Info or LiveRow;
            if (wide)
            {
                FlushPair();
                var (visual, item, refresh, height) = BuildTile(row, true);
                Canvas.SetLeft(visual, 20);
                Canvas.SetTop(visual, y);
                _tiles.Children.Add(visual);
                if (item is not null)
                {
                    _grid.AddRow(new[] { item });
                    _views[row] = (item, refresh);
                }

                y += height + TileGap;
                continue;
            }

            var (v, it, r, h) = BuildTile(row, false);
            Canvas.SetLeft(v, 20 + pending.Count * (TileWidth + TileGap));
            Canvas.SetTop(v, y);
            _tiles.Children.Add(v);
            if (it is not null)
            {
                pending.Add(it);
                _views[row] = (it, r);
            }

            if (pending.Count == 2)
                FlushPair();
        }

        FlushPair();
        _grid.Start(Math.Min(keepRow, Math.Max(0, _grid.Rows.Count - 1)));
        ApplyTileLooks();
        PaintCategories();
        if (_motion && IsVisible && keepRow == 0)
            XboxXUi.Appear(_tiles);
    }

    private (Border Visual, XboxXFocusable? Item, Action Refresh, double Height) BuildTile(Row row, bool wide)
    {
        var width = wide ? 2 * TileWidth + TileGap : TileWidth;
        var inner = new Grid { Margin = new Thickness(26, 0), VerticalAlignment = VerticalAlignment.Center };
        inner.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
        var label = XboxXUi.Text(row.Label, 28);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.TextWrapping = TextWrapping.Wrap;
        label.TextTrimming = TextTrimming.None;
        label.MaxLines = 2;
        Grid.SetColumn(label, 1);
        var icon = new PathIcon { Width = 40, Height = 40, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0), Data = BuiltInIcons.GetGeometry(IconFor(row)) };
        inner.Children.Add(icon);
        inner.Children.Add(label);

        var height = TileHeight;
        Action refresh = () => { };
        Action activate = () => { };
        Control? state = null;

        switch (row)
        {
            case Toggle t:
            {
                var knob = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
                var onText = XboxXUi.Text("On", 24, FontWeight.SemiBold);
                onText.VerticalAlignment = VerticalAlignment.Center;
                var track = new Border { Width = 76, Height = 40, CornerRadius = new CornerRadius(4), Child = knob, VerticalAlignment = VerticalAlignment.Center };
                state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { onText, track } };
                refresh = () =>
                {
                    var on = t.Get();
                    track.Background = new SolidColorBrush(on ? XboxXTokens.Green : Color.FromArgb(120, 255, 255, 255));
                    knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                    knob.Margin = new Thickness(6, 0);
                    onText.Text = on ? "On" : "Off";
                };
                activate = () => Change(() => t.Set(!t.Get()), refresh);
                break;
            }
            case Slider sl:
            {
                var value = XboxXUi.Text(string.Empty, 28, FontWeight.SemiBold);
                value.Width = 120;
                value.TextAlignment = TextAlignment.Right;
                value.VerticalAlignment = VerticalAlignment.Center;
                var fill = new Border { Height = 8, Background = new SolidColorBrush(XboxXTokens.BrightGreen), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                var knob = new Border { Width = 16, Height = 40, Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                var track = new Grid
                {
                    Width = 420,
                    Height = 44,
                    Background = Brushes.Transparent,
                    Children = { new Border { Height = 8, Background = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center }, fill, knob }
                };
                state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Children = { track, value } };
                refresh = () =>
                {
                    var v = Math.Clamp(sl.Get(), sl.Min, sl.Max);
                    var ratio = (v - sl.Min) / (double)(sl.Max - sl.Min);
                    fill.Width = 420 * ratio;
                    knob.Margin = new Thickness((420 - 16) * ratio, 0, 0, 0);
                    value.Text = sl.Format?.Invoke(v) ?? v + sl.Unit;
                };
                track.PointerPressed += (_, e) =>
                {
                    if (!e.GetCurrentPoint(track).Properties.IsLeftButtonPressed)
                        return;
                    var ratio = Math.Clamp(e.GetPosition(track).X / track.Width, 0, 1);
                    var snapped = sl.Min + (int)Math.Round((sl.Min + ratio * (sl.Max - sl.Min) - sl.Min) / sl.Step) * sl.Step;
                    Change(() => sl.Set(Math.Clamp(snapped, sl.Min, sl.Max)), refresh);
                    e.Handled = true;
                };
                activate = () => Change(() => sl.Set(sl.Get() + sl.Step > sl.Max ? sl.Min : sl.Get() + sl.Step), refresh);     // A: the next step, round to the start
                break;
            }
            case Choice ch:
            {
                var value = XboxXUi.Text(string.Empty, 28, FontWeight.SemiBold);
                value.VerticalAlignment = VerticalAlignment.Center;
                value.MaxWidth = 700;
                state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { XboxXUi.Text("‹", 34, opacity: 0.7), value, XboxXUi.Text("›", 34, opacity: 0.7) } };
                refresh = () => value.Text = ch.Options[Math.Clamp(ch.Get(), 0, ch.Options.Count - 1)];
                activate = () => Change(() => ch.Set((ch.Get() + 1) % ch.Options.Count), refresh);
                break;
            }
            case TextRow tr:
            {
                var value = XboxXUi.Text(string.Empty, 28, FontWeight.SemiBold);
                value.MaxWidth = 700;
                state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { value, XboxXUi.Text("✎", 30, opacity: 0.7) } };
                refresh = () => value.Text = string.IsNullOrWhiteSpace(tr.Get()) ? "(empty)" : tr.Get();
                activate = () => XboxXTextPrompt.Show(_model.Settings, tr.Label, tr.Get(), text => Change(() => tr.Set(text), refresh), tr.Max);
                break;
            }
            case ActionRow a:
                activate = () => a.Run?.Invoke();
                break;
            case Info:
                label.Foreground = new SolidColorBrush(XboxXTokens.TextSecondary);
                icon.IsVisible = false;
                height = 92;
                break;
            case LiveRow live:
            {
                var host = new Border { Width = width, Padding = new Thickness(10), Background = new SolidColorBrush(XboxXTokens.Surface), CornerRadius = new CornerRadius(XboxXTokens.CardRadius), Child = live.Build() };
                return (host, null, () => { }, 520);
            }
        }

        if (state is not null)
        {
            Grid.SetColumn(state, 2);
            inner.Children.Add(state);
            // a wide tile has room: label left, state right; a narrow one puts the state under the label
            if (!wide)
            {
                inner.Children.Remove(state);
                var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 6 };
                inner.Children.Remove(label);
                stack.Children.Add(label);
                stack.Children.Add(state);
                Grid.SetColumn(stack, 1);
                Grid.SetColumnSpan(stack, 2);
                inner.Children.Add(stack);
            }
        }

        refresh();
        var focusable = row is not Info;
        var tile = XboxXUi.Smooth(new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(XboxXTokens.CardRadius),
            Background = new SolidColorBrush(row is Info ? Color.FromArgb(0, 0, 0, 0) : Color.Parse("#3A3A3A")),
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(0),
            Cursor = focusable ? new Cursor(StandardCursorType.Hand) : null,
            Child = inner
        }, _motion);
        AutomationProperties.SetName(tile, row.Label);
        XboxXFocusable? item = null;
        if (focusable)
        {
            item = new XboxXFocusable { Visual = tile, Activate = activate, FocusScale = 1.0 };
            var captured = item;
            tile.PointerPressed += (_, e) =>
            {
                if (e.Handled || !e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed)
                    return;
                _inTiles = true;
                _grid.FocusTo(captured);
                captured.Activate();
            };
        }

        return (tile, item, refresh, height);
    }

    private static string IconFor(Row row) => row switch
    {
        Toggle => "builtin:settings",
        Slider => "builtin:equalizer",
        Choice => "builtin:grid",
        TextRow => "builtin:edit",
        ActionRow => "builtin:arrow_right",
        _ => "builtin:circle"
    };

    private void Change(Action change, Action refresh)
    {
        change();
        _model.Changed = true;
        refresh();
    }

    private void ApplyTileLooks()
    {
        foreach (var row in _grid.Rows)
            foreach (var item in row)
            {
                var focused = _inTiles && ReferenceEquals(item, _grid.Current);
                item.Visual.BorderThickness = new Thickness(focused ? XboxXTokens.FocusOutline : 0);
                item.Visual.Background = new SolidColorBrush(focused ? Color.Parse("#4D4D4D") : Color.Parse("#3A3A3A"));
                item.Visual.BoxShadow = default;
            }
    }

    private void OnTileFocus()
    {
        ApplyTileLooks();
        if (!_inTiles || _grid.Current is not { } cur)
            return;
        var top = Canvas.GetTop(cur.Visual);
        var bottom = top + cur.Visual.Height;
        var shown = -_scroll;
        if (top - 12 < shown)
            shown = Math.Max(0, top - 12);
        else if (bottom + 12 > shown + ViewportHeight)
            shown = bottom + 12 - ViewportHeight;
        _scroll = -shown;
        if (_motion && _tiles.Transitions is null)
            _tiles.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = XboxXTokens.Move } };
        _tiles.RenderTransform = XboxXUi.Translate(0, _scroll);
    }

    // ── navigation ───────────────────────────────────────────────────────────

    private void EnterTiles()
    {
        if (_grid.Rows.Count == 0)
            return;
        _inTiles = true;
        _grid.Start(0);
        PaintCategories();
        ApplyTileLooks();
    }

    /// <summary>A page with a single row (Sound): confirming it applies it and goes back to the list of pages.</summary>
    private void ActivateTile()
    {
        _grid.Activate();
        if (_grid.Rows.Count <= 1)
            LeaveTiles();
    }

    private void LeaveTiles()
    {
        _inTiles = false;
        PaintCategories();
        ApplyTileLooks();
    }

    /// <summary>Left / right on a wide tile: a slider moves, a choice steps.</summary>
    private bool Adjust(int delta)
    {
        if (_grid.Current is null)
            return false;
        var row = _views.FirstOrDefault(kv => ReferenceEquals(kv.Value.Item, _grid.Current)).Key;
        switch (row)
        {
            case Slider sl:
                Change(() => sl.Set(Math.Clamp(sl.Get() + delta * sl.Step, sl.Min, sl.Max)), _views[row].Refresh);
                return true;
            case Choice ch:
                Change(() => ch.Set((ch.Get() + delta + ch.Options.Count) % ch.Options.Count), _views[row].Refresh);
                return true;
        }

        return false;
    }

    private void Horizontal(int delta)
    {
        if (!_inTiles)
        {
            if (delta > 0)
                EnterTiles();
            return;
        }

        if (_grid.Rows[_grid.Row].Count == 1 && Adjust(delta))
        {
            XboxXSounds.Moved();
            return;
        }

        if (!_grid.Move(delta, 0) && delta < 0)
            LeaveTiles();
    }

    private void Vertical(int delta)
    {
        if (_inTiles)
            _grid.Move(0, delta);
        else
            _cats.Move(0, delta);
    }

    private void Back()
    {
        if (_inTiles)
            LeaveTiles();
        else
            Close();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var handled = true;
        switch (e.Key)
        {
            case Key.Up: Vertical(-1); break;
            case Key.Down: Vertical(1); break;
            case Key.Left: Horizontal(-1); break;
            case Key.Right: Horizontal(1); break;
            case Key.Enter or Key.Space: if (_inTiles) ActivateTile(); else EnterTiles(); break;
            case Key.F6: _model.ApplyPendingStyle(); break;
            case Key.Escape or Key.Back: Back(); break;
            default: handled = false; break;
        }

        e.Handled = handled;
    }

    private bool HandleButton(string key)
    {
        switch (key)
        {
            case "DpadUp": Vertical(-1); return true;
            case "DpadDown": Vertical(1); return true;
            case "DpadLeft": Horizontal(-1); return true;
            case "DpadRight": Horizontal(1); return true;
            case "FaceBottom": if (_inTiles) ActivateTile(); else EnterTiles(); return true;
            case "FaceTop": _model.ApplyPendingStyle(); return true;
            case "FaceRight" or "Back": Back(); return true;
            case "Start": Close(); return true;
        }

        return false;
    }
}
