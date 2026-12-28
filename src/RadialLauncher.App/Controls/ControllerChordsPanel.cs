using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>
/// Settings → Input &amp; Controls (bottom): the button chords that open the menu and the built-in keyboard, one section per controller.
/// Every drop-down shows the controller's own button picture and name (Cross, Circle… / A, B… / Share…).
/// </summary>
public sealed class ControllerChordsPanel : UserControl
{
    public sealed record ChordOption(string Key, string Label, ControllerButtonLabels.Family Family);

    private Dictionary<string, ControllerChordSettings> _store = new();
    private AppSettings? _defaults;
    private string _active = "Xbox";
    private bool _loading;
    private readonly StackPanel _host = new() { Spacing = 8 };
    public event Action? Changed;

    public ControllerChordsPanel()
    {
        var card = new Border { Padding = new Thickness(16) };
        card.Classes.Add("card");
        card.Child = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Controller chords (per controller)", FontSize = 17, FontWeight = FontWeight.SemiBold },
                new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                    Text = "Hold two buttons together to open the menu, or to open and close the built-in keyboard, from anywhere. Each controller has its own buttons and its own chords; " +
                           "the controller you picked as the active profile is the one in use. Pick None for both to turn a chord off. Turn the keyboard on or off in Features & System."
                },
                _host
            }
        };
        Content = card;
    }

    public void Load(Dictionary<string, ControllerChordSettings> store, AppSettings defaults, string activeKey)
    {
        _store = store;
        _defaults = defaults;
        _active = string.IsNullOrWhiteSpace(activeKey) ? "Xbox" : activeKey;
        Rebuild();
    }

    public static IReadOnlyList<(string Key, string Name)> Controllers { get; } =
        new[] { ("Xbox", "Xbox (default)") }.Concat(ControllerProfileDefaults.CustomControllerOptions).ToList();

    public static IReadOnlyList<ChordOption> OptionsFor(string controllerKey)
    {
        var family = ControllerButtonLabels.FamilyOf(controllerKey);
        return new[] { new ChordOption(string.Empty, ControllerButtonLabels.NoneLabel, family) }
            .Concat(ControllerButtonLabels.ChordButtonKeys.Select(k => new ChordOption(k, ControllerButtonLabels.LabelFor(k, family), family))).ToList();
    }

    private void Rebuild()
    {
        _host.Children.Clear();
        foreach (var (key, name) in Controllers)
        {
            var section = new StackPanel { Spacing = 10, Margin = new Thickness(4, 8, 4, 8) };
            section.Children.Add(ChordRow("Controller menu chord", key, ChordKind.Menu));
            section.Children.Add(ChordRow("Built-in keyboard chord", key, ChordKind.Keyboard));
            section.Children.Add(ChordRow("Switch windows (hold the first button, press the second for every step, like Alt+Tab)", key, ChordKind.Switch));
            var expander = new Expander
            {
                Header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { new ControllerButtonGlyph("FaceBottom", ControllerButtonLabels.FamilyOf(key)), new TextBlock { Text = name + (key == _active ? "  (active)" : string.Empty), VerticalAlignment = VerticalAlignment.Center, FontWeight = key == _active ? FontWeight.Bold : FontWeight.Normal } } },
                IsExpanded = key == _active,
                Content = section,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            _host.Children.Add(expander);
        }
    }

    private enum ChordKind { Menu, Keyboard, Switch }

    private Control ChordRow(string label, string controllerKey, ChordKind kind)
    {
        var options = OptionsFor(controllerKey);
        string? Own(ControllerChordSettings c) => kind switch { ChordKind.Menu => c.MenuChord, ChordKind.Keyboard => c.OskChord, _ => c.SwitchChord };
        var current = _store.TryGetValue(controllerKey, out var own) && Own(own) is { } mine
            ? mine
            : kind switch { ChordKind.Menu => _defaults?.ControllerMenuChord, ChordKind.Keyboard => _defaults?.OskToggleChord, _ => _defaults?.WindowSwitchChord };
        var (k1, k2) = ControllerButtonLabels.SplitChord(current);

        ComboBox Make(string selectedKey)
        {
            var box = new ComboBox { ItemsSource = options, MinWidth = 220, MinHeight = 40, ItemTemplate = Template() };
            box.SelectedItem = options.FirstOrDefault(o => o.Key == selectedKey) ?? options[0];
            return box;
        }

        var a = Make(k1);
        var b = Make(k2);
        void Save()
        {
            if (_loading) return;
            var chord = ControllerButtonLabels.JoinChord(((ChordOption?)a.SelectedItem)?.Key ?? string.Empty, ((ChordOption?)b.SelectedItem)?.Key ?? string.Empty);
            if (!_store.TryGetValue(controllerKey, out var entry))
                _store[controllerKey] = entry = new ControllerChordSettings();
            if (kind == ChordKind.Menu) entry.MenuChord = chord; else if (kind == ChordKind.Keyboard) entry.OskChord = chord; else entry.SwitchChord = chord;
            Changed?.Invoke();
        }

        a.SelectionChanged += (_, _) => Save();
        b.SelectionChanged += (_, _) => Save();
        return new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = label, FontSize = 12, Opacity = 0.8 },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { a, new TextBlock { Text = "+", VerticalAlignment = VerticalAlignment.Center }, b } }
            }
        };
    }

    private static IDataTemplate Template() => new FuncDataTemplate<ChordOption>((o, _) => new StackPanel
    {
        Orientation = Orientation.Horizontal,
        Spacing = 10,
        Children =
        {
            new ControllerButtonGlyph(o?.Key ?? string.Empty, o?.Family ?? ControllerButtonLabels.Family.Xbox),
            new TextBlock { Text = o?.Label ?? string.Empty, VerticalAlignment = VerticalAlignment.Center }
        }
    });
}
