using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace RadialLauncher.App.Views;

/// <summary>
/// "Select a program" dialog: pick one of the programs running right now (start the game first), or browse for its file.
/// Returns the program name without ".exe", or null when cancelled.
/// </summary>
public sealed class ProgramPickerWindow : Window
{
    private readonly TextBox _search = new() { Watermark = "Search programs…", MinHeight = 38 };
    private readonly ListBox _list = new() { MinHeight = 320 };
    private readonly CheckBox _onlyWindowed = new() { Content = "Only programs that have a window", IsChecked = true };
    private readonly List<(string Name, string? Title)> _all = new();
    private string? _result;

    private ProgramPickerWindow()
    {
        RadialLauncher.App.Services.DialogOverlay.Register(this, always: true);
        Title = "Select a program";
        Width = 520;
        Height = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = true;

        var hint = new TextBlock
        {
            Text = "Start the game, then pick it from the list. Or browse for the program file.",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8
        };

        var refresh = new Button { Content = "Refresh", MinHeight = 38 };
        refresh.Click += (_, _) => Reload();
        var browse = new Button { Content = "Browse for a program file…", MinHeight = 38 };
        browse.Click += async (_, _) => await BrowseAsync();
        var select = new Button { Content = "Select", Classes = { "accent" }, MinHeight = 40, MinWidth = 110 };
        select.Click += (_, _) => Accept();
        var cancel = new Button { Content = "Cancel", MinHeight = 40, MinWidth = 110 };
        cancel.Click += (_, _) => Close(null);

        _search.TextChanged += (_, _) => ApplyFilter();
        _onlyWindowed.IsVisible = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();
        _onlyWindowed.IsCheckedChanged += (_, _) => Reload();
        _list.DoubleTapped += (_, _) => Accept();

        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(refresh, 1);
        top.Children.Add(_search);
        top.Children.Add(refresh);

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { cancel, select }
        };

        var root = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
        DockPanel.SetDock(hint, Dock.Top);
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(_onlyWindowed, Dock.Top);
        DockPanel.SetDock(browse, Dock.Bottom);
        DockPanel.SetDock(buttons, Dock.Bottom);
        hint.Margin = new Thickness(0, 0, 0, 10);
        top.Margin = new Thickness(0, 0, 0, 8);
        _onlyWindowed.Margin = new Thickness(0, 0, 0, 8);
        browse.Margin = new Thickness(0, 10, 0, 10);
        root.Children.Add(hint);
        root.Children.Add(top);
        root.Children.Add(_onlyWindowed);
        root.Children.Add(buttons);
        root.Children.Add(browse);
        root.Children.Add(_list);
        Content = root;

        Opened += (_, _) => Reload();
    }

    public static async Task<string?> PickAsync(Window owner)
    {
        var dialog = new ProgramPickerWindow();
        await dialog.ShowDialog<string?>(owner);
        return dialog._result;
    }

    private void Reload()
    {
        _all.Clear();
        var windowedOnly = _onlyWindowed.IsVisible && _onlyWindowed.IsChecked == true;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                var name = p.ProcessName;
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                string? title = null;
                if (_onlyWindowed.IsVisible)
                {
                    title = p.MainWindowTitle;
                    if (windowedOnly && string.IsNullOrWhiteSpace(title))
                        continue;
                }

                _all.Add((name, string.IsNullOrWhiteSpace(title) ? null : title));
            }
            catch
            {
                // the process ended while it was read
            }
            finally
            {
                p.Dispose();
            }
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = _search.Text?.Trim() ?? string.Empty;
        _list.ItemsSource = _all
            .Where(a => q.Length == 0 || a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || (a.Title?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false))
            .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Select(a => new ProgramItem(a.Name, a.Title))
            .ToList();
    }

    private void Accept()
    {
        if (_list.SelectedItem is ProgramItem item)
        {
            _result = item.Name;
            Close(_result);
        }
    }

    private async Task BrowseAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select the game's program file",
            AllowMultiple = false
        });

        if (files.Count == 0)
            return;

        var name = Path.GetFileNameWithoutExtension(files[0].Path.LocalPath);
        if (!string.IsNullOrWhiteSpace(name))
        {
            _result = name;
            Close(_result);
        }
    }

    private sealed record ProgramItem(string Name, string? Title)
    {
        public override string ToString() => string.IsNullOrWhiteSpace(Title) ? Name : $"{Name}   —   {Title}";
    }
}
