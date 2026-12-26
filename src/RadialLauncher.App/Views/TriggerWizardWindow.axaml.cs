using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace RadialLauncher.App.Views;

public partial class TriggerWizardWindow : Window
{
    private string _detectedAhkKey = "AppsKey";
    private string _detectedLinuxKey = "KEY_COMPOSE";
    private string _detectedKarabinerKey = "application";
    private bool _isMouseButton;
    private bool _isCapturing;

    private static readonly string[] ToolOptions =
    [
        "Windows — AutoHotkey v2 / AutoHotInterception",
        "Bazzite / Linux — Input Remapper + KDE",
        "macOS — Karabiner-Elements"
    ];

    public TriggerWizardWindow()
    {
        InitializeComponent();
        RadialLauncher.App.Services.DialogOverlay.Register(this, always: true);
        TargetToolCombo.ItemsSource = ToolOptions;
        TargetToolCombo.SelectedIndex = OperatingSystem.IsWindows() ? 0 : (OperatingSystem.IsMacOS() ? 2 : 1);
        RefreshGeneratedConfig();
    }

    private void OnCaptureBoxPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        CaptureBox.Focus();
        var props = e.GetCurrentPoint(CaptureBox).Properties;

        if (!_isCapturing)
        {
            _isCapturing = true;
            CapturePromptText.Text = "Listening... press your remote / keyboard / mouse button now!";
            e.Handled = true;
            return;
        }

