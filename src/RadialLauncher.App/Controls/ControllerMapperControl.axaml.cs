using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using RadialLauncher.App.Resources;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

public partial class ControllerMapperControl : UserControl
{
    private Dictionary<string, ControllerAction> _mappings = ControllerProfileDefaults.CreateDefaultMappings();
    private string _controllerKey = "Xbox";
    private string _selectedButtonId = string.Empty;
    private bool _suppressComboEvent;
    private bool _suppressStickEvent;

    /// <summary>Analog stick directions that can be mapped like buttons (the app turns stick movement into these presses).</summary>
    public static readonly IReadOnlyList<(string Key, string Label)> StickInputs =
    [
        ("LStickUp", "Left stick up"), ("LStickDown", "Left stick down"), ("LStickLeft", "Left stick left"), ("LStickRight", "Left stick right"),
        ("RStickUp", "Right stick up"), ("RStickDown", "Right stick down"), ("RStickLeft", "Right stick left"), ("RStickRight", "Right stick right")
    ];

    public event Action<string, Dictionary<string, ControllerAction>>? ProfileSaveRequested;
    public event Action<string, Dictionary<string, ControllerAction>>? MappingsChanged;

    public ControllerMapperControl()
    {
        InitializeComponent();
        ActionComboBox.ItemsSource = Enum.GetValues<ControllerAction>();
        StickInputComboBox.ItemsSource = StickInputs.Select(s => s.Label).ToList();
        ControllerMap.ButtonClicked += OnMapButtonClicked;
        RenderControllerDiagram();
    }

    public void LoadController(string controllerKey, Dictionary<string, ControllerAction>? mappings)
    {
        _controllerKey = string.IsNullOrWhiteSpace(controllerKey) ? "Xbox" : controllerKey;
        _mappings = mappings is not null
            ? new Dictionary<string, ControllerAction>(mappings, StringComparer.OrdinalIgnoreCase)
            : ControllerProfileDefaults.CreateDefaultMappings();

        RenderControllerDiagram();
        ClearSelection();
        RebuildSummaryChips();
    }

    private bool IsPlayStationLayout => _controllerKey is "PS5" or "PS4" or "PS3";
    private bool IsSteamLayout => _controllerKey is "SteamController1" or "SteamController2";

    private string MapKeyToControllerMapId() => _controllerKey switch
    {
        "Xbox" or "XboxSeries" => "xbox_series",
        "XboxOne" => "xbox_one",
        "Xbox360" => "xbox_360",
        "PS5" => "dualsense",
        "PS4" or "PS3" => "dualshock4",
        "SteamDeck" or "SteamController2" => "steam_deck",
        "SteamController1" => "steam_controller",
        "SwitchPro" => "switch_pro",
        "SwitchJoycons" => "switch_joycons",
        "ArcadeStick" => "arcade_stick",
        _ => "simple_gamepad"
    };

    private static string MapNormalizedToProfileKey(string mapButtonName) => mapButtonName switch
    {
        "South" => "FaceBottom",
        "East" => "FaceRight",
        "West" => "FaceLeft",
        "North" => "FaceTop",
        "LeftBumper" => "LB",
        "RightBumper" => "RB",
        "LeftTrigger" => "LT",
        "RightTrigger" => "RT",
        "Select" or "Share" => "Back",
        "Start" => "Start",
        "Guide" => "Guide",
        "DPadUp" => "DpadUp",
        "DPadDown" => "DpadDown",
        "DPadLeft" => "DpadLeft",
        "DPadRight" => "DpadRight",
        "LeftStick" or "LeftPad" => "L3",
        "RightStick" or "RightPad" => "R3",
        "LeftGrip" => "LG",
        "RightGrip" => "RG",
        _ => mapButtonName
    };

