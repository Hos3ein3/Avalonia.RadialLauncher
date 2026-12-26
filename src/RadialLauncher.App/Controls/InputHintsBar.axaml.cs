using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

public partial class InputHintsBar : UserControl
{
    private DispatcherTimer? _batteryTimer;
    private TopLevel? _hookedTopLevel;

    public InputHintsBar()
    {
        InitializeComponent();

        AttachedToVisualTree += (_, _) =>
        {
            InputDeviceTracker.DeviceChanged += OnDeviceChanged;
            _hookedTopLevel = TopLevel.GetTopLevel(this);
            if (_hookedTopLevel is not null)
            {
                _hookedTopLevel.AddHandler(InputElement.KeyDownEvent, OnAnyKeyboardOrMouseInput, RoutingStrategies.Tunnel);
                _hookedTopLevel.AddHandler(InputElement.PointerPressedEvent, OnAnyKeyboardOrMouseInput, RoutingStrategies.Tunnel);
            }
            RefreshHints();
            RefreshBattery();
            _batteryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _batteryTimer.Tick += (_, _) => RefreshBattery();
            _batteryTimer.Start();
        };

        DetachedFromVisualTree += (_, _) =>
        {
            InputDeviceTracker.DeviceChanged -= OnDeviceChanged;
            if (_hookedTopLevel is not null)
            {
                _hookedTopLevel.RemoveHandler(InputElement.KeyDownEvent, OnAnyKeyboardOrMouseInput);
                _hookedTopLevel.RemoveHandler(InputElement.PointerPressedEvent, OnAnyKeyboardOrMouseInput);
                _hookedTopLevel = null;
            }
            _batteryTimer?.Stop();
            _batteryTimer = null;
        };
    }

    private static void OnAnyKeyboardOrMouseInput(object? sender, RoutedEventArgs e)
    {
        InputDeviceTracker.NotifyKeyboardOrMouse();
    }

    private void OnDeviceChanged(InputDeviceKind _)
    {
        Dispatcher.UIThread.Post(RefreshHints);
    }

    public void RefreshHints()
    {
        HintsPanel.Children.Clear();
        var s = InputDeviceTracker.LatestSettings ?? new AppSettings();
        ApplyScales(s);
        if (s.InputHintsScalePercent <= 0)
            return; // 0 = hints hidden
        var device = InputDeviceTracker.CurrentDevice;

        if (device == InputDeviceKind.KeyboardMouse)
        {
            AddHint(s.NavConfirmKey, "Select");
            AddHint(s.NavBackKey, "Back");
            AddHint(s.NavCloseKey, "Close");
            AddHint(s.NavTabKey, "Switch");
            if (ShowOptionsHint)
                AddHint("F2", "Options");
            if (ShowReadMoreHint)
                AddHint("F3", "Read more");
            if (ShowRefreshHint)
                AddHint("F5", "Refresh");
            return;
        }

        bool isPs = device == InputDeviceKind.PlayStation;
        var profileKey = string.IsNullOrWhiteSpace(s.ActiveControllerProfileKey) ? "Xbox" : s.ActiveControllerProfileKey;
        var map = s.ControllerProfiles.TryGetValue(profileKey, out var custom) && custom is not null
            ? custom
            : ControllerProfileDefaults.CreateDefaultMappings();

        string KeyFor(ControllerAction action, string fallback) =>
            map.FirstOrDefault(kv => kv.Value == action).Key ?? fallback;

        void AddPad(string action, params string[] buttonKeys) => AddGamepadHint(buttonKeys, action, isPs);

        AddPad("Select", KeyFor(ControllerAction.Confirm, "FaceBottom"));
        AddPad("Back", KeyFor(ControllerAction.Back, "FaceRight"));
        AddPad("Close", KeyFor(ControllerAction.CloseMenu, "Start"));
        AddPad("Page", KeyFor(ControllerAction.PreviousPage, "LB"), KeyFor(ControllerAction.NextPage, "RB"));
        if (ShowOptionsHint)
            AddPad("Options", "Start");        // the small menu: Open file location, Change name, Cover art
        if (ShowReadMoreHint)
            AddPad("Read more", "FaceLeft");   // games only
        if (ShowRefreshHint)
            AddPad("Refresh", "FaceTop");      // the Store only
    }

