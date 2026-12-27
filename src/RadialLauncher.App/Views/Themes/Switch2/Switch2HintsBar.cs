using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;

namespace RadialLauncher.App.Views.Switch2;

/// <summary>
/// The hint line at the bottom of a Switch 2 page: the Switch 2 button pictures while a controller is in use, the keys of the keyboard otherwise;
/// it changes by itself when the user switches device.
/// </summary>
public sealed class Switch2HintsBar : StackPanel
{
    /// <summary>What a button does: the action, the key on the keyboard, and the logical controller button.</summary>
    public sealed record Hint(string Action, string Key, string PadButton);

    private IReadOnlyList<Hint> _hints = Array.Empty<Hint>();
    private TopLevel? _top;
    /// <summary>The colour of the hint text; the theme's ink (dark on the light theme, white on the dark one) unless a page says otherwise.</summary>
    public IBrush? Ink { get; set; }

    public Switch2HintsBar()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 44;
        HorizontalAlignment = HorizontalAlignment.Right;
        IsHitTestVisible = false;
        AttachedToVisualTree += (_, _) =>
        {
            InputDeviceTracker.DeviceChanged += OnDeviceChanged;
            _top = TopLevel.GetTopLevel(this);
            _top?.AddHandler(InputElement.KeyDownEvent, OnKeyboard, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            _top?.AddHandler(InputElement.PointerPressedEvent, OnKeyboard, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            Rebuild();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            InputDeviceTracker.DeviceChanged -= OnDeviceChanged;
            _top?.RemoveHandler(InputElement.KeyDownEvent, OnKeyboard);
            _top?.RemoveHandler(InputElement.PointerPressedEvent, OnKeyboard);
            _top = null;
        };
    }

    private static void OnKeyboard(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => InputDeviceTracker.NotifyKeyboardOrMouse();

    private void OnDeviceChanged(InputDeviceKind _) => Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);

    public void Set(params Hint[] hints)
    {
        _hints = hints;
        Rebuild();
    }

    public void Rebuild()
    {
        Children.Clear();
        var ink = Ink ?? new SolidColorBrush(Switch2Tokens.TextPrimary);
        var controller = (InputDeviceTracker.CurrentDevice != InputDeviceKind.KeyboardMouse);
        foreach (var h in _hints)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            if (controller)
                item.Children.Add(Switch2Controller.Button(h.PadButton, 38));
            else
                item.Children.Add(new Border
                {
                    MinWidth = 36,
                    Height = 30,
                    Padding = new Thickness(10, 0),
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(Switch2Tokens.Ink(40)),
                    BorderBrush = new SolidColorBrush(Switch2Tokens.Ink(130)),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = h.Key, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = ink, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }
                });
            item.Children.Add(new TextBlock { Text = h.Action, FontSize = 24, Foreground = ink, Opacity = 1, VerticalAlignment = VerticalAlignment.Center });
            Children.Add(item);
        }
    }
}
