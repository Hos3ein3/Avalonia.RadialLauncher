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
        var device = InputDeviceTracker.CurrentDevice;

        if (device == InputDeviceKind.KeyboardMouse)
        {
            AddHint(s.NavConfirmKey, "Select");
            AddHint(s.NavBackKey, "Back");
            AddHint(s.NavCloseKey, "Close");
            AddHint(s.NavTabKey, "Switch");
            return;
        }

        bool isPs = device == InputDeviceKind.PlayStation;
        var profileKey = string.IsNullOrWhiteSpace(s.ActiveControllerProfileKey) ? "Xbox" : s.ActiveControllerProfileKey;
        var map = s.ControllerProfiles.TryGetValue(profileKey, out var custom) && custom is not null
            ? custom
            : ControllerProfileDefaults.CreateDefaultMappings();

        string KeyFor(ControllerAction action, string fallback)
        {
            var match = map.FirstOrDefault(kv => kv.Value == action).Key;
            return FormatControllerButton(match ?? fallback, isPs);
        }

        AddHint(KeyFor(ControllerAction.Confirm, "FaceBottom"), "Select");
        AddHint(KeyFor(ControllerAction.Back, "FaceRight"), "Back");
        AddHint(KeyFor(ControllerAction.CloseMenu, "Start"), "Close");
        AddHint($"{KeyFor(ControllerAction.PreviousPage, "LB")}/{KeyFor(ControllerAction.NextPage, "RB")}", "Page");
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
            Child = new TextBlock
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

    private void RefreshBattery()
    {
        var svc = InputDeviceTracker.BatteryService;
        if (svc is null)
        {
            BatteryPill.IsVisible = false;
            return;
        }

        var snap = svc.GetStatus();
        var parts = new List<string>();

        if (snap.LaptopBatteryPercent is { } lapPct)
            parts.Add($"💻 {lapPct}%{(snap.LaptopIsCharging ? " ⚡" : "")}");

        foreach (var ctrl in snap.Controllers)
        {
            var pctStr = ctrl.BatteryPercent is { } p ? $" {p}%" : "";
            var chgStr = ctrl.IsCharging ? " ⚡" : "";
            parts.Add($"🎮 {ctrl.Name}{pctStr}{chgStr}");
        }

        if (parts.Count == 0)
        {
            BatteryPill.IsVisible = false;
            return;
        }

        BatteryText.Text = string.Join("  •  ", parts);
        BatteryPill.IsVisible = true;
    }

    private static string FormatControllerButton(string key, bool isPs) => key switch
    {
        "FaceBottom" => isPs ? "✕" : "A",
        "FaceRight" => isPs ? "○" : "B",
        "FaceLeft" => isPs ? "□" : "X",
        "FaceTop" => isPs ? "△" : "Y",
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