    private bool _showRefreshHint;

    /// <summary>Shown only inside the Store: reloads prices, lists, covers and game information (Y / F5).</summary>
    public bool ShowRefreshHint
    {
        get => _showRefreshHint;
        set { if (_showRefreshHint != value) { _showRefreshHint = value; if (IsLoaded) RefreshHints(); } }
    }

    private bool _showReadMoreHint;

    /// <summary>Shown only while a game is selected: opens its "Read more" page (X / F3).</summary>
    public bool ShowReadMoreHint
    {
        get => _showReadMoreHint;
        set { if (_showReadMoreHint != value) { _showReadMoreHint = value; if (IsLoaded) RefreshHints(); } }
    }

    private bool _showOptionsHint;

    /// <summary>Menus that open the small options menu on Start (F2) show that button in the hints.</summary>
    public bool ShowOptionsHint
    {
        get => _showOptionsHint;
        set { if (_showOptionsHint != value) { _showOptionsHint = value; if (IsLoaded) RefreshHints(); } }
    }

    /// <summary>Shows the real button picture of the controller in use (from the prompt asset pack); falls back to a text badge.</summary>
    private void AddGamepadHint(IReadOnlyList<string> buttonKeys, string actionLabel, bool isPs)
    {
        var visuals = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (var key in buttonKeys)
        {
            var picture = ControllerPromptIcons.Get(InputDeviceTracker.CurrentFamily, InputDeviceTracker.CurrentPsModel, key);
            if (picture is not null)
            {
                visuals.Children.Add(new Image { Source = picture, Width = 28, Height = 28, Stretch = Stretch.Uniform });
                continue;
            }

            var text = FormatControllerButton(key, isPs);
            visuals.Children.Add(new Border
            {
                Padding = new Thickness(7, 2),
                CornerRadius = new CornerRadius(6),
                BorderBrush = Brushes.Gray,
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = text.StartsWith("icon:", StringComparison.Ordinal)
                    ? new PathIcon { Data = BuiltInIcons.GetGeometry(text["icon:".Length..]), Width = 12, Height = 12 }
                    : new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeight.SemiBold }
            });
        }

        var label = new TextBlock
        {
            Text = actionLabel,
            FontSize = 11.5,
            Opacity = 0.85,
            VerticalAlignment = VerticalAlignment.Center
        };

