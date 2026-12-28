using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

public partial class OnScreenKeyboardWindow : Window
{
    private readonly ISyntheticInputService _syntheticInput;
    private readonly List<List<Button>> _keyGrid = new();
    private int _rowIdx;
    private int _colIdx;
    private bool _shift;          // one-shot: applies to the next character only
    private bool _caps;           // caps lock: stays on until switched off
    private bool _symbols;
    private string _layout = "EN";

    /// <summary>True while a virtual keyboard is on screen: menus must not close just because it took the focus.</summary>
    public static bool IsShown { get; private set; }
    private static DateTime _closedUtc = DateTime.MinValue;
    /// <summary>The keyboard is up, or went away a moment ago (the focus is still moving back).</summary>
    public static bool IsShownOrJustClosed => IsShown || (DateTime.UtcNow - _closedUtc).TotalMilliseconds < 800;

    /// <summary>How the keyboard looks in a console / launcher theme: the colours and shapes of that theme's own pages (null = the app's own look).</summary>
    private sealed record KeyLook(IBrush Panel, IBrush PanelBorder, IBrush Key, IBrush KeyText, IBrush Focus, IBrush Muted, double KeyRadius, double PanelRadius, double FocusThickness, FontFamily? Font);

    private KeyLook? _look;

    /// <summary>
    /// Dresses the keyboard in the theme in use (PlayStation, Xbox, Switch ...): the theme's background and key colours, its corner radius, its frame
    /// colour for the chosen key and its font, light or dark as the theme is. The keys, the layouts and the controller handling do not change.
    /// </summary>
    public void ApplyThemeLook(AppSettings settings, MenuStyleMode style)
    {
        if (!ConsoleStyles.IsConsole(style) || settings.HighContrastTheme)
            return;
        var pal = RadialLauncher.App.Views.ProfilePalette.For(settings, style);
        var radius = Math.Clamp(pal.Radius, 0, 20);
        var panel = style == MenuStyleMode.PlayStation3 ? Color.FromArgb(225, pal.Top.R, pal.Top.G, pal.Top.B) : pal.Top;
        var keyColor = Color.FromArgb(pal.Card.A == 255 ? (byte)255 : (byte)120, pal.Card.R, pal.Card.G, pal.Card.B);
        var light = ((0.299 * pal.Top.R) + (0.587 * pal.Top.G) + (0.114 * pal.Top.B)) > 150;
        var font = style switch
        {
            MenuStyleMode.PlayStation4 => RadialLauncher.App.Views.PS4.Ps4Tokens.FontFamilyName,
            MenuStyleMode.PlayStation3 => RadialLauncher.App.Views.Ps3.Ps3Tokens.FontFamilyName,
            MenuStyleMode.XboxOne => RadialLauncher.App.Views.XboxOne.XboxOneTokens.FontFamilyName,
            MenuStyleMode.XboxSeriesX => RadialLauncher.App.Views.XboxX.XboxXTokens.FontFamilyName,
            MenuStyleMode.Xbox360 => RadialLauncher.App.Views.Xbox360.Xbox360Tokens.FontFamilyName,
            MenuStyleMode.NintendoSwitch => RadialLauncher.App.Views.Switch.SwitchTokens.FontFamilyName,
            MenuStyleMode.NintendoSwitch2 => RadialLauncher.App.Views.Switch2.Switch2Tokens.FontFamilyName,
            MenuStyleMode.PlayStation5 => "Inter, Noto Sans, Segoe UI, Helvetica Neue, sans-serif",
            _ => null
        };
        _look = new KeyLook(
            new SolidColorBrush(panel), new SolidColorBrush(Color.FromArgb(120, pal.Text.R, pal.Text.G, pal.Text.B)),
            new SolidColorBrush(light && pal.Card.A != 255 ? Color.FromArgb(40, 0, 0, 0) : keyColor), new SolidColorBrush(pal.Text),
            new SolidColorBrush(pal.Accent), new SolidColorBrush(Color.FromArgb(190, pal.Text.R, pal.Text.G, pal.Text.B)),
            radius, radius + 8, style is MenuStyleMode.NintendoSwitch or MenuStyleMode.NintendoSwitch2 ? 4 : 3, font is null ? null : new FontFamily(font));

        RootBorder.Background = _look.Panel;
        RootBorder.BorderBrush = _look.PanelBorder;
        RootBorder.CornerRadius = new CornerRadius(_look.PanelRadius);
        if (_look.Font is not null)
            FontFamily = _look.Font;
        Avalonia.Controls.Documents.TextElement.SetForeground(RootBorder, _look.KeyText);
        // the Layout box and the Close button of the header follow the theme too
        Styles.Add(new Style(x => x.OfType<Button>().Class("osk-header"))
        {
            Setters =
            {
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty, _look.Key),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, _look.KeyText),
                new Setter(Avalonia.Controls.Primitives.TemplatedControl.CornerRadiusProperty, new CornerRadius(_look.KeyRadius))
            }
        });
        foreach (var b in RootBorder.GetVisualDescendants().OfType<Button>().Where(b => b.Tag is null))
            b.Classes.Add("osk-header");
        BuildKeys();
    }

    public static readonly string[] Layouts = ["EN", "NL", "IT", "FA"];

    public string Layout => _layout;
    public bool IsShift => _shift;
    public bool IsCaps => _caps;
    public bool IsSymbols => _symbols;
    /// <summary>For tests: the panel of the keyboard.</summary>
    public Border RootBorder_ForTests => RootBorder;
    private bool Upper => (_shift || _caps) && !_symbols;

    public OnScreenKeyboardWindow(ISyntheticInputService syntheticInput, string initialLayout = "EN", int uiScalePercent = 100, bool highContrast = false)
    {
        InitializeComponent();
        _syntheticInput = syntheticInput;
        _layout = Layouts.Contains(initialLayout, StringComparer.OrdinalIgnoreCase)
            ? initialLayout.ToUpperInvariant()
            : "EN";

        var scale = Math.Clamp(uiScalePercent / 100.0, 0.5, 5.5);
        Width = 780 * scale;
        Height = 410 * scale;
        _target = OurWindows().FirstOrDefault(w => w.IsActive);
        // Never takes the focus: the window you are typing into stays active, so the keys land there.
        RadialLauncher.App.Services.WindowFocusHelper.ApplyOverlayWindowFlags(this, noActivate: true);
        KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Escape) { Close(); e.Handled = true; } };
        Closed += (_, _) =>
        {
            IsShown = false;
            _closedUtc = DateTime.UtcNow;
            // give the keyboard focus back to the window it was typing into (it may have been moved to us by the desktop)
            if (_target is { IsVisible: true } t && !t.IsActive)
                t.Activate();
        };
        Opened += (_, _) =>
        {
            IsShown = true;
            RadialLauncher.App.Services.WindowFocusHelper.ApplyOverlayWindowFlags(this, noActivate: true);
            if (Screens.Primary is { } sc)
            {
                var unit = RadialLauncher.App.Services.WindowFocusHelper.UnitsPerDip(sc.Scaling);
                var aw = sc.WorkingArea.Width / unit;
                var ah = sc.WorkingArea.Height / unit;
                var fit = Math.Min(1.0, Math.Min(aw / Width, ah / Height));
                if (fit < 1.0) { Width *= fit; Height *= fit; }
            }
        };

        if (highContrast)
        {
            RootBorder.Background = new SolidColorBrush(Color.Parse("#000000"));
            RootBorder.BorderBrush = new SolidColorBrush(Color.Parse("#FFD700"));
            RootBorder.BorderThickness = new Thickness(3);
        }

        LayoutCombo.ItemsSource = Layouts;
        LayoutCombo.SelectedItem = _layout;
        BuildKeys();
    }

    public void MoveSelection(int dx, int dy)
    {
        if (_keyGrid.Count == 0) return;
        _rowIdx = (_rowIdx + dy + _keyGrid.Count) % _keyGrid.Count;
        var row = _keyGrid[_rowIdx];
        if (row.Count == 0) return;
        _colIdx = Math.Clamp(_colIdx, 0, row.Count - 1);
        _colIdx = (_colIdx + dx + row.Count) % row.Count;
        HighlightSelected();
    }

    public void PressSelected()
    {
        if (_rowIdx >= 0 && _rowIdx < _keyGrid.Count && _colIdx >= 0 && _colIdx < _keyGrid[_rowIdx].Count)
            HandleKeyToken(_keyGrid[_rowIdx][_colIdx].Tag?.ToString() ?? string.Empty);
    }

    public void Backspace() => Tap("Backspace");
    public void Space() => Tap("Space");
    public void Enter() => Tap("Enter");
    public void Cursor(string direction) => Tap(direction);

    /// <summary>The text box of one of our own windows that currently has the keyboard focus (settings, add profile...), if one of our windows is the active one.</summary>
    /// <summary>Where to look for our own windows (the app's open windows by default; tests pass their own).</summary>
    public Func<IEnumerable<Window>>? AppWindowsProvider { get; set; }

    private Window? _target;      // the window of ours that had the keyboard when this one opened

    private IEnumerable<Window> OurWindows() =>
        (AppWindowsProvider?.Invoke()
         ?? (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Windows
         ?? Array.Empty<Window>()).Where(w => !ReferenceEquals(w, this) && w.IsVisible).ToList();

    private static TextBox? FocusedBox(Window w) => w.FocusManager?.GetFocusedElement() is TextBox { IsEffectivelyEnabled: true } tb ? tb : null;

    private TextBox? AppTextBox()
    {
        var windows = OurWindows().ToList();
        // the active window first; when the system gave the focus to this keyboard (some desktops do), the window that had it before
        // opening, then any other window of ours with a focused text box
        foreach (var w in windows.Where(w => w.IsActive))
            if (FocusedBox(w) is { } a) return a;
        if (_target is { IsVisible: true } t && FocusedBox(t) is { } remembered) return remembered;
        return IsActive || windows.All(w => !w.IsActive) ? windows.Select(FocusedBox).FirstOrDefault(b => b is not null) : null;
    }

    private static Avalonia.Input.Key? KeyFor(string name) => name switch
    {
        "Backspace" => Avalonia.Input.Key.Back, "Enter" => Avalonia.Input.Key.Enter, "Left" => Avalonia.Input.Key.Left,
        "Right" => Avalonia.Input.Key.Right, "Up" => Avalonia.Input.Key.Up, "Down" => Avalonia.Input.Key.Down,
        "Tab" => Avalonia.Input.Key.Tab, "Escape" => Avalonia.Input.Key.Escape, _ => null
    };

    /// <summary>A key press: typed straight into our own text box when one has the focus, otherwise sent to whichever app is in front.</summary>
    private void Tap(string key)
    {
        if (AppTextBox() is { } tb)
        {
            if (key == "Space") { tb.SelectedText = " "; return; }
            if (KeyFor(key) is { } k)
            {
                RadialLauncher.App.Services.InputDeviceTracker.SyntheticDepth++;
                try { tb.RaiseEvent(new Avalonia.Input.KeyEventArgs { RoutedEvent = Avalonia.Input.InputElement.KeyDownEvent, Key = k, Source = tb }); }
                finally { RadialLauncher.App.Services.InputDeviceTracker.SyntheticDepth--; }
                return;
            }
        }
        _syntheticInput.SendKeyTap(key);
    }

    private void Type(string text)
    {
        if (AppTextBox() is { } tb) tb.SelectedText = text;
        else _syntheticInput.SendText(text);
    }
    public void ToggleShift() { _shift = !_shift; BuildKeys(); }
    public void ToggleCaps() { _caps = !_caps; BuildKeys(); }
    public void ToggleSymbols() { _symbols = !_symbols; BuildKeys(); }

    /// <summary>Next (+1) or previous (-1) language layout.</summary>
    public void CycleLayout(int direction)
    {
        var i = Array.FindIndex(Layouts, l => string.Equals(l, _layout, StringComparison.OrdinalIgnoreCase));
        _layout = Layouts[((i < 0 ? 0 : i) + direction + Layouts.Length) % Layouts.Length];
        _symbols = false;
        LayoutCombo.SelectedItem = _layout;      // also rebuilds the keys
        BuildKeys();
    }

    private void OnLayoutSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (LayoutCombo.SelectedItem is string s && !string.Equals(s, _layout, StringComparison.OrdinalIgnoreCase))
        {
            _layout = s;
            BuildKeys();
        }
    }

    private void BuildKeys()
    {
        RowsHost.Children.Clear();
        _keyGrid.Clear();

        var rows = GetRows();
        foreach (var rowKeys in rows)
        {
            var grid = new Grid { ColumnSpacing = 5 };
            var btnRow = new List<Button>();
            for (int c = 0; c < rowKeys.Length; c++)
            {
                var token = rowKeys[c];
                double weight = token is "SPACE" ? 4.0 : (token is "BKSP" or "ENTER" or "SHIFT" or "SYM" or "CAPS" or "LANG" or "CLOSE" ? 1.5 : 1.0);
                grid.ColumnDefinitions.Add(new ColumnDefinition(weight, GridUnitType.Star));

                object label = token switch
                {
                    "BKSP" => KeyIcon("ui:backspace"),
                    "SPACE" => "Space",
                    "ENTER" => KeyIcon("ui:enter"),
                    "SHIFT" => _shift
                        ? new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            Spacing = 6,
                            Children = { KeyIcon("ui:shift"), new TextBlock { Text = "ON", VerticalAlignment = VerticalAlignment.Center } }
                        }
                        : KeyIcon("ui:shift"),
                    "SYM" => _symbols ? "ABC" : "123#",
                    "CLOSE" => "Close",
                    "CAPS" => _caps ? "CAPS ON" : "Caps",
                    "LANG" => _layout,
                    "LEFT" => "←",
                    "RIGHT" => "→",
                    "UP" => "↑",
                    "DOWN" => "↓",
                    "TAB" => "Tab",
                    "ESC" => "Esc",
                    _ => Upper ? token.ToUpperInvariant() : token
                };

                var btn = new Button
                {
                    Content = label,
                    Tag = token,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    MinHeight = 42,
                    CornerRadius = new CornerRadius(_look?.KeyRadius ?? 8),
                    FontWeight = FontWeight.SemiBold,
                    FontSize = 14
                };
                if (_look is not null)
                {
                    btn.Background = _look.Key;
                    btn.Foreground = _look.KeyText;
                }
                var captured = token;
                btn.Click += (_, _) => HandleKeyToken(captured);
                Grid.SetColumn(btn, c);
                grid.Children.Add(btn);
                btnRow.Add(btn);
            }
            _keyGrid.Add(btnRow);
            RowsHost.Children.Add(grid);
        }

        _rowIdx = Math.Clamp(_rowIdx, 0, Math.Max(0, _keyGrid.Count - 1));
        _colIdx = _keyGrid.Count > 0 ? Math.Clamp(_colIdx, 0, Math.Max(0, _keyGrid[_rowIdx].Count - 1)) : 0;
        HighlightSelected();
    }

    private static PathIcon KeyIcon(string key) => new()
    {
        Data = RadialLauncher.App.Controls.BuiltInIcons.GetGeometry(key),
        Width = 18,
        Height = 18
    };

    private void HighlightSelected()
    {
        for (int r = 0; r < _keyGrid.Count; r++)
        {
            for (int c = 0; c < _keyGrid[r].Count; c++)
            {
                var b = _keyGrid[r][c];
                bool sel = r == _rowIdx && c == _colIdx;
                b.BorderThickness = new Thickness(sel ? (_look?.FocusThickness ?? 2.5) : 1);
                b.BorderBrush = sel ? _look?.Focus ?? new SolidColorBrush(Color.Parse("#F59E0B")) : _look?.Muted ?? Brushes.Gray;
            }
        }
    }

    private void HandleKeyToken(string token)
    {
        switch (token)
        {
            case "BKSP": Tap("Backspace"); break;
            case "ENTER": Tap("Enter"); break;
            case "SPACE": Tap("Space"); break;
            case "SHIFT": ToggleShift(); break;
            case "CAPS": ToggleCaps(); break;
            case "SYM": ToggleSymbols(); break;
            case "LANG": CycleLayout(1); break;
            case "CLOSE": Close(); break;
            case "LEFT": Tap("Left"); break;
            case "RIGHT": Tap("Right"); break;
            case "UP": Tap("Up"); break;
            case "DOWN": Tap("Down"); break;
            case "TAB": Tap("Tab"); break;
            case "ESC": Tap("Escape"); break;
            default:
                var text = Upper ? token.ToUpperInvariant() : token;
                Type(text);
                if (_shift)
                {
                    _shift = false;           // shift is for one character; caps lock stays
                    BuildKeys();
                }
                break;
        }
    }

    private static readonly string[] UtilityRow = ["CAPS", "ESC", "TAB", "LEFT", "DOWN", "UP", "RIGHT", "LANG", "CLOSE"];

    private string[][] GetRows() => GetLetterRows().Append(UtilityRow).ToArray();

    private string[][] GetLetterRows()
    {
        if (_symbols)
        {
            return
            [
                ["1", "2", "3", "4", "5", "6", "7", "8", "9", "0", "BKSP"],
                ["!", "@", "#", "$", "%", "^", "&", "*", "(", ")"],
                ["-", "_", "=", "+", "[", "]", "{", "}", "/", "\\"],
                ["SYM", ":", ";", "\"", "'", "SPACE", ".", ",", "?", "ENTER"]
            ];
        }

        if (_layout == "FA")
        {
            return
            [
                ["ض", "ص", "ث", "ق", "ف", "غ", "ع", "ه", "خ", "ح", "ج", "چ", "BKSP"],
                ["ش", "س", "ی", "ب", "ل", "ا", "ت", "ن", "م", "ک", "گ"],
                ["SHIFT", "ظ", "ط", "ز", "ر", "ذ", "د", "پ", "و", "ژ"],
                ["SYM", "،", ".", "SPACE", "؟", "ENTER"]
            ];
        }

        if (_layout == "IT")
        {
            return
            [
                ["q", "w", "e", "r", "t", "y", "u", "i", "o", "p", "è", "BKSP"],
                ["a", "s", "d", "f", "g", "h", "j", "k", "l", "ò", "à"],
                ["SHIFT", "z", "x", "c", "v", "b", "n", "m", "ù", "."],
                ["SYM", ",", "SPACE", "-", "ENTER"]
            ];
        }

        if (_layout == "NL")
        {
            return
            [
                ["q", "w", "e", "r", "t", "y", "u", "i", "o", "p", "ë", "BKSP"],
                ["a", "s", "d", "f", "g", "h", "j", "k", "l", "é", "ï"],
                ["SHIFT", "z", "x", "c", "v", "b", "n", "m", ",", "."],
                ["SYM", "-", "SPACE", "?", "ENTER"]
            ];
        }

        return
        [
            ["q", "w", "e", "r", "t", "y", "u", "i", "o", "p", "BKSP"],
            ["a", "s", "d", "f", "g", "h", "j", "k", "l"],
            ["SHIFT", "z", "x", "c", "v", "b", "n", "m", ",", "."],
            ["SYM", "/", "SPACE", "-", "ENTER"]
        ];
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e) => Close();
}