        _isCapturing = false;
        if (props.IsRightButtonPressed)
        {
            SetDetected("RButton", "BTN_RIGHT", "button2", isMouse: true, "Mouse Right-Click");
        }
        else if (props.IsXButton1Pressed)
        {
            SetDetected("XButton1", "BTN_SIDE", "button4", isMouse: true, "Mouse Back (XButton1)");
        }
        else if (props.IsXButton2Pressed)
        {
            SetDetected("XButton2", "BTN_EXTRA", "button5", isMouse: true, "Mouse Forward (XButton2)");
        }
        else
        {
            CapturePromptText.Text = "Click here and press any key or mouse button...";
        }
        e.Handled = true;
    }

    private void OnCaptureBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_isCapturing)
            return;

        _isCapturing = false;
        var (ahk, linux, karabiner, label) = MapKey(e.Key);
        SetDetected(ahk, linux, karabiner, isMouse: false, label);
        e.Handled = true;
    }

    private void SetDetected(string ahk, string linux, string karabiner, bool isMouse, string label)
    {
        _detectedAhkKey = ahk;
        _detectedLinuxKey = linux;
        _detectedKarabinerKey = karabiner;
        _isMouseButton = isMouse;

        CapturePromptText.Text = "Click here to capture another button";
        DetectedDeviceText.Text = $"Detected: {label} ({(isMouse ? "Mouse" : "Keyboard / Remote HID")})";
        WarningBanner.IsVisible = isMouse && ahk == "RButton";
        WarningBanner.Text = "Warning: Right-Click (RButton) was detected. Remapping RButton globally disables right-click on your trackpad/mouse unless you use AutoHotInterception (Windows) or a per-device Input Remapper profile (Linux).";
        RefreshGeneratedConfig();
    }

    private void OnTargetToolChanged(object? sender, SelectionChangedEventArgs e)
    {
        RefreshGeneratedConfig();
    }

    private void RefreshGeneratedConfig()
    {
        var exePath = Environment.ProcessPath ?? (OperatingSystem.IsWindows()
            ? @"C:\Path\To\RadialLauncher.exe"
            : "/full/path/to/RadialLauncher");

        switch (TargetToolCombo.SelectedIndex)
        {
            case 0: // Windows
                ToolInstructionsText.Text = _isMouseButton
                    ? "For mouse buttons (especially RButton), use AutoHotInterception so only your specific remote/mouse is remapped without breaking your trackpad. Otherwise save as radial.ahk in shell:startup."
                    : "Save as radial.ahk and place it in shell:startup (Win+R -> shell:startup) with AutoHotkey v2 installed.";
                GeneratedConfigBox.Text = _isMouseButton
                    ? $"; AutoHotkey v2 + AutoHotInterception (per-device)\n#Requires AutoHotkey v2.0\n; Install AutoHotInterception and replace VID/PID with your device IDs\n#include AutoHotInterception.ahk\nAHI := AutoHotInterception()\ndeviceId := AHI.GetMouseId(0x0000, 0x0000)\nAHI.SubscribeMouseButton(deviceId, 2, true, (state) => state ? Run('\"{exePath}\" --show') : 0)"
                    : $"#Requires AutoHotkey v2.0\n{_detectedAhkKey}::Run('\"{exePath}\" --show')";
                break;

            case 1: // Linux / Bazzite
                ToolInstructionsText.Text = "In Input Remapper: select your device, record the button, map it to Ctrl+Alt+F9, click Apply & enable Autoload. Then bind Ctrl+Alt+F9 in KDE System Settings -> Keyboard -> Shortcuts.";
                GeneratedConfigBox.Text =
                    $"# Input Remapper preset mapping:\n" +
                    $"#   Device Input : {_detectedLinuxKey}\n" +
                    $"#   Output Key   : KEY_LEFTCTRL + KEY_LEFTALT + KEY_F9\n\n" +
                    $"# KDE Plasma Shortcut Command:\n" +
                    $"\"{exePath}\" --show";
                break;

            case 2: // macOS Karabiner
                ToolInstructionsText.Text = "Add this rule to ~/.config/karabiner/karabiner.json under complex_modifications.rules (or save as a JSON rule in ~/.config/karabiner/assets/complex_modifications/).";
                var fromBlock = _isMouseButton
                    ? $"\"pointing_button\": \"{_detectedKarabinerKey}\""
                    : $"\"key_code\": \"{_detectedKarabinerKey}\"";
                GeneratedConfigBox.Text = $$"""
{
  "description": "Open RadialLauncher with {{_detectedKarabinerKey}}",
  "manipulators": [
    {
      "type": "basic",
      "from": { {{fromBlock}} },
      "to": [
        { "shell_command": "\"{{exePath}}\" --show" }
      ]
    }
  ]
}
""";
                break;
        }
    }

    private async void OnCopyClicked(object? sender, RoutedEventArgs e)
    {
        if (Clipboard is not null && !string.IsNullOrEmpty(GeneratedConfigBox.Text))
        {
            await Clipboard.SetTextAsync(GeneratedConfigBox.Text);
            CopyButton.Content = "Copied!";
            await Task.Delay(1500);
            CopyButton.Content = "Copy Config";
        }
    }

    private async void OnSaveClicked(object? sender, RoutedEventArgs e)
    {
        var ext = TargetToolCombo.SelectedIndex == 0 ? "ahk" : (TargetToolCombo.SelectedIndex == 2 ? "json" : "txt");
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Trigger Config",
            SuggestedFileName = $"radiallauncher_trigger.{ext}",
            DefaultExtension = ext
        });
        if (file is null)
            return;

        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(GeneratedConfigBox.Text ?? string.Empty);
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e) => Close();

    private static (string Ahk, string Linux, string Karabiner, string Label) MapKey(Key key) => key switch
    {
        Key.Apps => ("AppsKey", "KEY_COMPOSE", "application", "Menu / AppsKey"),
        Key.Home => ("Home", "KEY_HOME", "home", "Home"),
        Key.BrowserHome => ("Browser_Home", "KEY_HOMEPAGE", "apple_vendor_keyboard_key_home", "Browser Home"),
        Key.F1 => ("F1", "KEY_F1", "f1", "F1"),
        Key.F2 => ("F2", "KEY_F2", "f2", "F2"),
        Key.F3 => ("F3", "KEY_F3", "f3", "F3"),
        Key.F4 => ("F4", "KEY_F4", "f4", "F4"),
        Key.F5 => ("F5", "KEY_F5", "f5", "F5"),
        Key.F6 => ("F6", "KEY_F6", "f6", "F6"),
        Key.F7 => ("F7", "KEY_F7", "f7", "F7"),
        Key.F8 => ("F8", "KEY_F8", "f8", "F8"),
        Key.F9 => ("F9", "KEY_F9", "f9", "F9"),
        Key.F10 => ("F10", "KEY_F10", "f10", "F10"),
        Key.F11 => ("F11", "KEY_F11", "f11", "F11"),
        Key.F12 => ("F12", "KEY_F12", "f12", "F12"),
        Key.MediaPlayPause => ("Media_Play_Pause", "KEY_PLAYPAUSE", "play_or_pause", "Media Play/Pause"),
        _ => (key.ToString(), $"KEY_{key.ToString().ToUpperInvariant()}", key.ToString().ToLowerInvariant(), key.ToString())
    };
}
