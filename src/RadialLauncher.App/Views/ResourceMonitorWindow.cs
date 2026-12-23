using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Monitoring;

namespace RadialLauncher.App.Views;

/// <summary>
/// The built-in "task manager", opened from the menu's "Task manager" entry (like the Power category): the three programs using
/// the most CPU, RAM, GPU and network, each listed once, with End Task. Keyboard and controller navigable:
/// arrows / D-pad move, Enter / confirm presses (End task asks twice), Esc / back closes.
/// </summary>
public sealed class ResourceMonitorWindow : Window
{
    private readonly Func<ProgramUsage, string> _endTask;
    private readonly LayoutTransformControl _scaleHost = new();
    private readonly Border _surface = new();
    private readonly Grid _columns = new();
    private readonly TextBlock _status = new() { FontSize = 12.5, Opacity = 0.9, TextWrapping = TextWrapping.Wrap, MaxWidth = 780 };
    private readonly Button _closeButton;
    private readonly List<Button>[] _cells = { new(), new(), new(), new() };
    private AppSettings _settings = new();
    private ConsoleStyleSettings? _palette;
    private ResourceSnapshot? _last;
    private string? _confirmName;
    private DispatcherTimer? _confirmTimer;
    private int _col;
    private int _row;      // index inside the column; -1 = the Close button
    private bool _highlight;
    private bool _cursorTouched;