        HintsPanel.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            Margin = new Thickness(0, 0, 12, 0),
            Children = { visuals, label }
        });
    }

    private void AddHint(string keyLabel, string actionLabel)
    {
        var keyBadge = new Border
        {
            Padding = new Thickness(7, 2),
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            Child = keyLabel.StartsWith("icon:", StringComparison.Ordinal)
                ? new PathIcon { Data = BuiltInIcons.GetGeometry(keyLabel["icon:".Length..]), Width = 12, Height = 12 }
                : new TextBlock
                {
                    Text = keyLabel,
                    FontSize = 11,
                    FontWeight = FontWeight.SemiBold
                }
        };

        var label = new TextBlock
        {
            Text = actionLabel,
            FontSize = 11.5,
            Opacity = 0.85,
            VerticalAlignment = VerticalAlignment.Center
        };

        var item = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            Margin = new Thickness(0, 0, 12, 0),
            Children = { keyBadge, label }
        };

        HintsPanel.Children.Add(item);
    }

    /// <summary>Hints and battery scale independently; 0 hides one. The battery is always drawn larger than the hints.</summary>
    private void ApplyScales(AppSettings s)
    {
        var hints = Math.Clamp(s.InputHintsScalePercent, 0, 300);
        var battery = Math.Clamp(s.BatteryScalePercent, 0, 300);

        HintsHost.IsVisible = hints > 0;
        if (hints > 0)
        {
            var f = hints / 100.0;
            HintsHost.LayoutTransform = new ScaleTransform(f, f);
        }
        var chip = Math.Clamp(s.StatusLineScalePercent <= 0 ? 100 : s.StatusLineScalePercent, 50, 300) / 100.0;
        ProfileChipHost.LayoutTransform = new ScaleTransform(chip, chip);

        RefreshProfileChip(s, hints > 0);

        BatteryHost.IsVisible = battery > 0;
        if (battery > 0)
        {
            var f = battery / 100.0;
            BatteryHost.LayoutTransform = new ScaleTransform(f, f);
        }
    }

    /// <summary>
    /// One small line used by every menu style: "Anna · Night · DualSense Wireless Controller · Mapper: Desktop · Game: Elden Ring".
    /// The controller shown is the one that is really connected.
    /// </summary>
    private void RefreshProfileChip(AppSettings s, bool visible)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(InputDeviceTracker.ActiveMenuProfileName))
            parts.Add($"Menu: {InputDeviceTracker.ActiveMenuProfileName}");

        if (!string.IsNullOrWhiteSpace(InputDeviceTracker.ActiveContextProfileName))
            parts.Add($"Context: {InputDeviceTracker.ActiveContextProfileName}");

        // the battery pill already lists every connected controller by name: repeating it here would be redundant
        var batteryShowsPads = InputDeviceTracker.BatteryService is not null && s.BatteryScalePercent > 0;
        var pads = batteryShowsPads ? Array.Empty<ControllerStatus>() : InputDeviceTracker.ControllerStatuses;
        if (batteryShowsPads)
        {
            // controllers are shown in the battery pill
        }
        else if (pads.Count > 0)
        {
            // handled below: one coloured dot, name and status per controller
        }
        else if (!string.IsNullOrWhiteSpace(InputDeviceTracker.ConnectedControllerName))
            parts.Add($"Controller: {InputDeviceTracker.ConnectedControllerName}");
        else if (s.EnableGamepad)
        {
            var key = string.IsNullOrWhiteSpace(s.ActiveControllerProfileKey) ? "Xbox" : s.ActiveControllerProfileKey;
            var label = ControllerProfileDefaults.CustomControllerOptions.FirstOrDefault(o => string.Equals(o.Key, key, StringComparison.OrdinalIgnoreCase)).DisplayName ?? key;
            parts.Add($"Controller profile: {label}");
        }

        if (!string.IsNullOrWhiteSpace(InputDeviceTracker.ActiveMapperProfileName))
            parts.Add($"Mapper: {InputDeviceTracker.ActiveMapperProfileName}");

        if (!string.IsNullOrWhiteSpace(InputDeviceTracker.ActiveGameProfileName))
            parts.Add($"Game: {InputDeviceTracker.ActiveGameProfileName}");

        ProfileChipText.Inlines?.Clear();
        ProfileChipText.Text = null;
        var inlines = ProfileChipText.Inlines ??= new Avalonia.Controls.Documents.InlineCollection();
        void Sep() { if (inlines.Count > 0) inlines.Add(new Avalonia.Controls.Documents.Run("  ·  ")); }
        foreach (var p in parts)
        {
            Sep();
            inlines.Add(new Avalonia.Controls.Documents.Run(p));
        }

        foreach (var pad in pads)
        {
            Sep();
            var dot = Color.TryParse(pad.ColorHex, out var c) ? c : Colors.White;
            inlines.Add(new Avalonia.Controls.Documents.Run("● ") { Foreground = new SolidColorBrush(dot) });
            inlines.Add(new Avalonia.Controls.Documents.Run(pad.Text));
        }

        ProfileChip.IsVisible = inlines.Count > 0;      // independent of the hints size: it is information, not a hint
    }

    private void RefreshBattery()
    {
        var s = InputDeviceTracker.LatestSettings ?? new AppSettings();
        ApplyScales(s);

        var svc = InputDeviceTracker.BatteryService;
        if (svc is null || s.BatteryScalePercent <= 0)
        {
            BatteryPill.IsVisible = false;
            return;
        }

        var snap = svc.GetStatus();
        BatteryPanel.Children.Clear();

        if (snap.LaptopBatteryPercent is { } lapPct)
            BatteryPanel.Children.Add(BuildBatteryChip("ui:laptop", "Laptop", lapPct, snap.LaptopIsCharging));

        foreach (var ctrl in snap.Controllers)
            BatteryPanel.Children.Add(BuildBatteryChip("ui:gamepad", ctrl.Name, ctrl.BatteryPercent, ctrl.IsCharging));

        BatteryPill.IsVisible = BatteryPanel.Children.Count > 0;
    }

    private static readonly IBrush BatteryGood = new SolidColorBrush(Color.Parse("#2FBF71"));
    private static readonly IBrush BatteryMid = new SolidColorBrush(Color.Parse("#F5A524"));
    private static readonly IBrush BatteryLow = new SolidColorBrush(Color.Parse("#E5484D"));

    /// <summary>Icon, a drawn battery gauge coloured by charge level, the percentage and the device name.</summary>
    private Control BuildBatteryChip(string kindIconKey, string name, int? percent, bool charging)
    {
        var level = percent is { } p ? Math.Clamp(p, 0, 100) : 0;
        IBrush fill = percent is null ? Brushes.Gray : level <= 15 ? BatteryLow : level <= 40 ? BatteryMid : BatteryGood;

        const double bodyWidth = 38, bodyHeight = 18, border = 2, pad = 2;
        var inner = bodyWidth - (2 * border) - (2 * pad);

        var gaugeFill = new Border
        {
            Width = percent is null ? inner : Math.Max(3, inner * level / 100.0),
            CornerRadius = new CornerRadius(2),
            Background = fill,
            HorizontalAlignment = HorizontalAlignment.Left,
            Opacity = percent is null ? 0.35 : 1
        };

        var body = new Border
        {
            Width = bodyWidth,
            Height = bodyHeight,
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(border),
            Padding = new Thickness(pad),
            Child = gaugeFill
        };
        body.Bind(Border.BorderBrushProperty, this.GetResourceObservable("ThemeTextBrush"));

        var nub = new Border
        {
            Width = 3.5,
            Height = 8,
            CornerRadius = new CornerRadius(1.5),
            VerticalAlignment = VerticalAlignment.Center
        };
        nub.Bind(Border.BackgroundProperty, this.GetResourceObservable("ThemeTextBrush"));

        var gauge = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 1.5,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { body, nub }
        };

        var percentText = new TextBlock
        {
            Text = percent is { } pct ? $"{pct}%" : "–",
            FontSize = 17,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        percentText.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("ThemeTextBrush"));

        var nameText = new TextBlock { Text = name, FontSize = 11, Opacity = 0.7, MaxWidth = 150, TextTrimming = TextTrimming.CharacterEllipsis };
        nameText.Bind(TextBlock.ForegroundProperty, this.GetResourceObservable("ThemeMutedTextBrush"));

        var textColumn = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
        var topLine = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { percentText } };
        if (charging)
            topLine.Children.Add(new PathIcon { Data = BuiltInIcons.GetGeometry("ui:bolt"), Width = 14, Height = 14, Foreground = BatteryMid, VerticalAlignment = VerticalAlignment.Center });
        textColumn.Children.Add(topLine);
        textColumn.Children.Add(nameText);

        var kindIcon = new PathIcon { Data = BuiltInIcons.GetGeometry(kindIconKey), Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center };
        kindIcon.Bind(PathIcon.ForegroundProperty, this.GetResourceObservable("ThemeTextBrush"));

        var chip = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                kindIcon,
                gauge,
                textColumn
            }
        };
        ToolTip.SetTip(chip, percent is { } v ? $"{name}: {v}%{(charging ? " (charging)" : string.Empty)}" : $"{name}: battery level unknown");
        return chip;
    }

    private static string FormatControllerButton(string key, bool isPs) => key switch
    {
        "FaceBottom" => isPs ? "icon:ui:ps_cross" : "A",
        "FaceRight" => isPs ? "icon:ui:ps_circle" : "B",
        "FaceLeft" => isPs ? "icon:ui:ps_square" : "X",
        "FaceTop" => isPs ? "icon:ui:ps_triangle" : "Y",
        "LB" => isPs ? "L1" : "LB",
        "RB" => isPs ? "R1" : "RB",
        "LT" => isPs ? "L2" : "LT",
        "RT" => isPs ? "R2" : "RT",
        "Back" => isPs ? "Share" : "View",
        "Start" => isPs ? "Options" : "Menu",
        "Guide" => isPs ? "PS" : "Xbox",
        _ => key
    };
}
