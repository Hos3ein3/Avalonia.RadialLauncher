using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using static RadialLauncher.App.Views.QuickSettingsModel;
using Slider = RadialLauncher.App.Views.QuickSettingsModel.Slider;

namespace RadialLauncher.App.Views.PS5;

/// <summary>What the quick settings page needs from the rest of the app (all of it shared logic).</summary>
public sealed class Ps5SettingsHost
{
    public Func<IReadOnlyList<ControllerBatteryInfo>> Controllers { get; init; } = () => Array.Empty<ControllerBatteryInfo>();
    public bool SupportsNativeNotifications { get; init; }
    public Action? OpenAllSettings { get; init; }
    public Action? SwitchUser { get; init; }
    public Action? AddAccount { get; init; }
    public Action? RefreshStore { get; init; }
    public Action? OpenNotifications { get; init; }
    /// <summary>Only when the app runs with --dev: shows a sample notification (toast and Notification Center entry).</summary>
    public Action? SendTestNotification { get; init; }
    /// <summary>Lines about this computer's battery, controllers and other devices ("DualSense — 72%").</summary>
    public Func<IReadOnlyList<string>> Devices { get; init; } = () => Array.Empty<string>();
    public NetworkService? Network { get; init; }
    /// <summary>Background sounds that can be chosen (name, file).</summary>
    public Func<IReadOnlyList<(string Name, string Path)>> Sounds { get; init; } = () => Array.Empty<(string, string)>();
    /// <summary>A result worth telling the user (a toast).</summary>
    public Action<string, string>? Notify { get; init; }
    /// <summary>The controller reader (live view, test buzz, light bar).</summary>
    public IGamepadInputService? Gamepad { get; init; }
    /// <summary>The light bar of a controller (by identity id) was changed: send it now.</summary>
    public Action<string>? ApplyLightbar { get; init; }
    /// <summary>The games of the library (name, program name) for the per-game controller pages.</summary>
    public Func<IReadOnlyList<(string Name, string Program)>> Library { get; init; } = () => Array.Empty<(string, string)>();
    /// <summary>Looks for installed games in every library of this computer and returns what it found.</summary>
    public Func<Task<string>>? RescanLibraries { get; init; }
    /// <summary>The version of this copy of the launcher ("1.2.3").</summary>
    public Func<string>? CurrentVersion { get; init; }
    /// <summary>Checks for a new version and, when there is one, asks to install it (the question is a dialog in the look of the theme).</summary>
    public Action? CheckForUpdates { get; init; }
    /// <summary>The theme (menu style) was changed: the launcher asks "apply and restart?" and applies it only when the answer is yes.</summary>
    public Action<MenuStyleMode>? ChangeMenuStyle { get; init; }
}

/// <summary>
/// PlayStation 5 quick Settings (not the full Settings of the launcher): a column of round icons with labels on the left and the details of
/// the chosen one on the right, with switches, sliders and choices. Left / right changes a slider, a choice or a switch; A presses an action;
/// B steps back from the details to the list and then closes. Every change is written to the settings at once; <see cref="Closed"/> tells the
/// caller whether anything changed so it can apply it.
/// </summary>
public partial class Ps5SettingsWindow : Window
{
    private const double RowHeight = 92;
    private const double ViewportHeight = 700;

    private readonly AppSettings _s;
    private readonly Ps5SettingsHost _host;
    private readonly bool _motion;
    private readonly QuickSettingsModel _model;
    private List<Category> _categories => _model.Categories;
    private Border? _shell;
    private readonly Grid _design = new();
    private readonly StackPanel _catList = new() { Spacing = 22 };
    private readonly StackPanel _rowsPanel = new() { Spacing = 8 };
    private readonly Border _viewport = new() { ClipToBounds = true, Height = ViewportHeight };
    private readonly TextBlock _detailTitle = Ps5Ui.Text(string.Empty, 46, FontWeight.SemiBold);
    private readonly Ps5FocusGrid _cats = new();
    private readonly Ps5FocusGrid _rows = new();
    private readonly Dictionary<Row, (Ps5Focusable Item, Action Refresh)> _rowViews = new();
    private bool _inDetails;
    private int _category;
    private double _scroll;