    private static IEnumerable<string> MapProfileKeyToNormalized(string profileKey) => profileKey switch
    {
        "FaceBottom" => ["South"],
        "FaceRight" => ["East"],
        "FaceLeft" => ["West"],
        "FaceTop" => ["North"],
        "LB" => ["LeftBumper"],
        "RB" => ["RightBumper"],
        "LT" => ["LeftTrigger"],
        "RT" => ["RightTrigger"],
        "Back" => ["Select", "Share"],
        "Start" => ["Start"],
        "Guide" => ["Guide"],
        "DpadUp" => ["DPadUp"],
        "DpadDown" => ["DPadDown"],
        "DpadLeft" => ["DPadLeft"],
        "DpadRight" => ["DPadRight"],
        "L3" => ["LeftStick", "LeftPad"],
        "R3" => ["RightStick", "RightPad"],
        "LG" => ["LeftGrip"],
        "RG" => ["RightGrip"],
        _ => [profileKey]
    };

    private string GetControllerDisplayTitle() => _controllerKey switch
    {
        "Xbox" or "XboxSeries" => "Xbox Series X|S Controller",
        "XboxOne" => "Xbox One Controller",
        "Xbox360" => "Xbox 360 Controller",
        "PS5" => "PlayStation 5 DualSense Controller",
        "PS4" => "PlayStation 4 DualShock 4 Controller",
        "PS3" => "PlayStation 3 DualShock 3 Controller",
        "SteamDeck" or "SteamController2" => "Steam Deck",
        "SteamController1" => "Steam Controller",
        "SwitchPro" => "Nintendo Switch Pro Controller",
        "SwitchJoycons" => "Nintendo Switch Joy-Cons",
        "ArcadeStick" => "Arcade Stick",
        _ => "Simple Gamepad"
    };

    private string GetButtonDisplayName(string id) => id switch
    {
        "FaceBottom" => IsPlayStationLayout ? "Cross" : "A Button",
        "FaceRight" => IsPlayStationLayout ? "Circle" : "B Button",
        "FaceLeft" => IsPlayStationLayout ? "Square" : "X Button",
        "FaceTop" => IsPlayStationLayout ? "Triangle" : "Y Button",
        "LB" => IsPlayStationLayout ? "L1 Bumper" : "LB Bumper",
        "RB" => IsPlayStationLayout ? "R1 Bumper" : "RB Bumper",
        "LT" => IsPlayStationLayout ? "L2 Trigger" : "LT Trigger",
        "RT" => IsPlayStationLayout ? "R2 Trigger" : "RT Trigger",
        "Back" => IsPlayStationLayout ? (_controllerKey == "PS5" ? "Create" : "Share / Select") : "View / Back",
        "Start" => IsPlayStationLayout ? "Options / Start" : "Menu / Start",
        "Guide" => IsPlayStationLayout ? "PS Button" : (IsSteamLayout ? "Steam Button" : "Xbox / Guide"),
        "DpadUp" => "D-Pad Up",
        "DpadDown" => "D-Pad Down",
        "DpadLeft" => "D-Pad Left",
        "DpadRight" => "D-Pad Right",
        "L3" => IsSteamLayout ? "Left Trackpad (L3)" : "Left Stick (L3)",
        "R3" => IsSteamLayout ? "Right Trackpad (R3)" : "Right Stick (R3)",
        "LStickUp" => "Left stick up",
        "LStickDown" => "Left stick down",
        "LStickLeft" => "Left stick left",
        "LStickRight" => "Left stick right",
        "RStickUp" => "Right stick up",
        "RStickDown" => "Right stick down",
        "RStickLeft" => "Right stick left",
        "RStickRight" => "Right stick right",
        "LG" => "Left Grip (LG)",
        "RG" => "Right Grip (RG)",
        "Touchpad" => "Touchpad",
        _ => id
    };

    private void RenderControllerDiagram()
    {
        ControllerTitleText.Text = GetControllerDisplayTitle();
        ControllerMap.SelectedController = MapKeyToControllerMapId();
        RefreshButtonVisualStates();
    }

