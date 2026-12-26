using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>
/// Settings → Controller: a DS4Windows-style mapper for every controller the launcher supports. Enable switch on top, profiles, an
/// interactive controller picture (hover and click a button), per-button output (key, combo, mouse, turbo, toggle, shift layer),
/// stick / trigger tuning, light bar, per-program auto-switching and a live input view.
/// </summary>
public sealed class ControllerRemapPanel : UserControl
{
    private ControllerRemapSettings _s = new();
    private IGamepadInputService? _gamepad;
    private ControllerRemapService? _service;
    private bool _loading;

    private readonly CheckBox _enable = new() { Content = "Enable the controller mapper", FontWeight = FontWeight.SemiBold, MinHeight = 44 };
    private readonly TextBlock _conflict = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.85, IsVisible = false };
    private readonly ComboBox _profiles = new() { MinWidth = 280, MinHeight = 38 };
    private readonly TextBox _profileName = new() { MinWidth = 220, MinHeight = 38, Watermark = "Profile name" };
    private readonly TextBlock _defaultBadge = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75, FontSize = 12 };
    private readonly ControllerMapView _map = new() { MaxHeight = 360 };
    private readonly TextBlock _selectedLabel = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, Text = "Click a button on the controller" };
    private readonly ComboBox _output = new() { MinWidth = 220, MinHeight = 38 };
    private readonly TextBox _key = new() { MinWidth = 200, MinHeight = 38, Watermark = "Click here, then press the key or combination", IsReadOnly = true };
    // Controller-only editing: pick the key from a list and add modifiers with check boxes (no keyboard needed).
    private readonly ComboBox _keyPick = new() { MinWidth = 150, MinHeight = 38, PlaceholderText = "or pick a key…" };
    private readonly CheckBox _modCtrl = new() { Content = "Ctrl" };
    private readonly CheckBox _modShift = new() { Content = "Shift" };
    private readonly CheckBox _modAlt = new() { Content = "Alt" };
    private readonly CheckBox _modWin = new() { Content = "Win" };
    private readonly ComboBox _buttonPicker = new() { MinWidth = 240, MinHeight = 38, PlaceholderText = "Pick a button / stick direction…" };
    private static readonly string[] KeyChoices = BuildKeyChoices();

    private static string[] BuildKeyChoices() =>
        Enumerable.Range('A', 26).Select(c => ((char)c).ToString())
            .Concat(Enumerable.Range(0, 10).Select(i => i.ToString()))
            .Concat(Enumerable.Range(1, 12).Select(i => "F" + i))
            .Concat(new[] { "Space", "Enter", "Escape", "Tab", "Backspace", "Delete", "Insert", "Home", "End", "PageUp", "PageDown", "Left", "Right", "Up", "Down", ",", ".", "-", "=", "/", ";", "'", "[", "]", "\\", "`", "Shift", "Ctrl", "Alt", "Win", "CapsLock" })
            .ToArray();

    private readonly CheckBox _turbo = new() { Content = "Turbo (repeat while held)" };
    private readonly NumericUpDown _turboRate = new() { Minimum = 1, Maximum = 40, Value = 10, Width = 120, FormatString = "0 'per second'" };
    private readonly CheckBox _toggle = new() { Content = "Toggle (press once to hold, again to release)" };
    private readonly ComboBox _shiftButton = new() { MinWidth = 200, MinHeight = 36 };
    private readonly CheckBox _editShift = new() { Content = "Edit the shift layer" };
    private readonly WrapPanel _chips = new();
    private readonly StackPanel _programs = new() { Spacing = 6 };
    private readonly CheckBox _auto = new() { Content = "Switch profile by the program in front" };
    private readonly CheckBox _pause = new() { Content = "Pause the mapper while a RadialLauncher menu or this window is open" };
    private readonly TextBlock _gameStatus = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _live = new() { FontFamily = new FontFamily("Menlo, Consolas, monospace"), FontSize = 13 };
    private readonly ProgressBar _barLX = Bar(-1, 1), _barLY = Bar(-1, 1), _barRX = Bar(-1, 1), _barRY = Bar(-1, 1), _barLT = Bar(0, 1), _barRT = Bar(0, 1);
    private readonly TextBlock _controllerInfo = new() { Opacity = 0.8, FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private DispatcherTimer? _liveTimer;

    private readonly RemapPreviewControl _preview = new();

    /// <summary>The list of your controllers (names, colours, battery): part of the Controller section.</summary>
    public ControllersPanel MyControllers { get; } = new();
    private string _selectedId = string.Empty;           // profile key: FaceBottom, LB, LStickUp ...
    private bool _capturing;

    public event Action? Changed;

    private ControllerRemapProfile Profile => _s.Profiles.FirstOrDefault(p => p.Id == (_profiles.SelectedItem as ProfileItem)?.Id) ?? _s.DefaultProfile ?? new ControllerRemapProfile();

    private sealed record ProfileItem(Guid Id, string Name)
    {
        public override string ToString() => Name;
    }

    private static ProgressBar Bar(double min, double max) => new() { Minimum = min, Maximum = max, Height = 10, MinWidth = 200, MaxWidth = 280 };

    public ControllerRemapPanel()
    {
        _output.ItemsSource = Enum.GetValues<RemapOutput>().Select(o => new OutputItem(o)).ToList();
        _map.Bindings = new Dictionary<string, string>();
        _map.ButtonClicked += (_, normalized) => Select(MapNormalizedToProfileKey(normalized), normalized);

        _enable.IsCheckedChanged += (_, _) => { if (!_loading) { _s.Enabled = _enable.IsChecked == true; Touch(); UpdateConflict(); } };
        _profiles.SelectionChanged += (_, _) => { if (!_loading) { RefreshProfile(); } };
        _profileName.TextChanged += (_, _) =>
        {
            if (_loading) return;
            var p = Profile;
            var text = _profileName.Text ?? p.Name;
            if (text == p.Name) return;        // TextChanged is raised later than Load(); only real edits count
            p.Name = text;
            RefreshProfileList();
            Touch();
        };
        _output.SelectionChanged += (_, _) => { if (!_loading) ApplyEditor(); };
        _turbo.IsCheckedChanged += (_, _) => { if (!_loading) ApplyEditor(); };
        _toggle.IsCheckedChanged += (_, _) => { if (!_loading) ApplyEditor(); };
        _turboRate.ValueChanged += (_, _) => { if (!_loading) ApplyEditor(); };
        _editShift.IsCheckedChanged += (_, _) => { if (!_loading) { LoadEditor(); RefreshChips(); RefreshDiagram(); } };
        _shiftButton.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            Profile.ShiftButton = _shiftButton.SelectedItem is ButtonItem b && b.Key.Length > 0 ? b.Key : string.Empty;
            Touch();
        };
        _auto.IsCheckedChanged += (_, _) => { if (!_loading) { _s.AutoSwitch = _auto.IsChecked == true; Touch(); } };
        _pause.IsCheckedChanged += (_, _) => { if (!_loading) { _s.PauseWhileMenuOpen = _pause.IsChecked == true; Touch(); } };
        _key.GotFocus += (_, _) => { _capturing = true; _key.Text = string.IsNullOrEmpty(_selectedId) ? "First click a button on the controller picture" : "Press the key or combination…"; };
        _key.LostFocus += (_, _) => { _capturing = false; LoadEditor(); };
        _key.AddHandler(KeyDownEvent, OnKeyCapture, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _keyPick.ItemsSource = KeyChoices;
        _keyPick.SelectionChanged += (_, _) => { if (!_loading) ApplyKeyPicker(); };
        foreach (var m in new[] { _modCtrl, _modShift, _modAlt, _modWin })
            m.IsCheckedChanged += (_, _) => { if (!_loading) ApplyKeyPicker(); };
        _buttonPicker.SelectionChanged += (_, _) => { if (!_loading && _buttonPicker.SelectedItem is ButtonItem b) Select(b.Key, null); };
        _key.Focusable = true;
        _key.PointerPressed += (_, _) => _key.Focus();
        _map.PropertyChanged += (_, e) =>
        {
            if (!_loading && e.Property == ControllerMapView.SelectedControllerProperty)
            {
                _s.DiagramController = _map.SelectedController ?? string.Empty;
                Touch(quiet: true);
            }
        };

        Content = BuildLayout();
        AttachedToVisualTree += (_, _) => { StartLive(); if (_gamepad is not null) { _gamepad.SnapshotUpdated -= OnLiveSnapshot; _gamepad.SnapshotUpdated += OnLiveSnapshot; } };
        DetachedFromVisualTree += (_, _) => { _liveTimer?.Stop(); if (_gamepad is not null) _gamepad.SnapshotUpdated -= OnLiveSnapshot; };
    }

    private sealed record OutputItem(RemapOutput Value)
    {
        public override string ToString() => Value switch
        {
            RemapOutput.Default => "Default (leave the button alone)",
            RemapOutput.Disabled => "Disabled (send nothing)",
            RemapOutput.Key => "Keyboard key / combination",
            RemapOutput.MouseLeft => "Mouse: left button",
            RemapOutput.MouseRight => "Mouse: right button",
            RemapOutput.MouseMiddle => "Mouse: middle button",
            RemapOutput.WheelUp => "Mouse: wheel up",
            RemapOutput.WheelDown => "Mouse: wheel down",
            RemapOutput.NextProfile => "Switch to the next profile",
            RemapOutput.PreviousProfile => "Switch to the previous profile",
            _ => Value.ToString()
        };
    }

    private sealed record ButtonItem(string Key, string Label)
    {
        public override string ToString() => Label;
    }

    // ── layout ───────────────────────────────────────────────────────────────

    private Control BuildLayout()
    {
        var root = new StackPanel { Spacing = 14, Margin = new Thickness(0, 10, 14, 48) };

        // 1. enable
        root.Children.Add(Card(
            _enable,
            new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Opacity = 0.8,
                Text = "Works like DS4Windows for every controller (DualSense, DualShock 4/3, Xbox One/Series/360, Switch Pro, Steam Deck ...): remap buttons, sticks and triggers to keyboard and mouse, with profiles per game. " +
                       "Turn it off when Steam Input or DS4Windows already handles your controller, otherwise both will react to the same buttons."
            },
            _conflict));

        // 2. profiles
        var newBtn = Btn("New", () => AddProfile(blank: true));
        var dupBtn = Btn("Duplicate", () => AddProfile(blank: false));
        var delBtn = Btn("Delete", DeleteProfile);
        var defBtn = Btn("Use as default", () => { _s.DefaultProfileId = Profile.Id; Touch(); RefreshProfileList(); });
        var expBtn = Btn("Export…", async () => await ExportAsync());
        var impBtn = Btn("Import…", async () => await ImportAsync());
        root.Children.Add(Card(
            new TextBlock { Text = "Profile", FontSize = 17, FontWeight = FontWeight.SemiBold },
            new WrapPanel { Children = { _profiles, Space(), _profileName, Space(), _defaultBadge } },
            new WrapPanel { Children = { newBtn, dupBtn, delBtn, defBtn, expBtn, impBtn } },
            new TextBlock { Text = "The default profile is used when no program-specific profile applies. Built-in profiles can be edited, duplicated or deleted.", FontSize = 11.5, Opacity = 0.7, TextWrapping = TextWrapping.Wrap }));

        // 3. tabs
        var tabs = new TabControl();
        tabs.Classes.Add("level2");
        tabs.Items.Add(new TabItem { Header = "My controllers", Content = MyControllers });
        tabs.Items.Add(new TabItem { Header = "Buttons", Content = ButtonsTab() });
        tabs.Items.Add(new TabItem { Header = "Sticks & triggers", Content = SticksTab() });
        tabs.Items.Add(new TabItem { Header = "Light bar & rumble", Content = LightTab() });
        tabs.Items.Add(new TabItem { Header = "Games", Content = GamesTab() });
        tabs.Items.Add(new TabItem { Header = "Live view", Content = LiveTab() });
        tabs.Items.Add(new TabItem { Header = "Mapping preview", Content = new ScrollViewer { Content = new StackPanel { Margin = new Thickness(0, 10, 14, 24), Children = { _preview } } } });
        root.Children.Add(tabs);
        root.Margin = new Thickness(0, 0, 14, 48);
        return new ScrollViewer { Content = root, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }

    private static Border Card(params Control[] children)
    {
        var sp = new StackPanel { Spacing = 8 };
        foreach (var c in children) sp.Children.Add(c);
        var b = new Border { Child = sp };
        b.Classes.Add("card");
        return b;
    }

    private static Control Space() => new Border { Width = 10, Height = 6 };

    private static Button Btn(string text, Action click)
    {
        var b = new Button { Content = text, MinHeight = 38, Margin = new Thickness(0, 0, 8, 4) };
        b.Click += (_, _) => click();
        return b;
    }

    private static Button Btn(string text, Func<Task> click)
    {
        var b = new Button { Content = text, MinHeight = 38, Margin = new Thickness(0, 0, 8, 4) };
        b.Click += async (_, _) => await click();
        return b;
    }

    private Control ButtonsTab()
    {
        var stickPicker = new ComboBox { MinWidth = 260, MinHeight = 38, PlaceholderText = "Or pick a stick direction…" };
        stickPicker.ItemsSource = new[]
        {
            new ButtonItem("LStickUp", "Left stick up"), new ButtonItem("LStickDown", "Left stick down"), new ButtonItem("LStickLeft", "Left stick left"), new ButtonItem("LStickRight", "Left stick right"),
            new ButtonItem("RStickUp", "Right stick up"), new ButtonItem("RStickDown", "Right stick down"), new ButtonItem("RStickLeft", "Right stick left"), new ButtonItem("RStickRight", "Right stick right")
        };
        stickPicker.SelectionChanged += (_, _) => { if (!_loading && stickPicker.SelectedItem is ButtonItem b) Select(b.Key, null); };

        var diagram = new Border { Padding = new Thickness(14), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1) };
        diagram.Bind(Border.BackgroundProperty, diagram.GetResourceObservable("ThemeSurfaceBrush"));
        diagram.Bind(Border.BorderBrushProperty, diagram.GetResourceObservable("ThemeBorderBrush"));
        diagram.Child = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Hover a button to see it, click it to choose what it does. Pick your controller model in the list above the picture.", FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center },
                _map,
                _controllerInfo
            }
        };

        var editor = Card(
            new TextBlock { Text = "Selected button", FontSize = 11, Opacity = 0.7 },
            _selectedLabel,
            new WrapPanel { Children = { Label("Button"), _buttonPicker } },
            new WrapPanel { Children = { Label("Output"), _output, Space(), stickPicker } },
            new WrapPanel { Children = { Label("Key"), _key, Space(), _keyPick } },
            new WrapPanel { Children = { Label("With"), _modCtrl, _modShift, _modAlt, _modWin } },
            new WrapPanel { Children = { _turbo, Space(), _turboRate } },
            _toggle,
            new Border { Height = 4 },
            new TextBlock { Text = "Shift layer", FontWeight = FontWeight.SemiBold },
            new WrapPanel { Children = { Label("Hold"), _shiftButton, Space(), _editShift } },
            new TextBlock { Text = "While the chosen button is held, every other button uses the shift layer: a second set of mappings (like DS4Windows' shift modifier).", FontSize = 11.5, Opacity = 0.7, TextWrapping = TextWrapping.Wrap },
            new Border { Height = 4 },
            new TextBlock { Text = "Everything mapped in this profile", FontSize = 12, FontWeight = FontWeight.SemiBold, Opacity = 0.8 },
            _chips);

        return new StackPanel { Spacing = 12, Margin = new Thickness(0, 10, 14, 48), Children = { diagram, editor } };
    }

    private static TextBlock Label(string t) => new() { Text = t, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Width = 70 };

    private readonly List<Action> _stickRefresh = new();

    private Control StickBlock(string title, Func<StickRemap> get)
    {
        var mode = new ComboBox { MinWidth = 240, MinHeight = 38, ItemsSource = new[]
        {
            new ModeItem(StickMode.Default, "Default (leave alone)"), new ModeItem(StickMode.Disabled, "Disabled"), new ModeItem(StickMode.Mouse, "Mouse movement"),
            new ModeItem(StickMode.Wasd, "W A S D keys"), new ModeItem(StickMode.Arrows, "Arrow keys"), new ModeItem(StickMode.Scroll, "Mouse wheel (scroll)")
        } };
        var curve = new ComboBox { MinWidth = 240, MinHeight = 38, ItemsSource = Enum.GetValues<ResponseCurve>() };
        var dz = new Slider { Minimum = 0, Maximum = 80, Width = 260 };
        var sens = new Slider { Minimum = 10, Maximum = 500, Width = 260 };
        var dzText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 150 };
        var sensText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 150 };
        var invX = new CheckBox { Content = "Invert X" };
        var invY = new CheckBox { Content = "Invert Y" };

        void Load()
        {
            var st = get();
            _loading = true;
            mode.SelectedItem = ((IEnumerable<ModeItem>)mode.ItemsSource!).First(m => m.Value == st.Mode);
            curve.SelectedItem = st.Curve;
            dz.Value = st.DeadZonePercent;
            sens.Value = st.SensitivityPercent;
            invX.IsChecked = st.InvertX;
            invY.IsChecked = st.InvertY;
            dzText.Text = $"Dead zone {st.DeadZonePercent}%";
            sensText.Text = $"Sensitivity {st.SensitivityPercent}%";
            _loading = false;
        }

        void Save()
        {
            if (_loading) return;
            var st = get();
            if (mode.SelectedItem is ModeItem m) st.Mode = m.Value;
            if (curve.SelectedItem is ResponseCurve c) st.Curve = c;
            st.DeadZonePercent = (int)dz.Value;
            st.SensitivityPercent = (int)sens.Value;
            st.InvertX = invX.IsChecked == true;
            st.InvertY = invY.IsChecked == true;
            dzText.Text = $"Dead zone {st.DeadZonePercent}%";
            sensText.Text = $"Sensitivity {st.SensitivityPercent}%";
            Touch();
        }

        mode.SelectionChanged += (_, _) => Save();
        curve.SelectionChanged += (_, _) => Save();
        dz.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) Save(); };
        sens.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) Save(); };
        invX.IsCheckedChanged += (_, _) => Save();
        invY.IsCheckedChanged += (_, _) => Save();
        _stickRefresh.Add(Load);

        return Card(
            new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeight.SemiBold },
            new WrapPanel { Children = { Label("Mode"), mode, Space(), Label("Curve"), curve } },
            new WrapPanel { Children = { dzText, dz } },
            new WrapPanel { Children = { sensText, sens } },
            new WrapPanel { Children = { invX, Space(), invY } });
    }

    private sealed record ModeItem(StickMode Value, string Text)
    {
        public override string ToString() => Text;
    }

    private Control SticksTab()
    {
        var mouseSpeed = new Slider { Minimum = 200, Maximum = 4000, Width = 300 };
        var mouseText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 220 };
        var trig = new Slider { Minimum = 5, Maximum = 95, Width = 300 };
        var trigText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, MinWidth = 220 };
        void Load()
        {
            _loading = true;
            mouseSpeed.Value = Profile.MouseSpeedPixelsPerSecond;
            trig.Value = Profile.TriggerThresholdPercent;
            mouseText.Text = $"Mouse speed {Profile.MouseSpeedPixelsPerSecond} px/s at full tilt";
            trigText.Text = $"Trigger counts as pressed at {Profile.TriggerThresholdPercent}%";
            _loading = false;
        }
        mouseSpeed.PropertyChanged += (_, e) => { if (!_loading && e.Property == Slider.ValueProperty) { Profile.MouseSpeedPixelsPerSecond = (int)mouseSpeed.Value; mouseText.Text = $"Mouse speed {Profile.MouseSpeedPixelsPerSecond} px/s at full tilt"; Touch(); } };
        trig.PropertyChanged += (_, e) => { if (!_loading && e.Property == Slider.ValueProperty) { Profile.TriggerThresholdPercent = (int)trig.Value; trigText.Text = $"Trigger counts as pressed at {Profile.TriggerThresholdPercent}%"; Touch(); } };
        _stickRefresh.Add(Load);

        return new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(0, 10, 14, 48),
            Children =
            {
                StickBlock("Left stick", () => Profile.LeftStick),
                StickBlock("Right stick", () => Profile.RightStick),
                Card(new TextBlock { Text = "Mouse & triggers", FontSize = 17, FontWeight = FontWeight.SemiBold },
                     new WrapPanel { Children = { mouseText, mouseSpeed } },
                     new WrapPanel { Children = { trigText, trig } },
                     new TextBlock { Text = "Map LT / RT (and the stick directions) like any other button in the Buttons tab.", FontSize = 11.5, Opacity = 0.7 })
            }
        };
    }

    private Control LightTab()
    {
        var mode = new ComboBox { MinWidth = 240, MinHeight = 38, ItemsSource = Enum.GetValues<LightbarMode>() };
        var color = new TextBox { Width = 140, MinHeight = 38, Watermark = "#RRGGBB" };
        var swatch = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray };
        void Show()
        {
            _loading = true;
            mode.SelectedItem = Profile.Lightbar.Mode;
            color.Text = Profile.Lightbar.Color;
            swatch.Background = Color.TryParse(Profile.Lightbar.Color, out var c) ? new SolidColorBrush(c) : Brushes.Transparent;
            _loading = false;
        }
        mode.SelectionChanged += (_, _) => { if (!_loading && mode.SelectedItem is LightbarMode m) { Profile.Lightbar.Mode = m; Touch(); } };
        color.TextChanged += (_, _) =>
        {
            if (_loading || (color.Text ?? string.Empty) == Profile.Lightbar.Color) return;
            Profile.Lightbar.Color = color.Text ?? string.Empty;
            swatch.Background = Color.TryParse(color.Text, out var c) ? new SolidColorBrush(c) : Brushes.Transparent;
            Touch();
        };
        _stickRefresh.Add(Show);

        var test = Btn("Test rumble", () => _gamepad?.Rumble(0.8f, 500));
        return new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(0, 10, 14, 48),
            Children =
            {
                Card(
                    new TextBlock { Text = "Light bar (DualShock 4 / DualSense)", FontSize = 17, FontWeight = FontWeight.SemiBold },
                    new WrapPanel { Children = { Label("Mode"), mode, Space(), Label("Colour"), color, Space(), swatch } },
                    new TextBlock { Text = "Static uses the colour; Rainbow fades through all colours; Battery goes from green (full) to red (empty); Off switches the light off. Needs SDL2 (see Input & Controls).", FontSize = 11.5, Opacity = 0.7, TextWrapping = TextWrapping.Wrap }),
                Card(
                    new TextBlock { Text = "Rumble", FontSize = 17, FontWeight = FontWeight.SemiBold },
                    new WrapPanel { Children = { test } },
                    new TextBlock { Text = "Games keep their own rumble: a mapper that sends keyboard and mouse cannot forward it. The launcher's own menu rumble is set under Input & Controls.", FontSize = 11.5, Opacity = 0.7, TextWrapping = TextWrapping.Wrap })
            }
        };
    }

    private Control GamesTab()
    {
        var add = Btn("Pick a running program…", async () =>
        {
            if (TopLevel.GetTopLevel(this) is Window w && await ProgramPickerWindow.PickAsync(w) is { Length: > 0 } picked)
            {
                var name = picked.Split('/', '\\').Last();
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                if (!Profile.Programs.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    Profile.Programs.Add(name);
                    Touch();
                    RefreshPrograms();
                }
            }
        });
        var typed = new TextBox { MinWidth = 220, MinHeight = 38, Watermark = "or type a program name, e.g. eldenring" };
        var addTyped = Btn("Add", () =>
        {
            var n = (typed.Text ?? string.Empty).Trim();
            if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n[..^4];
            if (n.Length > 0 && !Profile.Programs.Contains(n, StringComparer.OrdinalIgnoreCase))
            {
                Profile.Programs.Add(n);
                typed.Text = string.Empty;
                Touch();
                RefreshPrograms();
            }
        });
        var newForGame = Btn("New profile for a game…", async () =>
        {
            if (TopLevel.GetTopLevel(this) is not Window w || await ProgramPickerWindow.PickAsync(w) is not { Length: > 0 } picked)
                return;
            var program = ControllerRemapSettings.NormalizeProgram(picked);
            var existing = _s.Profiles.FirstOrDefault(p => p.Programs.Any(x => string.Equals(ControllerRemapSettings.NormalizeProgram(x), program, StringComparison.OrdinalIgnoreCase)));
            if (existing is not null)
            {
                _profiles.SelectedItem = ((IEnumerable<ProfileItem>)_profiles.ItemsSource!).First(i => i.Id == existing.Id);
                return;
            }

            // Starts as a copy of the profile you are editing, named after the game, switching on whenever the game is in front.
            var p2 = Profile.Clone();
            p2.Id = Guid.NewGuid();
            p2.Name = program;
            p2.IsBuiltIn = false;
            p2.Programs = new List<string> { program };
            _s.Profiles.Add(p2);
            RefreshProfileList();
            _profiles.SelectedItem = ((IEnumerable<ProfileItem>)_profiles.ItemsSource!).First(i => i.Id == p2.Id);
            Touch();
        });

        return new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(0, 10, 14, 48),
            Children =
            {
                Card(new TextBlock { Text = "Mapping per game", FontSize = 17, FontWeight = FontWeight.SemiBold },
                     new TextBlock { Text = "Give each game its own mapping: press \"New profile for a game…\", pick the game, then change its buttons, sticks and triggers in the other tabs. While that game is in front, its profile is used; for everything else the default profile applies.", FontSize = 12, Opacity = 0.8, TextWrapping = TextWrapping.Wrap },
                     new WrapPanel { Children = { newForGame } },
                     _gameStatus),
                Card(_auto, _pause,
                     new TextBlock { Text = "Auto-switching reads the program whose window is in front: Windows always, Linux with X11 (needs xdotool), macOS (asks once for permission to control System Events). Where that is not possible, a profile applies while one of its programs is running, or switch yourself with a button mapped to Next profile.", FontSize = 11.5, Opacity = 0.7, TextWrapping = TextWrapping.Wrap }),
                Card(new TextBlock { Text = "Programs that use the selected profile", FontSize = 17, FontWeight = FontWeight.SemiBold },
                     _programs,
                     new WrapPanel { Children = { add, typed, Space(), addTyped } },
                     new TextBlock { Text = "When one of these programs is in front, this profile is used. Leave the list empty for a profile you switch to yourself or make the default.", FontSize = 11.5, Opacity = 0.7, TextWrapping = TextWrapping.Wrap })
            }
        };
    }

    private Control LiveTab()
    {
        Control Row(string name, ProgressBar bar) => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new TextBlock { Text = name, Width = 90, VerticalAlignment = VerticalAlignment.Center }, bar } };
        return new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(0, 10, 14, 48),
            Children =
            {
                Card(new TextBlock { Text = "Input viewer", FontSize = 17, FontWeight = FontWeight.SemiBold },
                     new TextBlock { Text = "Move the sticks and press buttons to check the readings, dead zones and trigger points.", FontSize = 12, Opacity = 0.75 },
                     Row("Left X", _barLX), Row("Left Y", _barLY), Row("Right X", _barRX), Row("Right Y", _barRY), Row("LT", _barLT), Row("RT", _barRT),
                     _live)
            }
        };
    }

    // ── loading / state ──────────────────────────────────────────────────────

    public void Load(ControllerRemapSettings settings, IGamepadInputService? gamepad, ControllerRemapService? service)
    {
        _loading = true;
        _s = settings;
        _s.EnsureDefaults();
        if (_gamepad is not null) _gamepad.SnapshotUpdated -= OnLiveSnapshot;
        _gamepad = gamepad;
        if (_gamepad is not null && Avalonia.VisualTree.VisualExtensions.GetVisualRoot(this) is not null) _gamepad.SnapshotUpdated += OnLiveSnapshot;
        _service = service;
        _enable.IsChecked = _s.Enabled;
        _auto.IsChecked = _s.AutoSwitch;
        _pause.IsChecked = _s.PauseWhileMenuOpen;
        RefreshProfileList();
        _loading = false;
        RefreshProfile();
        UpdateConflict();
        DetectController();
    }

    private void DetectController()
    {
        var pads = _gamepad?.GetConnectedControllers();
        var name = pads is { Count: > 0 } ? pads[0].Name : null;
        _controllerInfo.Text = name is null
            ? "No controller detected. Connect one (and enable the controller listener under Input & Controls) to try the mapping."
            : $"Connected: {name}" + (pads![0].BatteryPercent is { } pct ? $" · battery {pct}%{(pads[0].IsCharging ? " (charging)" : string.Empty)}" : string.Empty);

        var id = _s.DiagramController;
        if (string.IsNullOrWhiteSpace(id) && name is not null)
        {
            var n = name.ToLowerInvariant();
            id = n.Contains("dualsense") ? "dualsense"
                : n.Contains("dualshock") || n.Contains("ps4") || n.Contains("wireless controller") ? "dualshock4"
                : n.Contains("series") ? "xbox_series"
                : n.Contains("360") ? "xbox_360"
                : n.Contains("xbox") ? "xbox_one"
                : n.Contains("pro controller") ? "switch_pro"
                : n.Contains("deck") ? "steam_deck"
                : string.Empty;
        }

        if (!string.IsNullOrWhiteSpace(id))
            _map.SelectedController = id;
    }

    private void UpdateConflict()
    {
        var running = false;
        try
        {
            running = System.Diagnostics.Process.GetProcessesByName("steam").Length > 0 ||
                      System.Diagnostics.Process.GetProcessesByName("DS4Windows").Length > 0;
        }
        catch { }

        _conflict.IsVisible = _enable.IsChecked == true && running;
        _conflict.Text = "Steam or DS4Windows is running. If either maps this controller as well, keystrokes will be doubled: turn Steam Input off for it (Steam → Settings → Controller) or close DS4Windows.";
    }

    private void RefreshProfileList()
    {
        var keep = (_profiles.SelectedItem as ProfileItem)?.Id;
        var wasLoading = _loading;
        _loading = true;
        var items = _s.Profiles.Select(p => new ProfileItem(p.Id, p.Name)).ToList();
        _profiles.ItemsSource = items;
        _profiles.SelectedItem = items.FirstOrDefault(i => i.Id == keep) ?? items.FirstOrDefault(i => i.Id == _s.DefaultProfileId) ?? items.FirstOrDefault();
        _loading = wasLoading;
    }

    private void RefreshProfile()
    {
        var p = Profile;
        var wasLoading = _loading;
        _loading = true;
        _profileName.Text = p.Name;
        _defaultBadge.Text = p.Id == _s.DefaultProfileId ? "★ default profile" : string.Empty;
        _shiftButton.ItemsSource = new[] { new ButtonItem(string.Empty, "None (no shift layer)") }
            .Concat(ControllerRemapDefaults.AllButtons.Where(b => !b.Contains("Stick")).Select(b => new ButtonItem(b, ButtonName(b)))).ToList();
        _shiftButton.SelectedItem = ((IEnumerable<ButtonItem>)_shiftButton.ItemsSource).FirstOrDefault(b => b.Key == p.ShiftButton) ?? ((IEnumerable<ButtonItem>)_shiftButton.ItemsSource).First();
        _editShift.IsChecked = false;
        _loading = wasLoading;

        foreach (var r in _stickRefresh) r();
        RefreshPreview();
        RefreshPrograms();
        RefreshChips();
        RefreshDiagram();
        if (string.IsNullOrEmpty(_selectedId))
            ClearSelection();
        else
            LoadEditor();
    }

    private void RefreshPreview()
    {
        var id = (_s.DiagramController ?? string.Empty).ToLowerInvariant();
        var key = id.Contains("dualsense") ? "PS5" : id.Contains("dualshock") || id.Contains("ps4") ? "PS4" : id.Contains("switch") || id.Contains("joycon") ? "SwitchPro" : id.Contains("steam") ? "SteamDeck" : "Xbox";
        _preview.Show(Profile, ControllerButtonLabels.FamilyOf(key), string.IsNullOrWhiteSpace(id) ? null : id);
    }

    // ── editing ──────────────────────────────────────────────────────────────

    private void Touch(bool quiet = false)
    {
        if (!quiet)
            Changed?.Invoke();
    }

    private Dictionary<string, RemapBinding> Layer => _editShift.IsChecked == true ? Profile.ShiftButtons : Profile.Buttons;

    private void Select(string profileKey, string? normalized)
    {
        _selectedId = profileKey;
        _map.SelectedButton = normalized ?? MapProfileKeyToNormalized(profileKey);
        LoadEditor();
    }

    private void ClearSelection()
    {
        _selectedId = string.Empty;
        _selectedLabel.Text = "Click a button on the controller";
        var was = _loading;
        _loading = true;
        _output.SelectedItem = null;
        _key.Text = string.Empty;
        _loading = was;
    }

    private void LoadEditor()
    {
        if (string.IsNullOrEmpty(_selectedId))
            return;
        var b = Layer.TryGetValue(_selectedId, out var x) ? x : new RemapBinding();
        _loading = true;
        _selectedLabel.Text = ButtonName(_selectedId) + (_editShift.IsChecked == true ? "  (shift layer)" : string.Empty);
        _output.SelectedItem = ((IEnumerable<OutputItem>)_output.ItemsSource!).First(o => o.Value == b.Output);
        _key.Text = b.Output == RemapOutput.Key ? b.Key : string.Empty;
        SyncKeyPicker(b);
        _buttonPicker.ItemsSource = ControllerRemapDefaults.AllButtons.Select(k => new ButtonItem(k, ButtonName(k))).ToList();
        _buttonPicker.SelectedItem = ((IEnumerable<ButtonItem>)_buttonPicker.ItemsSource).FirstOrDefault(i => i.Key == _selectedId);
        _turbo.IsChecked = b.Turbo;
        _turboRate.Value = b.TurboPerSecond;
        _toggle.IsChecked = b.Toggle;
        _loading = false;
    }

    private void ApplyEditor()
    {
        if (string.IsNullOrEmpty(_selectedId) || _output.SelectedItem is not OutputItem o)
            return;
        var layer = Layer;
        if (!layer.TryGetValue(_selectedId, out var b))
            layer[_selectedId] = b = new RemapBinding();
        b.Output = o.Value;
        b.Turbo = _turbo.IsChecked == true;
        b.TurboPerSecond = (int)(_turboRate.Value ?? 10);
        b.Toggle = _toggle.IsChecked == true;
        if (b.Output != RemapOutput.Key)
            b.Key = string.Empty;
        if (b.IsDefault && !b.Turbo && !b.Toggle)
            layer.Remove(_selectedId);
        RefreshChips();
        RefreshDiagram();
        Touch();
    }

    private void SyncKeyPicker(RemapBinding b)
    {
        var parts = b.Output == RemapOutput.Key ? b.Key.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : Array.Empty<string>();
        _modCtrl.IsChecked = parts.Contains("Ctrl", StringComparer.OrdinalIgnoreCase) && parts.Length > 1;
        _modShift.IsChecked = parts.Contains("Shift", StringComparer.OrdinalIgnoreCase) && parts.Length > 1;
        _modAlt.IsChecked = parts.Contains("Alt", StringComparer.OrdinalIgnoreCase) && parts.Length > 1;
        _modWin.IsChecked = parts.Contains("Win", StringComparer.OrdinalIgnoreCase) && parts.Length > 1;
        _keyPick.SelectedItem = parts.Length > 0 ? KeyChoices.FirstOrDefault(k => string.Equals(k, parts[^1], StringComparison.OrdinalIgnoreCase)) : null;
    }

    /// <summary>List + check boxes build the same "Ctrl+Shift+T" string the key-press capture does.</summary>
    private void ApplyKeyPicker()
    {
        if (string.IsNullOrEmpty(_selectedId) || _keyPick.SelectedItem is not string key)
            return;
        var parts = new List<string>();
        if (_modCtrl.IsChecked == true) parts.Add("Ctrl");
        if (_modShift.IsChecked == true) parts.Add("Shift");
        if (_modAlt.IsChecked == true) parts.Add("Alt");
        if (_modWin.IsChecked == true) parts.Add("Win");
        parts.RemoveAll(m => string.Equals(m, key, StringComparison.OrdinalIgnoreCase));
        parts.Add(key);
        var layer = Layer;
        if (!layer.TryGetValue(_selectedId, out var b))
            layer[_selectedId] = b = new RemapBinding();
        b.Output = RemapOutput.Key;
        b.Key = string.Join("+", parts);
        _loading = true;
        _key.Text = b.Key;
        _output.SelectedItem = ((IEnumerable<OutputItem>)_output.ItemsSource!).First(o => o.Value == RemapOutput.Key);
        _loading = false;
        RefreshChips();
        RefreshDiagram();
        Touch();
    }

    private void OnKeyCapture(object? sender, KeyEventArgs e)
    {
        if (!_capturing || string.IsNullOrEmpty(_selectedId))
            return;
        e.Handled = true;
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            TopLevel.GetTopLevel(this)?.FocusManager?.ClearFocus();
            return;
        }

        var name = KeyNames.FromAvalonia(e.Key, e.KeyModifiers);
        if (name is null)
            return;
        var layer = Layer;
        if (!layer.TryGetValue(_selectedId, out var b))
            layer[_selectedId] = b = new RemapBinding();
        b.Output = RemapOutput.Key;
        b.Key = name;
        _key.Text = name;
        _loading = true;
        _output.SelectedItem = ((IEnumerable<OutputItem>)_output.ItemsSource!).First(o => o.Value == RemapOutput.Key);
        _loading = false;
        RefreshChips();
        RefreshDiagram();
        Touch();
        TopLevel.GetTopLevel(this)?.FocusManager?.ClearFocus();
    }

    private void RefreshDiagram()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, b) in Layer)
            if (!b.IsDefault)
                foreach (var n in MapProfileKeyToNormalizedAll(key))
                    map[n] = b.Describe();
        _map.Bindings = map;
    }

    private void RefreshChips()
    {
        RefreshPreview();
        _chips.Children.Clear();
        foreach (var (key, b) in Layer.OrderBy(k => Array.IndexOf(ControllerRemapDefaults.AllButtons, k.Key)))
        {
            if (b.IsDefault && !b.Turbo && !b.Toggle)
                continue;
            var chip = new Button { Content = $"{ButtonName(key)} → {b.Describe()}", FontSize = 11.5, Padding = new Thickness(10, 4), Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(12), MinHeight = 28 };
            var captured = key;
            chip.Click += (_, _) => Select(captured, null);
            _chips.Children.Add(chip);
        }

        if (_chips.Children.Count == 0)
            _chips.Children.Add(new TextBlock { Text = "Nothing mapped: every button keeps its normal behaviour.", Opacity = 0.65, FontSize = 12 });
    }

    private void RefreshPrograms()
    {
        _programs.Children.Clear();
        foreach (var name in Profile.Programs.ToList())
        {
            var remove = new Button { Content = "Remove", MinHeight = 30, Padding = new Thickness(10, 0) };
            var captured = name;
            remove.Click += (_, _) => { Profile.Programs.Remove(captured); Touch(); RefreshPrograms(); };
            _programs.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }, Place(remove, 1) } });
        }

        if (_programs.Children.Count == 0)
            _programs.Children.Add(new TextBlock { Text = "No programs: this profile is only used when it is the default or you switch to it.", Opacity = 0.65, FontSize = 12 });
    }

    private static Control Place(Control c, int column) { Grid.SetColumn(c, column); return c; }

    // ── profile commands ─────────────────────────────────────────────────────

    private void AddProfile(bool blank)
    {
        var p = blank ? new ControllerRemapProfile { Name = "New profile" } : Profile.Clone();
        if (!blank)
        {
            p.Id = Guid.NewGuid();
            p.Name = Profile.Name + " (copy)";
            p.IsBuiltIn = false;
            p.Programs.Clear();
        }

        _s.Profiles.Add(p);
        RefreshProfileList();
        _profiles.SelectedItem = ((IEnumerable<ProfileItem>)_profiles.ItemsSource!).First(i => i.Id == p.Id);
        Touch();
    }

    private void DeleteProfile()
    {
        if (_s.Profiles.Count <= 1)
            return;
        var p = Profile;
        _s.Profiles.Remove(p);
        if (_s.DefaultProfileId == p.Id)
            _s.DefaultProfileId = _s.Profiles[0].Id;
        _selectedId = string.Empty;
        RefreshProfileList();
        RefreshProfile();
        Touch();
    }

    private async Task ExportAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
            return;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export controller profile",
            SuggestedFileName = Profile.Name + ".radialcontroller.json",
            FileTypeChoices = new[] { new FilePickerFileType("Controller profile") { Patterns = new[] { "*.json" } } }
        });
        if (file is null)
            return;
        await using var stream = await file.OpenWriteAsync();
        await System.Text.Json.JsonSerializer.SerializeAsync(stream, Profile, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
    }

    private async Task ImportAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
            return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import controller profile",
            AllowMultiple = false,
            FileTypeFilter = new[] { new FilePickerFileType("Controller profile") { Patterns = new[] { "*.json" } } }
        });
        if (files.Count == 0)
            return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            var p = await System.Text.Json.JsonSerializer.DeserializeAsync<ControllerRemapProfile>(stream);
            if (p is null)
                return;
            p.Id = Guid.NewGuid();
            p.IsBuiltIn = false;
            _s.Profiles.Add(p);
            _s.EnsureDefaults();
            RefreshProfileList();
            _profiles.SelectedItem = ((IEnumerable<ProfileItem>)_profiles.ItemsSource!).First(i => i.Id == p.Id);
            Touch();
        }
        catch { }
    }

    // ── live view ────────────────────────────────────────────────────────────

    private void StartLive()
    {
        _liveTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        _liveTimer.Tick -= LiveTick;
        _liveTimer.Tick += LiveTick;
        _liveTimer.Start();
        DetectController();
    }

    // The live view listens to the controller itself, so it works with the mapper switched off too.
    private volatile RadialLauncher.Core.Models.GamepadSnapshot? _liveSnapshot;
    private DateTime _liveSnapshotAt = DateTime.MinValue;
    private void OnLiveSnapshot(RadialLauncher.Core.Models.GamepadSnapshot s) { _liveSnapshot = s; _liveSnapshotAt = DateTime.UtcNow; }

    private void LiveTick(object? sender, EventArgs e)
    {
        _gameStatus.Text = _service is null || !_s.Enabled
            ? "Turn the mapper on (top of this page) to switch profiles by game."
            : $"In front: {(string.IsNullOrWhiteSpace(_service.ForegroundName) ? "unknown" : _service.ForegroundName)}   →   profile in use: {_service.ActiveProfile.Name}";

        var s = (DateTime.UtcNow - _liveSnapshotAt).TotalMilliseconds < 1500 ? _liveSnapshot : _service?.LastSnapshot;
        if (s is null)
        {
            _live.Text = _gamepad is null
                ? "No controller service."
                : $"Waiting for a controller… Press a button or move a stick.\nController backend: {_gamepad.ActiveBackendName}"
                  + (_gamepad.ActiveBackendName.Contains("js0", StringComparison.OrdinalIgnoreCase) ? " (basic mode: install SDL2 in Settings → Input & Controls for the full live view)" : string.Empty)
                  + (_gamepad.IsEnabled ? string.Empty : "\nThe controller listener is off: turn on Enable gamepad.");
            return;
        }

        _barLX.Value = s.LX; _barLY.Value = s.LY; _barRX.Value = s.RX; _barRY.Value = s.RY; _barLT.Value = s.LT; _barRT.Value = s.RT;
        _live.Text = $"Buttons: {(s.Buttons.Count == 0 ? "–" : string.Join(", ", s.Buttons.OrderBy(b => b)))}\n" +
                     $"Left  ({s.LX:+0.00;-0.00;0.00}, {s.LY:+0.00;-0.00;0.00})   Right ({s.RX:+0.00;-0.00;0.00}, {s.RY:+0.00;-0.00;0.00})\n" +
                     $"LT {s.LT:0.00}   RT {s.RT:0.00}   · active profile: {_service?.ActiveProfile.Name}";
    }

    // ── names ────────────────────────────────────────────────────────────────

    private bool Ps => (_map.SelectedController ?? string.Empty).StartsWith("dual", StringComparison.OrdinalIgnoreCase) || (_map.SelectedController ?? string.Empty).StartsWith("ps", StringComparison.OrdinalIgnoreCase);

    private string ButtonName(string id) => id switch
    {
        "FaceBottom" => Ps ? "Cross" : "A",
        "FaceRight" => Ps ? "Circle" : "B",
        "FaceLeft" => Ps ? "Square" : "X",
        "FaceTop" => Ps ? "Triangle" : "Y",
        "LB" => Ps ? "L1" : "LB",
        "RB" => Ps ? "R1" : "RB",
        "LT" => Ps ? "L2" : "LT",
        "RT" => Ps ? "R2" : "RT",
        "Back" => Ps ? "Share / Create" : "View / Back",
        "Start" => Ps ? "Options" : "Menu / Start",
        "Guide" => Ps ? "PS button" : "Guide",
        "DpadUp" => "D-pad up", "DpadDown" => "D-pad down", "DpadLeft" => "D-pad left", "DpadRight" => "D-pad right",
        "L3" => "Left stick click", "R3" => "Right stick click", "Touchpad" => "Touchpad click",
        "LStickUp" => "Left stick up", "LStickDown" => "Left stick down", "LStickLeft" => "Left stick left", "LStickRight" => "Left stick right",
        "RStickUp" => "Right stick up", "RStickDown" => "Right stick down", "RStickLeft" => "Right stick left", "RStickRight" => "Right stick right",
        _ => id
    };

    private static string MapNormalizedToProfileKey(string n) => n switch
    {
        "South" => "FaceBottom", "East" => "FaceRight", "West" => "FaceLeft", "North" => "FaceTop",
        "LeftBumper" => "LB", "RightBumper" => "RB", "LeftTrigger" => "LT", "RightTrigger" => "RT",
        "Select" or "Share" => "Back", "Start" => "Start", "Guide" => "Guide",
        "DPadUp" => "DpadUp", "DPadDown" => "DpadDown", "DPadLeft" => "DpadLeft", "DPadRight" => "DpadRight",
        "LeftStick" or "LeftPad" => "L3", "RightStick" or "RightPad" => "R3",
        _ => n
    };

    private static string MapProfileKeyToNormalized(string k) => MapProfileKeyToNormalizedAll(k).First();

    internal static IEnumerable<string> MapProfileKeyToNormalizedAll(string k) => k switch
    {
        "FaceBottom" => ["South"], "FaceRight" => ["East"], "FaceLeft" => ["West"], "FaceTop" => ["North"],
        "LB" => ["LeftBumper"], "RB" => ["RightBumper"], "LT" => ["LeftTrigger"], "RT" => ["RightTrigger"],
        "Back" => ["Select", "Share"], "Start" => ["Start"], "Guide" => ["Guide"],
        "DpadUp" => ["DPadUp"], "DpadDown" => ["DPadDown"], "DpadLeft" => ["DPadLeft"], "DpadRight" => ["DPadRight"],
        "L3" => ["LeftStick", "LeftPad"], "R3" => ["RightStick", "RightPad"],
        _ => [k]
    };
}