    public bool Changed => _model.Changed;
    public int CategoryIndex => _category;
    public bool InDetails => _inDetails;
    public IReadOnlyList<string> CategoryNames => _categories.Select(c => c.Name).ToList();

    public Ps5SettingsWindow(AppSettings settings, Ps5SettingsHost host, ThemeTokens? tokens = null) : this(settings, host, "Settings", null, null, tokens ?? ThemeTokens.PlayStation5)
    {
    }

    /// <summary>The same page with other content (a controller, the mouse, the button mapping): its own title and categories.</summary>
    internal Ps5SettingsWindow(AppSettings settings, Ps5SettingsHost host, string title, Func<QuickSettingsModel, List<Category>>? build, Action<bool>? onClosed, ThemeTokens? tokens = null)
    {
        if (tokens is not null)
            Ps5Tokens.Use(tokens);                 // a page opened from a page keeps the theme that is on screen
        _s = settings;
        _host = host;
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
        _model.PromptText = (title, initial, accepted, max) => Ps5TextPrompt.Show(settings, title, initial, accepted, max);
        _model.LiveFactory = (pad, device) => new Ps5ControllerLive(pad, device);
        _model.PageRequested = (title, build2, closed) => new Ps5SettingsWindow(settings, host, title, build2, closed).Show();
        _model.RowsChanged += OnRowsChanged;
        _model.ThemeChanged += ApplyThemeLook;
        _model.Categories = build is null ? _model.BuildCategories() : build(_model);
        if (onClosed is not null)
            Closed += (_, _) => onClosed(Changed);
        var palette = ProfilePalette.For(settings, Ps5Tokens.Style);

        Title = "RadialLauncher — " + title.ToLowerInvariant();
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        Topmost = true;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(palette.Bottom);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = true;
        FontFamily = new FontFamily(Ps5Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        var titleText = Ps5Ui.Text(title, 56, FontWeight.SemiBold);
        titleText.Margin = new Thickness(96, 60, 0, 0);
        titleText.VerticalAlignment = VerticalAlignment.Top;
        // the list scrolls inside a clipped box that starts under the title, so it never slides over it
        _catList.Margin = new Thickness(0, 20, 0, 0);
        _catList.VerticalAlignment = VerticalAlignment.Top;
        _catList.HorizontalAlignment = HorizontalAlignment.Left;
        // the list scrolls inside a clipped box; the box has room round the list (and moves out by the same amount) so the focus ring, its glow and its 1.1 growth are not cut off
        _catList.Margin = new Thickness(30, 36, 30, 16);
        var catHost = new Border { Margin = new Thickness(80, 174, 0, 94), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Stretch, ClipToBounds = true, Child = _catList };
        BuildCategoryList();

        _detailTitle.Margin = new Thickness(0, 0, 0, 18);
        _viewport.Child = _rowsPanel;
        var detail = new StackPanel { Width = 1020, Children = { _detailTitle, _viewport } };
        var detailHost = new Border
        {
            Margin = new Thickness(720, 190, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = detail
        };
        var divider = new Border { Width = 2, Margin = new Thickness(660, 200, 0, 140), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)) };
        var hints = new Ps5HintsBar { Ink = Brushes.White, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 36) };
        var baseHints = new[] { new Ps5HintsBar.Hint("Move", "Arrows", "Dpad"), new Ps5HintsBar.Hint("Select", "Enter", "FaceBottom"), new Ps5HintsBar.Hint("Back", "Esc", "FaceRight") };
        hints.Set(baseHints);
        // while a theme is picked and not applied, the hint bar offers "Apply and restart" (Y / F6)
        _model.PendingChanged += () => hints.Set(_model.PendingMenuStyle is null ? baseHints : baseHints.Append(new Ps5HintsBar.Hint("Apply and restart", "F6", "FaceTop")).ToArray());
        _design.Children.Add(titleText);
        _design.Children.Add(divider);
        _design.Children.Add(catHost);
        _design.Children.Add(detailHost);
        _design.Children.Add(hints);
        _shell = Ps5Ui.Shell(_design, palette.Top, palette.Bottom);
        Content = _shell;