    private void OnMapButtonClicked(string controllerId, string normalizedButtonName)
    {
        var profileKey = MapNormalizedToProfileKey(normalizedButtonName);
        SelectButton(profileKey, normalizedButtonName);
    }

    private void OnStickInputSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressStickEvent || StickInputComboBox.SelectedItem is not string label)
            return;

        var key = StickInputs.FirstOrDefault(s => s.Label == label).Key;
        if (!string.IsNullOrEmpty(key))
            SelectButton(key);
    }

    private void ClearSelection()
    {
        _selectedButtonId = string.Empty;
        SelectedButtonLabel.Text = AppStrings.ClickButtonPrompt;
        _suppressStickEvent = true;
        StickInputComboBox.SelectedItem = null;
        _suppressStickEvent = false;
        ControllerMap.SelectedButton = null;
        _suppressComboEvent = true;
        ActionComboBox.SelectedItem = null;
        _suppressComboEvent = false;
        RefreshButtonVisualStates();
    }

    private void SelectButton(string id, string? normalizedOverride = null)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            ClearSelection();
            return;
        }

        _selectedButtonId = id;
        SelectedButtonLabel.Text = GetButtonDisplayName(id);

        // Keep the stick drop-down in step with what is selected (blank when a diagram button is selected).
        _suppressStickEvent = true;
        StickInputComboBox.SelectedItem = StickInputs.Any(s => s.Key == id) ? StickInputs.First(s => s.Key == id).Label : null;
        _suppressStickEvent = false;
        ControllerMap.SelectedButton = normalizedOverride ?? MapProfileKeyToNormalized(id).FirstOrDefault();

        _mappings.TryGetValue(id, out var action);
        _suppressComboEvent = true;
        ActionComboBox.SelectedItem = action;
        _suppressComboEvent = false;

        RefreshButtonVisualStates();
    }

    private void RefreshButtonVisualStates()
    {
        var bindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (profileKey, action) in _mappings)
        {
            if (action == ControllerAction.None)
                continue;
            foreach (var normalized in MapProfileKeyToNormalized(profileKey))
                bindings[normalized] = action.ToString();
        }
        ControllerMap.Bindings = bindings;
    }

    private void RebuildSummaryChips()
    {
        SummaryChipsPanel.Children.Clear();
        foreach (var (id, action) in _mappings)
        {
            if (action == ControllerAction.None)
                continue;

            var chip = new Button
            {
                Content = $"{GetButtonDisplayName(id)} → {action}",
                FontSize = 11,
                Padding = new Thickness(10, 4),
                Margin = new Thickness(0, 0, 6, 6),
                CornerRadius = new CornerRadius(12),
                MinHeight = 28
            };
            var capturedId = id;
            chip.Click += (_, _) => SelectButton(capturedId);
            SummaryChipsPanel.Children.Add(chip);
        }
    }

    private void OnActionSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_suppressComboEvent || string.IsNullOrWhiteSpace(_selectedButtonId) || ActionComboBox.SelectedItem is not ControllerAction action)
            return;

        _mappings[_selectedButtonId] = action;
        RefreshButtonVisualStates();
        RebuildSummaryChips();
        MappingsChanged?.Invoke(_controllerKey, new Dictionary<string, ControllerAction>(_mappings, StringComparer.OrdinalIgnoreCase));
    }

    private void OnResetClicked(object? sender, RoutedEventArgs e)
    {
        _mappings = ControllerProfileDefaults.CreateDefaultMappings();
        SelectButton(_selectedButtonId);
        RebuildSummaryChips();
        MappingsChanged?.Invoke(_controllerKey, new Dictionary<string, ControllerAction>(_mappings, StringComparer.OrdinalIgnoreCase));
    }

    private void OnSaveClicked(object? sender, RoutedEventArgs e)
    {
        ProfileSaveRequested?.Invoke(_controllerKey, new Dictionary<string, ControllerAction>(_mappings, StringComparer.OrdinalIgnoreCase));
    }
}
