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

namespace RadialLauncher.App.Views.Xbox360;

/// <summary>
/// Xbox 360 quick Settings (not the full Settings of the launcher), like the console's own: a flat dark-grey page with a left pane (a gear,
/// the profile picture and name, then the categories as full-width bars - the chosen one is a bar in the highlight colour) and, on the right, the
/// title of the category over two columns of dark tiles, each with its icon and label and its state on the right (a switch with a green ON, a slider, a
/// choice with its value). A presses a tile; left / right changes a slider or a choice; B steps back to the list and then closes.
/// What the tiles are and what they change is the shared <see cref="QuickSettingsModel"/>; this is its Xbox 360 page.
/// </summary>
public sealed class Xbox360SettingsWindow : Window
{
    private const double LeftWidth = 420;
    private const double TileWidth = 700;
    private const double TileHeight = 62;
    private const double TileGap = 4;
    private const double ViewportHeight = 680;
    private const double CategoryHeight = 64;

    private readonly QuickSettingsModel _model;
    private readonly bool _motion;
    private readonly Grid _design = new() { Width = Xbox360Ui.DesignWidth, Height = Xbox360Ui.DesignHeight };
    private readonly StackPanel _catList = new();
    private readonly Border _middle = new();
    private readonly Border _titleBar = new();
    private readonly Border _detail = new();
    private readonly TextBlock _detailTitle = Xbox360Ui.Text(string.Empty, 30);
    private readonly TextBlock _detailBody = Xbox360Ui.Text(string.Empty, 22);
    private readonly Canvas _tiles = new();
    private readonly Border _viewport = new() { ClipToBounds = true, Height = ViewportHeight };
    private readonly TextBlock _title = Xbox360Ui.Text(string.Empty, 56, FontWeight.Normal);
    private readonly Xbox360FocusGrid _cats = new();
    private readonly Xbox360FocusGrid _grid = new();
    private readonly List<Border> _catBars = new();
    private readonly Dictionary<Row, (Xbox360Focusable Item, Action Refresh)> _views = new();
    private Color _accent;
    private Border? _shell;
    private bool _inTiles;
    private int _category = -1;
    private double _scroll;

    public bool Changed => _model.Changed;
    /// <summary>How far the option rows are scrolled (0 or negative), for tests.</summary>
    public double ScrollOffset => _scroll;
    public int CategoryIndex => Math.Max(0, _cats.Row);
    public bool InDetails => _inTiles;
    public IReadOnlyList<string> CategoryNames => _model.Categories.Select(c => c.Name).ToList();

    public Xbox360SettingsWindow(AppSettings settings, Ps5SettingsHost host) : this(settings, host, "Settings", null, null)
    {
    }

