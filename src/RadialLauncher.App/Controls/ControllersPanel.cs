using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>
/// Settings → My controllers: every controller you connected, with your own name and colour for each (for example "PS5 white" and "PS5 black"),
/// its battery, a button that lights it up so you can tell which one it is, and whether the menus show it.
/// </summary>
public sealed class ControllersPanel : UserControl
{
    private List<ControllerIdentity> _store = new();
    private IGamepadInputService? _pads;
    private readonly StackPanel _list = new() { Spacing = 10 };
    public CheckBox ShowInMenus { get; } = new() { Content = "Show the name and battery of my controllers in the menus", MinHeight = 40 };
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool _loading;
    public event Action? Changed;
    public event Action<bool>? ShowInMenusChanged;

    public ControllersPanel()
    {
        var card = new Border { Padding = new Thickness(16) };
        card.Classes.Add("card");
        card.Child = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = "My controllers", FontSize = 17, FontWeight = FontWeight.SemiBold },
                new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                    Text = "Two controllers of the same model (a white and a black PS5 pad, two Xbox pads …) are listed apart. Give each a name and a colour; " +
                           "\"Identify\" lights the pad's light bar in its colour and makes it buzz. The menus show the name, colour and battery of every connected controller you leave switched on."
                },
                ShowInMenus,
                _list
            }
        };
        Content = new ScrollViewer { Content = new StackPanel { Margin = new Thickness(0, 10, 14, 48), Children = { card } }, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        ShowInMenus.IsCheckedChanged += (_, _) => { if (!_loading) ShowInMenusChanged?.Invoke(ShowInMenus.IsChecked == true); };
        AttachedToVisualTree += (_, _) => { Rebuild(); _refresh.Start(); };
        DetachedFromVisualTree += (_, _) => _refresh.Stop();
        _refresh.Tick += (_, _) => RefreshStatusOnly();
    }

    public void Load(List<ControllerIdentity> store, bool showInMenus, IGamepadInputService? pads)
    {
        _store = store;
        _pads = pads;
        _loading = true;
        ShowInMenus.IsChecked = showInMenus;
        _loading = false;
        Rebuild();
    }

    private IReadOnlyList<ControllerBatteryInfo> Connected() => _pads?.GetConnectedControllers() ?? Array.Empty<ControllerBatteryInfo>();

    private readonly Dictionary<string, TextBlock> _statusText = new();

    private void RefreshStatusOnly()
    {
        var status = ControllerRoster.Status(_store, Connected());
        foreach (var s in status)
            if (_statusText.TryGetValue(s.Id, out var tb))
                tb.Text = StatusLine(s);
    }

    private static string StatusLine(ControllerStatus s) =>
        !s.Connected ? "Not connected"
        : s.BatteryPercent is { } p ? $"Connected · battery {p}%{(s.IsCharging ? " · charging" : string.Empty)}" : (s.IsCharging ? "Connected · charging / wired" : "Connected");

    public void Rebuild()
    {
        // new controllers get a name and colour as soon as they are seen
        var connected = Connected();
        var merged = ControllerRoster.Merge(_store, connected);
        foreach (var m in merged.Where(m => _store.All(k => k.Id != m.Id)))
            _store.Add(m);

        _list.Children.Clear();
        _statusText.Clear();
        var status = ControllerRoster.Status(_store, connected);
        if (status.Count == 0)
        {
            _list.Children.Add(new TextBlock { Text = "No controller seen yet. Connect one and it appears here.", Opacity = 0.7 });
            return;
        }

        foreach (var s in status)
            _list.Children.Add(Row(s));
    }

    private Control Row(ControllerStatus s)
    {
        var entry = _store.First(k => k.Id == s.Id);
        var dot = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), VerticalAlignment = VerticalAlignment.Center, BorderBrush = new SolidColorBrush(Color.FromRgb(120, 130, 145)), BorderThickness = new Thickness(1) };
        void PaintDot() => dot.Background = new SolidColorBrush(Color.TryParse(entry.ColorHex, out var c) ? c : Colors.White);
        PaintDot();

        var name = new TextBox { Text = entry.Name, Watermark = ControllerRoster.ShortName(entry.DeviceName), MinWidth = 220, MinHeight = 40 };
        name.TextChanged += (_, _) => { entry.Name = name.Text ?? string.Empty; Changed?.Invoke(); };

        var swatches = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var hex in ControllerRoster.Palette)
        {
            var color = Color.Parse(hex);
            var b = new Button { Width = 30, Height = 30, MinWidth = 30, MinHeight = 30, CornerRadius = new CornerRadius(15), Padding = new Thickness(0), Background = new SolidColorBrush(color), Margin = new Thickness(0, 0, 6, 6) };
            ToolTip.SetTip(b, hex);
            b.Click += (_, _) => { entry.ColorHex = hex; PaintDot(); Changed?.Invoke(); };
            swatches.Children.Add(b);
        }

        var hexBox = new TextBox { Text = entry.ColorHex, Width = 110, MinHeight = 34, Watermark = "#RRGGBB" };
        hexBox.TextChanged += (_, _) =>
        {
            if (Color.TryParse(hexBox.Text, out _)) { entry.ColorHex = hexBox.Text!.Trim(); PaintDot(); Changed?.Invoke(); }
        };
        swatches.Children.Add(hexBox);

        var show = new CheckBox { Content = "Show in menus", IsChecked = entry.ShowInMenus, MinHeight = 36 };
        show.IsCheckedChanged += (_, _) => { entry.ShowInMenus = show.IsChecked == true; Changed?.Invoke(); };

        var status = new TextBlock { Text = StatusLine(s), FontSize = 12, Opacity = 0.75 };
        _statusText[s.Id] = status;

        var identify = new Button { Content = "Identify", MinHeight = 38, IsEnabled = s.Connected };
        identify.Click += (_, _) =>
        {
            var c = Color.TryParse(entry.ColorHex, out var col) ? col : Colors.White;
            if (_pads?.IdentifyController(entry.Id, c.R, c.G, c.B) != true)
                status.Text = "This controller cannot be lit up or buzzed here (SDL2 is needed).";
        };

        var forget = new Button { Content = "Forget", MinHeight = 38, IsVisible = !s.Connected };
        forget.Click += (_, _) => { _store.Remove(entry); Changed?.Invoke(); Rebuild(); };

        var card = new Border { Padding = new Thickness(12), CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(18, 128, 128, 128)) };
        card.Child = new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { dot, new TextBlock { Text = entry.DeviceName, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }, status } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new TextBlock { Text = "Name", VerticalAlignment = VerticalAlignment.Center, Width = 50 }, name, show, identify, forget } },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new TextBlock { Text = "Colour", VerticalAlignment = VerticalAlignment.Top, Width = 50, Margin = new Thickness(0, 6, 0, 0) }, swatches } }
            }
        };
        return card;
    }
}
