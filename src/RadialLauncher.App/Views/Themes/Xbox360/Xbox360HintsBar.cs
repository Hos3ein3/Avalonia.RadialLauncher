using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;

namespace RadialLauncher.App.Views.Xbox360;

/// <summary>
/// The hint line at the bottom of a Xbox 360 page: the Xbox 360 button pictures while a controller is in use, the keys of the keyboard otherwise;
/// it changes by itself when the user switches device.
/// </summary>
public sealed class Xbox360HintsBar : StackPanel
{
    /// <summary>What a button does: the action, the key on the keyboard, and the logical controller button.</summary>
    public sealed record Hint(string Action, string Key, string PadButton);

    private IReadOnlyList<Hint> _hints = Array.Empty<Hint>();
    private TopLevel? _top;
    public IBrush Ink { get; set; } = Brushes.White;

    public Xbox360HintsBar()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 34;
        HorizontalAlignment = HorizontalAlignment.Center;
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
        var controller = (InputDeviceTracker.CurrentDevice != InputDeviceKind.KeyboardMouse);
        foreach (var h in _hints)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            if (controller)
                item.Children.Add(Xbox360Controller.Button(h.PadButton, 34));
            else
                item.Children.Add(new Border
                {
                    MinWidth = 36,
                    Height = 30,
                    Padding = new Thickness(10, 0),
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = h.Key, FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }
                });
            item.Children.Add(new TextBlock { Text = h.Action, FontSize = 20, Foreground = Ink, Opacity = 0.9, VerticalAlignment = VerticalAlignment.Center });
            Children.Add(item);
        }
    }
}