    internal Xbox360SettingsWindow(AppSettings settings, Ps5SettingsHost host, string title, Func<QuickSettingsModel, List<Category>>? build, Action<bool>? onClosed)
    {
        Ps5Tokens.Use(Xbox360Tokens.Theme);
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
        _model.PromptText = (t, initial, accepted, max) => Xbox360TextPrompt.Show(settings, t, initial, accepted, max);
        _model.LiveFactory = (pad, device) => new Xbox360ControllerLive(pad, device);
        _model.PageRequested = (t, b, closed) => new Xbox360SettingsWindow(settings, host, t, b, closed).Show();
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
        Background = new SolidColorBrush(ProfilePalette.For(settings, MenuStyleMode.Xbox360).Top);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        FontFamily = new FontFamily(Xbox360Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);
        ApplyAccent();

        // Xbox 360 settings, like "Console Settings": the title top left, then one slate panel - the list on its left (the rows of the settings, then the options
        // of the chosen row, the chosen entry a glossy green bar) and on its right the current setting and what it does
        _title.FontSize = 60;
        _title.FontWeight = FontWeight.Light;
        _title.Margin = new Thickness(150, 70, 0, 0);
        _title.VerticalAlignment = VerticalAlignment.Top;
        _title.HorizontalAlignment = HorizontalAlignment.Left;
        _title.Text = "Settings";
        var panel = new Border { Width = 1480, Height = 760, Margin = new Thickness(220, 170, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(240, 43, 58, 71)), IsHitTestVisible = false };
        _design.Children.Add(panel);
        _catList.Width = TileWidth;
        _catList.HorizontalAlignment = HorizontalAlignment.Left;
        _catList.Margin = new Thickness(250, 196, 0, 0);
        _catList.VerticalAlignment = VerticalAlignment.Top;
        BuildCategoryList();
        _tiles.Width = TileWidth + 20;
        _viewport.Child = _tiles;
        _viewport.Margin = new Thickness(250, 196, 0, 0);
        _viewport.Width = TileWidth + 20;
        _viewport.HorizontalAlignment = HorizontalAlignment.Left;
        _viewport.VerticalAlignment = VerticalAlignment.Top;
        _viewport.Height = ViewportHeight;
        _viewport.IsVisible = false;
        _detail.Width = 640;
        _detail.Margin = new Thickness(1000, 196, 0, 0);
        _detail.HorizontalAlignment = HorizontalAlignment.Left;
        _detail.VerticalAlignment = VerticalAlignment.Top;
        _detail.Child = new StackPanel { Spacing = 14, Children = { _detailTitle, _detailBody } };
        _detailTitle.FontSize = 32;
        _detailTitle.FontWeight = FontWeight.SemiBold;
        _detailBody.FontSize = 26;
        _detailBody.TextWrapping = TextWrapping.Wrap;
        _detailBody.Foreground = new SolidColorBrush(Color.Parse("#E6EAEE"));

        var hints = new Xbox360HintsBar { Ink = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(150, 0, 0, 34) };
        var baseHints = new[] { new Xbox360HintsBar.Hint("Select", "Enter", "FaceBottom"), new Xbox360HintsBar.Hint("Back", "Esc", "FaceRight") };
        hints.Set(baseHints);
        // while a theme is picked and not applied, the hint bar offers "Apply and restart" (Y / F6)
        _model.PendingChanged += () => hints.Set(_model.PendingMenuStyle is null ? baseHints : baseHints.Append(new Xbox360HintsBar.Hint("Apply and restart", "F6", "FaceTop")).ToArray());
        _design.Children.Add(_title);
        _design.Children.Add(_catList);
        _design.Children.Add(_viewport);
        _design.Children.Add(_detail);
        _design.Children.Add(hints);
        _shell = Xbox360Ui.Shell(_design, ProfilePalette.For(settings, MenuStyleMode.Xbox360).Top, ProfilePalette.For(settings, MenuStyleMode.Xbox360).Bottom);
        Content = _shell;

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
        var p = ProfilePalette.For(_model?.Settings ?? new AppSettings(), MenuStyleMode.Xbox360);
        _accent = p.Accent;
        if (_shell is not null)
            _shell.Background = new LinearGradientBrush { StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative), GradientStops = { new GradientStop(p.Top, 0), new GradientStop(p.Bottom, 1) } };       // the page follows the colour chosen here at once
        if (_catBars is { Count: > 0 })
            PaintCategories();
        foreach (var (_, view) in _views)
            view.Refresh();
        if (_grid.Rows.Count > 0)
            ApplyTileLooks();
    }

    // ── categories ───────────────────────────────────────────────────────────

    private void BuildCategoryList()
    {
        var items = new List<Xbox360Focusable>();
        for (var i = 0; i < _model.Categories.Count; i++)
        {
            var c = _model.Categories[i];
            var label = Xbox360Ui.Text(c.Name, 30, FontWeight.Normal);
            label.VerticalAlignment = VerticalAlignment.Center;
            var bar = new Border
            {
                Height = CategoryHeight,
                Padding = new Thickness(24, 0, 20, 0),
                Background = Brushes.Transparent,
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = label
            };
            AutomationProperties.SetName(bar, c.Name);
            _catList.Children.Add(bar);
            _catBars.Add(bar);
            var item = new Xbox360Focusable { Visual = bar, Activate = EnterTiles, FocusScale = 1.0 };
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
            var focused = i == Math.Max(0, _cats.Row) && !_inTiles;
            // the chosen row: the glossy green bar; the others: a thin divider
            _catBars[i].Background = focused ? Xbox360Ui.Glossy("#A9DA5E", "#8DC63F", "#3C8E1E", "#58AA2A") : Brushes.Transparent;
            _catBars[i].BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
            _catBars[i].BorderThickness = focused ? new Thickness(0) : new Thickness(0, 0, 0, 1);
            _catBars[i].CornerRadius = new CornerRadius(focused ? 8 : 0);
            _catBars[i].BoxShadow = default;
        }
    }

    private void OnCategoryFocus(Xbox360Focusable? current)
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
        _tiles.Children.Clear();
        _grid.Clear();
        _views.Clear();
        if (keepRow == 0)
            _scroll = 0;
        _tiles.RenderTransform = Xbox360Ui.Translate(0, _scroll);

        var y = 12.0;
        var pending = new List<Xbox360Focusable>();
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
            var wide = true;                                              // Xbox 360: one column of full-width option rows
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
            Xbox360Ui.Appear(_tiles);
    }

    private (Border Visual, Xbox360Focusable? Item, Action Refresh, double Height) BuildTile(Row row, bool wide)
    {
        var width = TileWidth;
        var inner = new Grid { Margin = new Thickness(26, 0), VerticalAlignment = VerticalAlignment.Center };
        inner.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
        var label = Xbox360Ui.Text(row.Label, 28);
        label.VerticalAlignment = VerticalAlignment.Center;
        label.TextWrapping = TextWrapping.Wrap;
        label.TextTrimming = TextTrimming.None;
        label.MaxLines = 2;
        Grid.SetColumn(label, 1);
        var icon = new PathIcon { Width = 40, Height = 40, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0), Data = BuiltInIcons.GetGeometry(IconFor(row)) };
        icon.IsVisible = false;
        inner.Children.Add(icon);
        inner.Children.Add(label);
        Grid.SetColumn(label, 0);
        Grid.SetColumnSpan(label, 2);
        label.FontSize = 26;

        var height = row is Slider or Choice or TextRow ? 108.0 : TileHeight;
        Action refresh = () => { };
        Action activate = () => { };
        Control? state = null;

        switch (row)
        {
            case Toggle t:
            {
                var knob = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(0), Background = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
                var onText = Xbox360Ui.Text("On", 24, FontWeight.SemiBold);
                onText.VerticalAlignment = VerticalAlignment.Center;
                var track = new Border { Width = 76, Height = 36, CornerRadius = new CornerRadius(0), Child = knob, VerticalAlignment = VerticalAlignment.Center };
                state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { onText, track } };
                refresh = () =>
                {
                    var on = t.Get();
                    track.Background = new SolidColorBrush(on ? Color.Parse("#8DC63F") : Color.FromArgb(120, 255, 255, 255));
                    knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                    knob.Margin = new Thickness(6, 0);
                    onText.Text = on ? "On" : "Off";
                };
                activate = () => Change(() => t.Set(!t.Get()), refresh);
                break;
            }
            case Slider sl:
            {
                var value = Xbox360Ui.Text(string.Empty, 28, FontWeight.SemiBold);
                value.Width = 120;
                value.TextAlignment = TextAlignment.Right;
                value.VerticalAlignment = VerticalAlignment.Center;
                var fill = new Border { Height = 8, Background = new SolidColorBrush(Color.Parse("#8DC63F")), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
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
                var value = Xbox360Ui.Text(string.Empty, 28, FontWeight.SemiBold);
                value.VerticalAlignment = VerticalAlignment.Center;
                value.MaxWidth = 700;
                state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { Xbox360Ui.Text("‹", 34, opacity: 0.7), value, Xbox360Ui.Text("›", 34, opacity: 0.7) } };
                refresh = () => value.Text = ch.Options[Math.Clamp(ch.Get(), 0, ch.Options.Count - 1)];
                activate = () => Change(() => ch.Set((ch.Get() + 1) % ch.Options.Count), refresh);
                break;
            }
            case TextRow tr:
            {
                var value = Xbox360Ui.Text(string.Empty, 28, FontWeight.SemiBold);
                value.MaxWidth = 700;
                state = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { value, Xbox360Ui.Text("✎", 30, opacity: 0.7) } };
                refresh = () => value.Text = string.IsNullOrWhiteSpace(tr.Get()) ? "(empty)" : tr.Get();
                activate = () => Xbox360TextPrompt.Show(_model.Settings, tr.Label, tr.Get(), text => Change(() => tr.Set(text), refresh), tr.Max);
                break;
            }
            case ActionRow a:
                state = Xbox360Ui.Text("›", 40, opacity: 0.8);
                activate = () => a.Run?.Invoke();
                break;
            case Info:
                label.Foreground = new SolidColorBrush(Xbox360Tokens.TextSecondary);
                icon.IsVisible = false;
                height = 64;
                break;
            case LiveRow live:
            {
                var host = new Border { Width = width, Padding = new Thickness(10), Background = new SolidColorBrush(Xbox360Tokens.Surface), CornerRadius = new CornerRadius(Xbox360Tokens.CardRadius), Child = live.Build() };
                return (host, null, () => { }, 520);
            }
        }

        if (state is not null)
        {
            Grid.SetColumn(state, 2);
            inner.Children.Add(state);
            // a wide tile has room: label left, state right; a narrow one puts the state under the label
            if (!wide || row is Slider or Choice or TextRow)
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
        var tile = Xbox360Ui.Smooth(new Border
        {
            Width = width,
            Height = height,
            CornerRadius = new CornerRadius(Xbox360Tokens.CardRadius),
            Background = Brushes.Transparent,
            BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Cursor = focusable ? new Cursor(StandardCursorType.Hand) : null,
            Child = inner
        }, _motion);
        AutomationProperties.SetName(tile, row.Label);
        Xbox360Focusable? item = null;
        if (focusable)
        {
            item = new Xbox360Focusable { Visual = tile, Activate = activate, FocusScale = 1.0 };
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

    /// <summary>The right panel: the name of the option under the focus and what it is now.</summary>
    private void UpdateDetail()
    {
        _detailTitle.Text = "Current Setting";
        _detailBody.Text = "Move through the options with the arrows" + (InputPrompts.ControllerInUse ? " or the D-pad" : string.Empty) + ". " + InputPrompts.Press("FaceBottom") + " changes one, " + InputPrompts.Name("FaceRight") + " goes back.";
        if (_inTiles && _grid.Current is { } cur)
            foreach (var (row, view) in _views)
                if (ReferenceEquals(view.Item, cur))
                {
                    _detailTitle.Text = row.Label;
                    _detailBody.Text = row switch
                    {
                        Toggle t => t.Get() ? "On. " + InputPrompts.Press("FaceBottom") + " turns it off." : "Off. " + InputPrompts.Press("FaceBottom") + " turns it on.",
                        Slider sl => "Now " + (sl.Format?.Invoke(sl.Get()) ?? sl.Get() + sl.Unit) + ". Left / right changes it.",
                        Choice ch => ch.Options[Math.Clamp(ch.Get(), 0, ch.Options.Count - 1)] + ". Left / right or " + InputPrompts.Name("FaceBottom") + " picks another.",
                        TextRow tr => string.IsNullOrWhiteSpace(tr.Get()) ? "Empty. " + InputPrompts.Press("FaceBottom") + " to type." : tr.Get() + ". " + InputPrompts.Press("FaceBottom") + " to change it.",
                        ActionRow => InputPrompts.Press("FaceBottom") + " to open it.",
                        _ => string.Empty
                    };
                    break;
                }
    }

    private void ApplyTileLooks()
    {
        foreach (var row in _grid.Rows)
            foreach (var item in row)
            {
                var focused = _inTiles && ReferenceEquals(item, _grid.Current);
                item.Visual.BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
                item.Visual.BorderThickness = focused ? new Thickness(0) : new Thickness(0, 0, 0, 1);
                item.Visual.CornerRadius = new CornerRadius(focused ? 8 : 0);
                item.Visual.Background = focused ? Xbox360Ui.Glossy("#A9DA5E", "#8DC63F", "#3C8E1E", "#58AA2A") : Brushes.Transparent;
                item.Visual.BoxShadow = default;
            }
    }

    private void OnTileFocus()
    {
        ApplyTileLooks();
        UpdateDetail();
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
            _tiles.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = Xbox360Tokens.Move } };
        _tiles.RenderTransform = Xbox360Ui.Translate(0, _scroll);
    }

    // ── navigation ───────────────────────────────────────────────────────────

    private void EnterTiles()
    {
        if (_grid.Rows.Count == 0)
            return;
        _inTiles = true;
        _grid.Start(0);
        _catList.IsVisible = false;
        _viewport.IsVisible = true;
        _title.Text = _model.Categories[Math.Max(0, _category)].Name;
        Xbox360Animation.SlideIn(_viewport, 250, 0, _motion);           // the list of the chosen row slides in from the right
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
        _viewport.IsVisible = false;
        _catList.IsVisible = true;
        _title.Text = "Settings";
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
            Xbox360Sounds.Moved();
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