        _cats.FocusChanged += OnCategoryFocus;
        _rows.FocusChanged += _ => ScrollToFocus();
        _cats.Start(0);

        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) =>
        {
            Activate();
            _ = _model.LoadWifiStateAsync();
        };
    }

    // ── content ──────────────────────────────────────────────────────────────

    /// <summary>The rows of a category were replaced: draw it again when it is the one on screen (the focus stays on its row).</summary>
    private void OnRowsChanged(string name)
    {
        if (_shownCategory >= 0 && _shownCategory < _categories.Count && _categories[_shownCategory].Name == name)
            ShowCategory(_rows.Row);
    }

    /// <summary>This page wears the colours of the theme, so a preset shows at once.</summary>
    private void ApplyThemeLook()
    {
        if (_shell is null)
            return;
        var p = ProfilePalette.For(_s, Ps5Tokens.Style);
        _shell.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(p.Top, 0), new GradientStop(p.Bottom, 1) }
        };
        Background = new SolidColorBrush(p.Bottom);
    }

    private void BuildCategoryList()
    {
        for (var i = 0; i < _categories.Count; i++)
        {
            var c = _categories[i];
            var circle = Ps5Ui.Smooth(new Border
            {
                Width = 76,
                Height = 76,
                CornerRadius = new CornerRadius(Ps5Tokens.RoundIcons ? 38 : 8),
                Background = new SolidColorBrush(Ps5Tokens.Surface),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(0),
                Child = new PathIcon { Data = BuiltInIcons.GetGeometry(c.Icon), Width = 38, Height = 38, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            }, _motion);
            var label = Ps5Ui.Text(c.Name, 32, FontWeight.Normal);
            if (_motion)
                label.Transitions = new Avalonia.Animation.Transitions { new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) } };
            label.VerticalAlignment = VerticalAlignment.Center;
            var line = Ps5Ui.Smooth(new Border
            {
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 26, Children = { circle, label } }
            }, _motion);
            AutomationProperties.SetName(line, c.Name);
            var index = i;
            var item = new Ps5Focusable { Visual = circle, Activate = () => EnterDetails(), FocusScale = 1.1 };
            line.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(line).Properties.IsLeftButtonPressed)
                    return;
                _inDetails = false;
                _cats.FocusTo(item);
                _category = index;
                ShowCategory();
                EnterDetails();
            };
            _catList.Children.Add(line);
            _cats.AddRow(new[] { item });
            _labels.Add(label);
        }
    }

    private readonly List<TextBlock> _labels = new();

    private void OnCategoryFocus(Ps5Focusable? current)
    {
        _category = Math.Max(0, _cats.Row);
        // the list scrolls so the focused category is always on screen (eleven do not fit)
        const double step = 98, visible = 8;
        var first = Math.Max(0, Math.Min(_category - (visible - 2), _categories.Count - visible));
        _catList.RenderTransform = Ps5Ui.Translate(0, -first * step);
        for (var i = 0; i < _labels.Count; i++)
            _labels[i].Opacity = i == _category && !_inDetails ? 1 : _inDetails && i == _category ? 0.9 : 0.62;
        if (_categories.Count > 0 && (_rowViews.Count == 0 || _shownCategory != _category))
            ShowCategory();
    }

    private int _shownCategory = -1;

    /// <summary>Draws the details of the focused category on the right (the focus stays on the list).</summary>
    private void ShowCategory(int keepRow = 0)
    {
        _shownCategory = _category;
        var cat = _categories[_category];
        _detailTitle.Text = cat.Name;
        _rowsPanel.Children.Clear();
        _rows.Clear();
        _rowViews.Clear();
        if (keepRow == 0)
            _scroll = 0;
        _rowsPanel.RenderTransform = Ps5Ui.Translate(0, _scroll);
        foreach (var row in cat.Rows)
        {
            var (visual, item, refresh) = BuildRow(row);
            _rowsPanel.Children.Add(visual);
            if (item is not null)
            {
                _rows.AddRow(new[] { item });
                _rowViews[row] = (item, refresh);
            }
        }

        _rows.Start(keepRow);
        if (!_inDetails)
            ClearRowFocus();
        if (keepRow == 0)
            SlideIn();
    }

    /// <summary>The details of a newly chosen category fade and slide in from the right (240 ms).</summary>
    private void SlideIn()
    {
        if (!_motion || !IsVisible)
            return;
        foreach (var c in new Control[] { _detailTitle, _viewport })
        {
            c.Transitions = null;
            c.Opacity = 0;
            c.RenderTransform = Ps5Ui.Translate(40, 0);
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                c.Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(240), Easing = new Avalonia.Animation.Easings.CubicEaseOut() },
                    new Avalonia.Animation.TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(240), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }
                };
                c.Opacity = 1;
                c.RenderTransform = Ps5Ui.Translate(0, 0);
            }, Avalonia.Threading.DispatcherPriority.Render);
        }
    }

    private void ClearRowFocus()
    {
        foreach (var r in _rows.Rows)
            r[0].Visual.Background = Brushes.Transparent;
    }

    private (Control Visual, Ps5Focusable? Item, Action Refresh) BuildRow(Row row)
    {
        if (row is LiveRow live)
            return (new Border { Margin = new Thickness(0, 6, 0, 14), Child = live.Build() }, null, () => { });

        var label = Ps5Ui.Text(row.Label, 30, FontWeight.Normal);
        label.VerticalAlignment = VerticalAlignment.Center;
        var host = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(28, 0) };
        host.Children.Add(label);

        var focusable = row is not Info;
        var border = Ps5Ui.Smooth(new Border
        {
            Height = RowHeight,
            CornerRadius = new CornerRadius(Ps5Tokens.CardRadius),
            Background = Brushes.Transparent,
            Cursor = focusable ? new Cursor(StandardCursorType.Hand) : null,
            Child = host
        }, _motion);
        AutomationProperties.SetName(border, row.Label);
        if (_motion)
            border.Transitions?.Add(new Avalonia.Animation.BrushTransition { Property = Border.BackgroundProperty, Duration = TimeSpan.FromMilliseconds(160) });

        Action refresh = () => { };
        Action activate = () => { };

        switch (row)
        {
            case Toggle t:
            {
                var knob = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4) };
                var track = new Border { Width = 88, Height = 44, CornerRadius = new CornerRadius(22), Child = knob, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(track, 1);
                host.Children.Add(track);
                refresh = () =>
                {
                    var on = t.Get();
                    track.Background = new SolidColorBrush(on ? Ps5Tokens.Accent : Color.FromArgb(90, 255, 255, 255));
                    knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                };
                activate = () => Set(() => t.Set(!t.Get()), refresh);
                break;
            }
            case Slider sl:
            {
                var value = Ps5Ui.Text(string.Empty, 28, FontWeight.SemiBold);
                value.Width = 110;
                value.TextAlignment = TextAlignment.Right;
                value.VerticalAlignment = VerticalAlignment.Center;
                var fill = new Border { Height = 10, CornerRadius = new CornerRadius(5), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
                var knob = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                var track = new Grid
                {
                    Width = 360,
                    Height = 40,
                    Background = Brushes.Transparent,
                    Children =
                    {
                        new Border { Height = 10, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Center },
                        fill, knob
                    }
                };
                fill.VerticalAlignment = VerticalAlignment.Center;
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, VerticalAlignment = VerticalAlignment.Center, Children = { track, value } };
                Grid.SetColumn(line, 1);
                host.Children.Add(line);
                refresh = () =>
                {
                    var v = Math.Clamp(sl.Get(), sl.Min, sl.Max);
                    var ratio = (v - sl.Min) / (double)(sl.Max - sl.Min);
                    fill.Width = 360 * ratio;
                    knob.Margin = new Thickness((360 - 30) * ratio, 0, 0, 0);
                    value.Text = sl.Format?.Invoke(v) ?? v + sl.Unit;
                };
                track.PointerPressed += (_, e) =>
                {
                    if (!e.GetCurrentPoint(track).Properties.IsLeftButtonPressed)
                        return;
                    var ratio = Math.Clamp(e.GetPosition(track).X / track.Width, 0, 1);
                    var raw = sl.Min + ratio * (sl.Max - sl.Min);
                    var snapped = sl.Min + (int)Math.Round((raw - sl.Min) / sl.Step) * sl.Step;
                    Set(() => sl.Set(Math.Clamp(snapped, sl.Min, sl.Max)), refresh);
                    e.Handled = true;
                };
                break;
            }
            case Choice ch:
            {
                var value = Ps5Ui.Text(string.Empty, 28, FontWeight.SemiBold);
                value.VerticalAlignment = VerticalAlignment.Center;
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, VerticalAlignment = VerticalAlignment.Center, Children = { Ps5Ui.Text("‹", 34, opacity: 0.7), value, Ps5Ui.Text("›", 34, opacity: 0.7) } };
                Grid.SetColumn(line, 1);
                host.Children.Add(line);
                refresh = () => value.Text = ch.Options[Math.Clamp(ch.Get(), 0, ch.Options.Count - 1)];
                activate = () => Set(() => ch.Set((ch.Get() + 1) % ch.Options.Count), refresh);
                break;
            }
            case ActionRow a:
            {
                var chevron = Ps5Ui.Text("›", 44, opacity: 0.8);
                chevron.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(chevron, 1);
                host.Children.Add(chevron);
                activate = () => a.Run?.Invoke();
                break;
            }
            case TextRow tr:
            {
                var value = Ps5Ui.Text(string.Empty, 28, FontWeight.SemiBold);
                value.VerticalAlignment = VerticalAlignment.Center;
                value.MaxWidth = 520;
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, VerticalAlignment = VerticalAlignment.Center, Children = { value, Ps5Ui.Text("✎", 30, opacity: 0.7) } };
                Grid.SetColumn(line, 1);
                host.Children.Add(line);
                refresh = () => value.Text = string.IsNullOrWhiteSpace(tr.Get()) ? "(empty)" : tr.Get();
                activate = () => Ps5TextPrompt.Show(_s, tr.Label, tr.Get(), text =>
                {
                    Set(() => tr.Set(text), refresh);
                }, tr.Max);
                break;
            }
            case Info:
                label.Foreground = new SolidColorBrush(Ps5Tokens.TextSecondary);
                break;
        }

        refresh();
        Ps5Focusable? item = null;
        if (focusable)
        {
            item = new Ps5Focusable { Visual = border, Activate = activate, FocusScale = 1.0 };
            var captured = item;
            border.PointerPressed += (_, e) =>
            {
                if (e.Handled || !e.GetCurrentPoint(border).Properties.IsLeftButtonPressed)
                    return;
                _inDetails = true;
                _rows.FocusTo(captured);
                captured.Activate();
            };
        }

        // a thin divider under the row, like the real settings list
        var wrapper = new StackPanel { Children = { border, new Border { Height = 1, Margin = new Thickness(28, 0), Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)) } } };
        return (wrapper, item, refresh);
    }

    private void Set(Action change, Action refresh)
    {
        change();
        _model.Changed = true;
        refresh();
    }

    private void EnterDetails()
    {
        if (_rows.Rows.Count == 0)
            return;
        _inDetails = true;
        OnCategoryFocus(_cats.Current);
        _rows.Start(0);
        ApplyRowLook();
    }

    /// <summary>A page with a single row (Sound): confirming it applies it and goes back to the list of pages.</summary>
    private void ActivateRow()
    {
        _rows.Activate();
        if (_rows.Rows.Count <= 1)
            LeaveDetails();
    }

    private void LeaveDetails()
    {
        _inDetails = false;
        ClearRowFocus();
        OnCategoryFocus(_cats.Current);
    }

    private void ApplyRowLook()
    {
        foreach (var r in _rows.Rows)
        {
            var focused = _inDetails && ReferenceEquals(r[0], _rows.Current);
            r[0].Visual.BorderThickness = new Thickness(0);
            r[0].Visual.BoxShadow = default;
            r[0].Visual.Background = focused ? new SolidColorBrush(Ps5Tokens.SurfaceFocus) : Brushes.Transparent;
        }
    }

    private void ScrollToFocus()
    {
        ApplyRowLook();
        if (!_inDetails || _rows.Current is not { } cur)
            return;
        _rowsPanel.UpdateLayout();
        var parent = cur.Visual.Parent as Control;
        var top = parent?.Bounds.Top ?? 0;
        var bottom = top + Math.Max(RowHeight, parent?.Bounds.Height ?? RowHeight);
        var shown = -_scroll;
        if (top < shown)
            shown = top;
        else if (bottom > shown + ViewportHeight)
            shown = bottom - ViewportHeight;
        _scroll = -shown;
        _rowsPanel.RenderTransform = Ps5Ui.Translate(0, _scroll);
    }

    // ── test / input helpers ─────────────────────────────────────────────────

    /// <summary>Left / right on the focused row: a slider moves, a choice steps, a switch is set off / on.</summary>
    private bool Adjust(int delta)
    {
        if (_rows.Current is null)
            return false;
        var row = _rowViews.FirstOrDefault(kv => ReferenceEquals(kv.Value.Item, _rows.Current)).Key;
        switch (row)
        {
            case Slider sl:
                Set(() => sl.Set(Math.Clamp(sl.Get() + delta * sl.Step, sl.Min, sl.Max)), _rowViews[row].Refresh);
                return true;
            case Choice ch:
                Set(() => ch.Set((ch.Get() + delta + ch.Options.Count) % ch.Options.Count), _rowViews[row].Refresh);
                return true;
            case Toggle t:
                if (t.Get() == (delta > 0))
                    return false;                  // already that way: left then leaves for the list
                Set(() => t.Set(delta > 0), _rowViews[row].Refresh);
                return true;
        }

        return false;
    }

    private void Horizontal(int delta)
    {
        if (!_inDetails)
        {
            if (delta > 0)
                EnterDetails();
            return;
        }

        if (Adjust(delta))
            Ps5Sounds.Moved();                 // a slider, choice or switch changed: a tick
        else if (delta < 0)
            LeaveDetails();
    }

    private void Vertical(int delta)
    {
        if (_inDetails)
            _rows.Move(0, delta);
        else
            _cats.Move(0, delta);
    }

    private void Back()
    {
        if (_inDetails)
            LeaveDetails();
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
            case Key.Enter or Key.Space:
                if (_inDetails) ActivateRow(); else EnterDetails();
                break;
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
            case "FaceBottom":
                if (_inDetails) ActivateRow(); else EnterDetails();
                return true;
            case "FaceTop": _model.ApplyPendingStyle(); return true;
            case "FaceRight" or "Back": Back(); return true;
            case "Start": Close(); return true;
        }

        return false;
    }
}
