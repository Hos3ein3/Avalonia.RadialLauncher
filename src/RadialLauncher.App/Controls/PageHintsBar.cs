using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Services;

namespace RadialLauncher.App.Controls;

/// <summary>
/// The "what do the buttons do" line of a page. It shows the keys of the keyboard while the keyboard / mouse is in use, and the pictures of
/// the connected controller's buttons (PlayStation shapes, Xbox letters, ...) as soon as a controller button is pressed.
/// </summary>
public sealed class PageHintsBar : StackPanel
{
    public sealed record Hint(string Action, string Key, string PadButton);

    private IReadOnlyList<Hint> _hints = Array.Empty<Hint>();
    private TopLevel? _top;
    public IBrush Ink { get; set; } = Brushes.White;

    public PageHintsBar()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 28;
        HorizontalAlignment = HorizontalAlignment.Center;
        IsHitTestVisible = false;
        AttachedToVisualTree += (_, _) =>
        {
            InputDeviceTracker.DeviceChanged += OnDeviceChanged;
            _top = TopLevel.GetTopLevel(this);
            _top?.AddHandler(InputElement.KeyDownEvent, OnKeyboard, RoutingStrategies.Tunnel);
            _top?.AddHandler(InputElement.PointerPressedEvent, OnKeyboard, RoutingStrategies.Tunnel);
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

    private static void OnKeyboard(object? sender, RoutedEventArgs e) => InputDeviceTracker.NotifyKeyboardOrMouse();

    private void OnDeviceChanged(InputDeviceKind _) => Dispatcher.UIThread.Post(Rebuild);

    public bool ShowsController => InputDeviceTracker.CurrentDevice != InputDeviceKind.KeyboardMouse;

    public void Set(params Hint[] hints)
    {
        _hints = hints;
        Rebuild();
    }

    public void Rebuild()
    {
        Children.Clear();
        var controller = ShowsController;
        foreach (var h in _hints)
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            if (controller)
            {
                item.Children.Add(new ControllerButtonGlyph(h.PadButton, InputDeviceTracker.CurrentFamily));
            }
            else
            {
                item.Children.Add(new Border
                {
                    MinWidth = 30, Height = 26, Padding = new Thickness(8, 0), CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), BorderBrush = new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = h.Key, FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }
                });
            }

            item.Children.Add(new TextBlock { Text = h.Action, FontSize = 14, Foreground = Ink, Opacity = 0.85, VerticalAlignment = VerticalAlignment.Center });
            Children.Add(item);
        }
    }
}