    public ResourceMonitorWindow(Func<ProgramUsage, string> endTask)
    {
        _endTask = endTask;

        Title = "RadialLauncher — Task manager";
        SystemDecorations = SystemDecorations.None;
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        ExtendClientAreaTitleBarHeightHint = -1;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        Topmost = true;
        ShowInTaskbar = false;
        Focusable = true;
        WindowStartupLocation = WindowStartupLocation.Manual;

        _closeButton = new Button
        {
            Content = "Close",
            MinWidth = 120,
            MinHeight = 38,
            CornerRadius = new CornerRadius(12),
            HorizontalAlignment = HorizontalAlignment.Right,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Focusable = false,
            IsTabStop = false
        };
        _closeButton.Click += (_, _) => Close();

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var title = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = "Task manager", FontWeight = FontWeight.SemiBold, FontSize = 18 },
                new TextBlock { Text = "The programs using the most of your computer right now", FontSize = 12, Opacity = 0.7 }
            }
        };
        Grid.SetColumn(_closeButton, 1);
        header.Children.Add(title);
        header.Children.Add(_closeButton);

        _surface.CornerRadius = new CornerRadius(18);
        _surface.Padding = new Thickness(18, 14);
        _surface.BorderThickness = new Thickness(1.5);
        _surface.Child = new StackPanel { Spacing = 10, Children = { header, _columns, _status } };

        _scaleHost.Child = _surface;
        Content = _scaleHost;

        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        SizeChanged += (_, _) => CenterOnScreen();
        Paint();
    }

    public void ApplySettings(AppSettings settings, ConsoleStyleSettings? consolePalette)
    {
        _settings = settings;
        _palette = consolePalette;
        var f = Math.Clamp(settings.ResourceMonitorScalePercent / 100.0, 0.6, 2.5);
        _scaleHost.LayoutTransform = new ScaleTransform(f, f);
        Paint();
    }

    public void ShowMonitor()
    {
        Show();
        Activate();
        CenterOnScreen();
    }

    public void Update(ResourceSnapshot snapshot)
    {
        _last = snapshot;
        Rebuild();
    }

    // ── controller / keyboard ────────────────────────────────────────────────

    public void Navigate(MenuNavAction action)
    {
        _highlight = true;
        _cursorTouched = true;
        switch (action)
        {
            case MenuNavAction.Left: MoveColumn(-1); break;
            case MenuNavAction.Right: MoveColumn(1); break;
            case MenuNavAction.Up:
                if (_row == -1)
                {
                    // from Close back to the last column that has anything
                    for (var c = 3; c >= 0; c--)
                        if (_cells[c].Count > 0) { _col = c; _row = _cells[c].Count - 1; break; }
                }
                else if (_row > 0) _row--;
                break;
            case MenuNavAction.Down:
                if (_row >= 0 && _row < _cells[_col].Count - 1) _row++;
                else _row = -1;
                break;
        }

        ApplyHighlight();
    }

    private void MoveColumn(int delta)
    {
        if (_row == -1)
            return;

        var c = _col;
        do
        {
            c += delta;
        } while (c >= 0 && c < 4 && _cells[c].Count == 0);

        if (c < 0 || c > 3)
            return;

        _col = c;
        _row = Math.Min(_row, _cells[c].Count - 1);
    }

    public void ActivateSelected()
    {
        _highlight = true;
        _cursorTouched = true;
        if (_row == -1)
            Close();
        else if (_col < 4 && _row < _cells[_col].Count)
            _cells[_col][_row].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var action = MenuNavigationKeyHelper.ResolveAction(e.Key, e.KeyModifiers, _settings);
        if (action is MenuNavAction.Close or MenuNavAction.Back || e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }

        switch (action)
        {
            case MenuNavAction.Left or MenuNavAction.Right or MenuNavAction.Up or MenuNavAction.Down:
                Navigate(action);
                e.Handled = true;
                break;
            case MenuNavAction.Confirm:
                ActivateSelected();
                e.Handled = true;
                break;
        }
    }

    private void ApplyHighlight()
    {
        var border = Application.Current?.FindResource("ThemeBorderBrush") as IBrush ?? Brushes.Gray;
        for (var c = 0; c < 4; c++)
            for (var r = 0; r < _cells[c].Count; r++)
            {
                var on = _highlight && _row == r && _col == c;
                _cells[c][r].BorderBrush = on ? AccentBrush : border;
                _cells[c][r].BorderThickness = new Thickness(on ? 3 : 1);
            }

        var closeOn = _highlight && _row == -1;
        _closeButton.BorderBrush = closeOn ? AccentBrush : border;
        _closeButton.BorderThickness = new Thickness(closeOn ? 3 : 1);
    }

    // ── drawing ──────────────────────────────────────────────────────────────

    private static Color Pick(string? hex, Color fallback) => hex is not null && Color.TryParse(hex, out var c) ? c : fallback;

    private IBrush Themed(string key, Color fallback) => Application.Current?.FindResource(key) as IBrush ?? new SolidColorBrush(fallback);
    private IBrush TextBrush => _palette is null ? Themed("ThemeTextBrush", Colors.White) : new SolidColorBrush(Pick(_palette.Text, Colors.White));
    private IBrush AccentBrush => _palette is null ? Themed("ThemeAccentBrush", Colors.Orange) : new SolidColorBrush(Pick(_palette.Accent, Colors.Orange));

    private IBrush CardBrush => _palette is not null
        ? new SolidColorBrush(Pick(_palette.Card, Color.Parse("#2F343C")))
        : Themed("ThemeCardBrush", Color.Parse("#2F343C"));

    private void Paint()
    {
        var surfaceColor = _palette is not null
            ? Pick(_palette.BackgroundTop, Color.Parse("#23262B"))
            : (Themed("ThemeSurfaceBrush", Color.Parse("#23262B")) as ISolidColorBrush)?.Color ?? Color.Parse("#23262B");
        _surface.Background = new SolidColorBrush(Color.FromArgb(246, surfaceColor.R, surfaceColor.G, surfaceColor.B));
        _surface.BorderBrush = AccentBrush;
        _surface.CornerRadius = new CornerRadius(_palette?.CornerRadiusPx is { } r ? Math.Clamp(r + 4, 0, 28) : 18);
        Foreground = TextBrush;
        _status.Foreground = TextBrush;
        _closeButton.Background = CardBrush;
        _closeButton.Foreground = TextBrush;
        Rebuild();
    }

    private void Rebuild()
    {
        _columns.Children.Clear();
        _columns.ColumnDefinitions.Clear();
        foreach (var list in _cells)
            list.Clear();
        for (var i = 0; i < 4; i++)
            _columns.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(190)) { MinWidth = 190 });
        _columns.ColumnSpacing = 10;

        var snap = _last;
        AddColumn(0, "CPU", snap?.Cpu, p => $"{p.CpuPercent:0.#}%", null);
        AddColumn(1, "RAM", snap?.Ram, p => FormatBytes(p.RamBytes), null);
        AddColumn(2, "GPU", snap?.Gpu, p => $"{p.GpuPercent:0.#}%", snap?.GpuNote);
        AddColumn(3, OperatingSystem.IsWindows() ? "Network + disk" : "Network", snap?.Network, p => FormatBytes((long)p.NetBytesPerSecond) + "/s", snap?.NetworkNote);

        // Until the user moves, the cursor sits on the first program (or on Close when there is none yet).
        if (!_cursorTouched)
        {
            var first = Enumerable.Range(0, 4).FirstOrDefault(i => _cells[i].Count > 0, -1);
            _col = first >= 0 ? first : 0;
            _row = first >= 0 ? 0 : -1;
        }

        // keep the cursor on something that exists
        if (_row >= 0 && _cells[_col].Count == 0)
        {
            var c = Enumerable.Range(0, 4).FirstOrDefault(i => _cells[i].Count > 0, -1);
            if (c >= 0) { _col = c; _row = 0; } else _row = -1;
        }
        else if (_row >= _cells[_col].Count)
        {
            _row = _cells[_col].Count - 1;
        }

        ApplyHighlight();
    }

    private void AddColumn(int column, string title, IReadOnlyList<ProgramUsage>? items, Func<ProgramUsage, string> value, string? note)
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Bold, Foreground = AccentBrush, FontSize = 13 });

        if (items is null)
        {
            stack.Children.Add(Muted("Measuring…"));
        }
        else if (items.Count == 0)
        {
            stack.Children.Add(Muted(note is null ? "Nothing notable" : "Not available"));
            if (note is not null)
                ToolTip.SetTip(stack, note);
        }
        else
        {
            foreach (var program in items)
                stack.Children.Add(Row(program, value(program), column));
        }

        Grid.SetColumn(stack, column);
        _columns.Children.Add(stack);
    }

    private TextBlock Muted(string text) => new() { Text = text, Opacity = 0.65, FontSize = 12, Foreground = TextBrush };

    private Control Row(ProgramUsage program, string valueText, int column)
    {
        var confirming = string.Equals(_confirmName, program.Name, StringComparison.OrdinalIgnoreCase);
        var count = program.Pids.Count;

        var end = new Button
        {
            Content = confirming ? "Confirm end" : "End task",
            Padding = new Thickness(8, 2),
            MinHeight = 30,
            FontSize = 12,
            CornerRadius = new CornerRadius(8),
            Focusable = false,
            IsTabStop = false,
            Background = confirming ? new SolidColorBrush(Color.Parse("#C0392B")) : new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
            Foreground = confirming ? Brushes.White : TextBrush
        };
        end.Click += (_, _) => OnEndClicked(program);
        _cells[column].Add(end);

        return new Border
        {
            Padding = new Thickness(8, 6),
            CornerRadius = new CornerRadius(10),
            Background = CardBrush,
            Child = new StackPanel
            {
                Spacing = 3,
                Children =
                {
                    new TextBlock
                    {
                        Text = count > 1 ? $"{program.Name} ({count})" : program.Name,
                        FontWeight = FontWeight.SemiBold,
                        FontSize = 13,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Foreground = TextBrush
                    },
                    new TextBlock { Text = valueText, FontSize = 12, Opacity = 0.85, Foreground = TextBrush },
                    end
                }
            }
        };
    }

    private void OnEndClicked(ProgramUsage program)
    {
        // Two steps so a stray tap or button press never closes a game.
        if (!string.Equals(_confirmName, program.Name, StringComparison.OrdinalIgnoreCase))
        {
            _confirmName = program.Name;
            _confirmTimer?.Stop();
            _confirmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _confirmTimer.Tick += (_, _) =>
            {
                _confirmTimer?.Stop();
                _confirmName = null;
                Rebuild();
            };
            _confirmTimer.Start();
            _status.Text = $"Press again to end {program.Name}.";
            Rebuild();
            return;
        }

        _confirmTimer?.Stop();
        _confirmName = null;
        _status.Text = _endTask(program);
        Rebuild();
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1L << 30) return $"{bytes / (double)(1L << 30):0.0} GB";
        if (bytes >= 1L << 20) return $"{bytes / (double)(1L << 20):0} MB";
        if (bytes >= 1L << 10) return $"{bytes / (double)(1L << 10):0} KB";
        return $"{bytes} B";
    }

    private void CenterOnScreen()
    {
        var screen = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (screen is null || !IsVisible)
            return;

        var unit = WindowFocusHelper.UnitsPerDip(screen.Scaling);
        var area = screen.WorkingArea;
        var w = (int)Math.Round(Bounds.Width * unit);
        var h = (int)Math.Round(Bounds.Height * unit);
        if (w <= 0 || h <= 0)
            return;

        Position = new PixelPoint(area.X + Math.Max(0, (area.Width - w) / 2), area.Y + Math.Max(0, (area.Height - h) / 2));
    }

    protected override void OnClosed(EventArgs e)
    {
        _confirmTimer?.Stop();
        base.OnClosed(e);
    }
}
