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
/// The popup that opens when a notification is selected in the Switch 2 Guide: a dimmed screen with one card holding the
/// notification's icon, title, full message and time, and two buttons - Dismiss (removes it from the list) and Close. The controller drives it
/// (left / right between the buttons, A selects, B closes); it takes the controller through <see cref="DialogOverlay"/> while it is open.
/// </summary>
public sealed class Switch2NotificationDialog : Window
{
    // the theme (light / dark) must be chosen before the fields below are built: they read its colours
    private readonly bool _themed = Switch2Tokens.Prepare();

    private readonly NotificationEntry _entry;
    private readonly bool _motion;
    private readonly Switch2FocusGrid _grid = new();
    private readonly Switch2Focusable _dismiss;
    private readonly Switch2Focusable _close;

    public NotificationEntry Entry => _entry;
    /// <summary>True once Dismiss was chosen (the notification is out of the list).</summary>
    public bool Dismissed { get; private set; }
    public int FocusedIndex => _grid.Col;
    public string TitleText { get; }
    public string MessageText { get; }
    public string TimeText { get; }

    public Switch2NotificationDialog(AppSettings settings, NotificationEntry entry)
    {
        Switch2Tokens.Apply(settings);
        _entry = entry;
        _motion = !settings.ReduceAnimation;
        TitleText = entry.Title;
        MessageText = entry.Message;
        TimeText = entry.TimeLocal.Date == DateTime.Today ? "Today, " + entry.TimeLocal.ToString("HH:mm") : entry.TimeLocal.ToString("d MMM yyyy, HH:mm");

        Title = "RadialLauncher — Notification";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = new SolidColorBrush(Color.FromArgb(140, 0, 0, 0));
        Topmost = true;
        ShowInTaskbar = false;
        Focusable = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = new FontFamily(Switch2Tokens.FontFamilyName);
        WindowFocusHelper.PositionFullScreen(this, settings);
        WindowFocusHelper.ApplyFullScreenPage(this);

        var (glyph, tint) = Switch2Toasts.Look(entry.Kind);
        var icon = new Border
        {
            Width = 88,
            Height = 88,
            CornerRadius = new CornerRadius(44),
            Background = new SolidColorBrush(tint),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new PathIcon { Data = BuiltInIcons.GetGeometry(glyph), Width = 46, Height = 46, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        var title = Switch2Ui.Text(entry.Title, 40, FontWeight.SemiBold);
        title.TextWrapping = TextWrapping.Wrap;
        var time = Switch2Ui.Text(TimeText, 22, color: Switch2Tokens.TextSecondary);
        var message = Switch2Ui.Text(entry.Message, 28);
        message.TextWrapping = TextWrapping.Wrap;
        message.TextTrimming = TextTrimming.None;
        message.Margin = new Thickness(0, 14, 0, 0);

        var dismissPill = Switch2Ui.Smooth(Switch2Ui.Pill("Dismiss", primary: true, width: 300), _motion);
        var closePill = Switch2Ui.Smooth(Switch2Ui.Pill("Close", primary: false, width: 300), _motion);
        AutomationProperties.SetName(dismissPill, "Dismiss");
        AutomationProperties.SetName(closePill, "Close");
        _dismiss = new Switch2Focusable { Visual = dismissPill, Activate = Dismiss, FocusScale = 1.05 };
        _close = new Switch2Focusable { Visual = closePill, Activate = Close, FocusScale = 1.05 };
        dismissPill.PointerPressed += (_, e) => { if (e.GetCurrentPoint(dismissPill).Properties.IsLeftButtonPressed) { _grid.FocusTo(_dismiss); Dismiss(); } };
        closePill.PointerPressed += (_, e) => { if (e.GetCurrentPoint(closePill).Properties.IsLeftButtonPressed) { _grid.FocusTo(_close); Close(); } };
        _grid.AddRow(new[] { _dismiss, _close });

        var texts = new StackPanel { Spacing = 4, Children = { title, time, message } };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 30 };
        Grid.SetColumn(texts, 1);
        head.Children.Add(icon);
        head.Children.Add(texts);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 36, 0, 0), Children = { dismissPill, closePill } };
        var card = new Border
        {
            Width = 1000,
            Padding = new Thickness(56, 48),
            CornerRadius = new CornerRadius(24),
            Background = new SolidColorBrush(Switch2Tokens.Light ? Colors.White : Color.Parse("#2A2A32")),
            BorderBrush = new SolidColorBrush(Switch2Tokens.Ink(40)),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            BoxShadow = new BoxShadows(new BoxShadow { Blur = 40, OffsetY = 12, Color = Color.FromArgb(150, 0, 0, 0) }),
            Child = new StackPanel { Children = { head, buttons } }
        };
        var design = new Grid { Width = Switch2Ui.DesignWidth, Height = Switch2Ui.DesignHeight, Children = { card } };
        Content = new Viewbox { Stretch = Stretch.Uniform, Child = design };

        _grid.FocusChanged += _ => Look();
        _grid.Start(0, 0);
        Look();
        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        DialogOverlay.Register(this, always: true, HandleButton);
        Opened += (_, _) => Activate();
    }

    private void Look()
    {
        foreach (var item in new[] { _dismiss, _close })
        {
            var focused = ReferenceEquals(item, _grid.Current);
            item.Visual.BorderBrush = new SolidColorBrush(Switch2Tokens.Cyan);
            item.Visual.BorderThickness = new Thickness(focused ? 5 : (item == _dismiss ? 0 : 2));
            if (item.Visual is Border b && item == _close)
                b.BorderBrush = new SolidColorBrush(focused ? Switch2Tokens.Cyan : Switch2Tokens.Ink(150));
        }
    }

    private void Dismiss()
    {
        Dismissed = true;
        NotificationHistory.Remove(_entry.Id);
        Close();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var handled = true;
        switch (e.Key)
        {
            case Key.Left: _grid.Move(-1, 0); break;
            case Key.Right: _grid.Move(1, 0); break;
            case Key.Up or Key.Down: break;
            case Key.Enter or Key.Space: _grid.Activate(); break;
            case Key.Delete: Dismiss(); break;
            case Key.Escape or Key.Back: Close(); break;
            default: handled = false; break;
        }

        e.Handled = handled;
    }

    private bool HandleButton(string key)
    {
        switch (key)
        {
            case "DpadLeft": _grid.Move(-1, 0); return true;
            case "DpadRight": _grid.Move(1, 0); return true;
            case "DpadUp" or "DpadDown": return true;
            case "FaceBottom": _grid.Activate(); return true;
            case "FaceLeft": Dismiss(); return true;
            case "FaceRight" or "Back" or "Start": Close(); return true;
        }

        return false;
    }
}
