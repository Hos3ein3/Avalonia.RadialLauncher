using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>
/// Settings → Input &amp; Controls: the controller shortcuts. Every row is a button, a gesture (double press or hold) and what it does; the list can grow and shrink.
/// The buttons are named as the active controller names them (Options, Menu, Plus ...). The same list is in the quick settings.
/// </summary>
public sealed class ControllerShortcutsPanel : UserControl
{
    private List<ControllerShortcut> _list = new();
    private string _active = "Xbox";
    private bool _loading;
    private readonly StackPanel _rows = new() { Spacing = 8 };
    public event Action? Changed;

    public ControllerShortcutsPanel()
    {
        var add = new Button { Content = "Add a shortcut", MinHeight = 40, HorizontalAlignment = HorizontalAlignment.Left };
        add.Click += (_, _) =>
        {
            _list.Add(new ControllerShortcut { Button = "Start", Gesture = ShortcutGesture.DoublePress, Action = ShortcutAction.ShowDesktop });
            Changed?.Invoke();
            Rebuild();
        };
        var card = new Border { Padding = new Thickness(16) };
        card.Classes.Add("card");
        card.Child = new StackPanel
        {
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = "Controller shortcuts", FontSize = 17, FontWeight = FontWeight.SemiBold },
                new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
                    Text = "Choose a button, how it is used and what it does: for example a double press of Options hides all windows, and the next double press brings them back. " +
                           "A button that has a double press waits a moment for the second press, so its normal job starts a little later."
                },
                _rows,
                add
            }
        };
        Content = card;
    }

    public void Load(List<ControllerShortcut> list, string activeKey)
    {
        _list = list;
        _active = string.IsNullOrWhiteSpace(activeKey) ? "Xbox" : activeKey;
        Rebuild();
    }

    private void Rebuild()
    {
        _loading = true;
        _rows.Children.Clear();
        var family = ControllerButtonLabels.FamilyOf(_active);
        var buttons = ControllerButtonLabels.ChordButtonKeys.ToList();
        var buttonNames = buttons.Select(k => ControllerButtonLabels.LabelFor(k, family)).ToList();
        var gestures = ControllerShortcuts.Gestures.ToList();
        var actions = ControllerShortcuts.Actions.ToList();
        foreach (var shortcut in _list.ToList())
        {
            var b = new ComboBox { ItemsSource = buttonNames, SelectedIndex = Math.Max(0, buttons.IndexOf(shortcut.Button)), MinWidth = 170, MinHeight = 40 };
            var g = new ComboBox { ItemsSource = gestures.Select(ControllerShortcuts.Name).ToList(), SelectedIndex = gestures.IndexOf(shortcut.Gesture), MinWidth = 150, MinHeight = 40 };
            var a = new ComboBox { ItemsSource = actions.Select(ControllerShortcuts.Name).ToList(), SelectedIndex = Math.Max(0, actions.IndexOf(shortcut.Action)), MinWidth = 300, MinHeight = 40 };
            var remove = new Button { Content = "Remove", MinHeight = 40 };
            void Save()
            {
                if (_loading) return;
                shortcut.Button = buttons[Math.Max(0, b.SelectedIndex)];
                shortcut.Gesture = gestures[Math.Max(0, g.SelectedIndex)];
                shortcut.Action = actions[Math.Max(0, a.SelectedIndex)];
                Changed?.Invoke();
            }

            b.SelectionChanged += (_, _) => Save();
            g.SelectionChanged += (_, _) => Save();
            a.SelectionChanged += (_, _) => Save();
            remove.Click += (_, _) => { _list.Remove(shortcut); Changed?.Invoke(); Rebuild(); };
            _rows.Children.Add(new WrapPanel
            {
                Children = { b, Gap(), g, Gap(), a, Gap(), remove }
            });
        }

        if (_list.Count == 0)
            _rows.Children.Add(new TextBlock { Text = "No shortcuts yet.", Opacity = 0.7 });
        _loading = false;
    }

    private static Control Gap() => new Border { Width = 8, Height = 8 };
}