/// <summary>Avalonia key → the names the synthetic input service understands ("Ctrl+Shift+T", "F5", "Space" ...).</summary>
public static class KeyNames
{
    public static string? FromAvalonia(Key key, KeyModifiers mods)
    {
        string? main = key switch
        {
            >= Key.A and <= Key.Z => key.ToString(),
            >= Key.D0 and <= Key.D9 => ((int)key - (int)Key.D0).ToString(),
            >= Key.F1 and <= Key.F12 => key.ToString(),
            Key.Space => "Space", Key.Enter => "Enter", Key.Tab => "Tab", Key.Escape => "Escape", Key.Back => "Backspace",
            Key.Delete => "Delete", Key.Insert => "Insert", Key.Home => "Home", Key.End => "End", Key.PageUp => "PageUp", Key.PageDown => "PageDown",
            Key.Left => "Left", Key.Right => "Right", Key.Up => "Up", Key.Down => "Down",
            Key.OemComma => ",", Key.OemPeriod => ".", Key.OemMinus => "-", Key.OemPlus => "=", Key.OemQuestion => "/",
            Key.OemSemicolon => ";", Key.OemQuotes => "'", Key.OemOpenBrackets => "[", Key.OemCloseBrackets => "]", Key.OemPipe => "\\", Key.OemTilde => "`",
            Key.LeftShift or Key.RightShift => "Shift",
            Key.LeftCtrl or Key.RightCtrl => "Ctrl",
            Key.LeftAlt or Key.RightAlt => "Alt",
            Key.LWin or Key.RWin => "Win",
            _ => null
        };
        if (main is null)
            return null;

        var parts = new List<string>();
        if (mods.HasFlag(KeyModifiers.Control) && main != "Ctrl") parts.Add("Ctrl");
        if (mods.HasFlag(KeyModifiers.Shift) && main != "Shift") parts.Add("Shift");
        if (mods.HasFlag(KeyModifiers.Alt) && main != "Alt") parts.Add("Alt");
        if (mods.HasFlag(KeyModifiers.Meta) && main != "Win") parts.Add("Win");
        parts.Add(main);
        return string.Join("+", parts);
    }
}
