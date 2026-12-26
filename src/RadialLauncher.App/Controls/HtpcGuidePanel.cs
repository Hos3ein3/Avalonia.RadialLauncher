using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>
/// Settings → HTPC Guide: how to turn a PC into a living-room box, per operating system (Bazzite / CachyOS / Linux, Windows, macOS):
/// a tick-off setup checklist (remembered), apps to install with copy-ready commands, tools such as SDL2 or debloat scripts, and
/// the RadialLauncher settings that matter. Every control is a normal button / check box, so the controller can use all of it.
/// </summary>
public sealed class HtpcGuidePanel : UserControl
{
    private string _dataDir = string.Empty;
    private Action? _installSdl2;
    private HashSet<string> _done = new(StringComparer.Ordinal);
    private string _os = HtpcGuide.KeyForCurrentOs();
    private readonly StackPanel _body = new() { Spacing = 14 };
    private readonly WrapPanel _tabs = new();
    private readonly TextBlock _note = new() { FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap };

    public HtpcGuidePanel()
    {
        Content = new ScrollViewer
        {
            Content = new StackPanel { Spacing = 14, Margin = new Thickness(0, 10, 0, 0), Children = { Header(), _body } },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 14, 40)
        };
    }

    public void Load(string dataDirectory, Action? installSdl2)
    {
        _dataDir = dataDirectory;
        _installSdl2 = installSdl2;
        _done = ReadDone();
        Rebuild();
    }

    private string DoneFile => Path.Combine(_dataDir, "htpc-checklist.txt");

    private HashSet<string> ReadDone()
    {
        try
        {
            if (File.Exists(DoneFile))
                return new HashSet<string>(File.ReadAllLines(DoneFile).Where(l => l.Length > 0), StringComparer.Ordinal);
        }
        catch { }
        return new HashSet<string>(StringComparer.Ordinal);
    }

    private void SaveDone()
    {
        try
        {
            Directory.CreateDirectory(_dataDir);
            File.WriteAllLines(DoneFile, _done);
        }
        catch { }
    }

    private static Border Card(params Control[] children)
    {
        var sp = new StackPanel { Spacing = 8 };
        foreach (var c in children) sp.Children.Add(c);
        var b = new Border { Child = sp };
        b.Classes.Add("card");
        return b;
    }

    private Control Header()
    {
        return Card(
            new TextBlock { Text = "Build a great HTPC", FontSize = 17, FontWeight = FontWeight.SemiBold },
            new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                Opacity = 0.8,
                Text = "RadialLauncher is made for a living-room PC. Pick your operating system for a step-by-step setup, the apps worth installing and the tools that matter. " +
                       "Tick steps off as you go; the list is remembered."
            },
            _tabs,
            _note);
    }

    private void Rebuild()
    {
        _tabs.Children.Clear();
        foreach (var g in HtpcGuide.All)
        {
            var key = g.Key;
            var b = new Button
            {
                Content = g.Title,
                MinHeight = 42,
                Margin = new Thickness(0, 0, 8, 6),
                CornerRadius = new CornerRadius(21),
                Padding = new Thickness(18, 0),
                FontWeight = key == _os ? FontWeight.Bold : FontWeight.Normal
            };
            if (key == _os)
                b.Classes.Add("accent");
            b.Click += (_, _) => { _os = key; Rebuild(); };
            _tabs.Children.Add(b);
        }

        var guide = HtpcGuide.For(_os);
        var done = guide.Steps.Count(s => _done.Contains(s.Id));
        _note.Text = $"{guide.Title}: {done} of {guide.Steps.Count} steps done." + (_os == HtpcGuide.KeyForCurrentOs() ? "  (this is the system you are on)" : string.Empty);

        _body.Children.Clear();
        _body.Children.Add(Card(new TextBlock { Text = guide.Intro, TextWrapping = TextWrapping.Wrap, Opacity = 0.9 }));
        _body.Children.Add(StepsCard(guide));
        _body.Children.Add(AppsCard(guide));
        _body.Children.Add(ToolsCard(guide));
        _body.Children.Add(Card(
            new TextBlock { Text = "In RadialLauncher", FontSize = 16, FontWeight = FontWeight.SemiBold },
            new StackPanel { Spacing = 4, Children = { } }.WithChildren(guide.LauncherTips.Select(t => new TextBlock { Text = "•  " + t, TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Opacity = 0.85 }))));
    }

    private Border StepsCard(HtpcOsGuide guide)
    {
        var list = new StackPanel { Spacing = 10 };
        foreach (var step in guide.Steps)
        {
            var box = new CheckBox { Content = step.Title, IsChecked = _done.Contains(step.Id), FontWeight = FontWeight.SemiBold, MinHeight = 38 };
            var id = step.Id;
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true) _done.Add(id); else _done.Remove(id);
                SaveDone();
                _note.Text = $"{guide.Title}: {guide.Steps.Count(s => _done.Contains(s.Id))} of {guide.Steps.Count} steps done.";
            };
            var item = new StackPanel { Spacing = 4 };
            item.Children.Add(box);
            item.Children.Add(new TextBlock { Text = step.Detail, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75, Margin = new Thickness(28, 0, 0, 0) });
            var actions = new WrapPanel { Margin = new Thickness(28, 0, 0, 0) };
            if (step.Command is { } cmd)
                actions.Children.Add(CopyButton(cmd));
            if (step.Url is { } url)
                actions.Children.Add(LinkButton("Open page", url));
            if (actions.Children.Count > 0)
                item.Children.Add(actions);
            list.Children.Add(item);
        }

        return Card(new TextBlock { Text = "Setup checklist", FontSize = 16, FontWeight = FontWeight.SemiBold }, list);
    }

    private Border AppsCard(HtpcOsGuide guide)
    {
        var list = new StackPanel { Spacing = 10 };
        foreach (var app in guide.Apps)
        {
            var row = new StackPanel { Spacing = 3 };
            row.Children.Add(new TextBlock { Text = app.Name, FontWeight = FontWeight.SemiBold });
            row.Children.Add(new TextBlock { Text = app.What, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75 });
            var actions = new WrapPanel();
            actions.Children.Add(LinkButton("Open website", app.Url));
            if (app.InstallCommand is { } cmd)
                actions.Children.Add(CopyButton(cmd, "Copy install command"));
            row.Children.Add(actions);
            list.Children.Add(row);
        }

        return Card(new TextBlock { Text = "Apps worth installing", FontSize = 16, FontWeight = FontWeight.SemiBold }, list);
    }

    private Border ToolsCard(HtpcOsGuide guide)
    {
        var list = new StackPanel { Spacing = 10 };
        foreach (var tool in guide.Tools)
        {
            var row = new StackPanel { Spacing = 3 };
            row.Children.Add(new TextBlock { Text = tool.Name, FontWeight = FontWeight.SemiBold });
            row.Children.Add(new TextBlock { Text = tool.What, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75 });
            var actions = new WrapPanel();
            if (tool.Action == "install-sdl2" && _installSdl2 is not null)
            {
                var b = new Button { Content = "Install SDL2 now", MinHeight = 38, Margin = new Thickness(0, 2, 8, 2) };
                b.Classes.Add("accent");
                b.Click += (_, _) => _installSdl2();
                actions.Children.Add(b);
            }
            if (tool.Command is { } cmd)
                actions.Children.Add(CopyButton(cmd));
            if (tool.Url is { } url)
                actions.Children.Add(LinkButton("Open page", url));
            row.Children.Add(actions);
            list.Children.Add(row);
        }

        return Card(new TextBlock { Text = "Tools and tweaks", FontSize = 16, FontWeight = FontWeight.SemiBold }, list);
    }

    private Button LinkButton(string text, string url)
    {
        var b = new Button { Content = text, MinHeight = 38, Margin = new Thickness(0, 2, 8, 2) };
        b.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = url, UseShellExecute = true }); } catch { }
        };
        return b;
    }

    private Button CopyButton(string command, string text = "Copy command")
    {
        var b = new Button { Content = text, MinHeight = 38, Margin = new Thickness(0, 2, 8, 2) };
        ToolTip.SetTip(b, command);
        b.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(command);
            b.Content = "Copied ✓";
            await Task.Delay(1500);
            b.Content = text;
        };
        return b;
    }
}

internal static class PanelExtensions
{
    public static StackPanel WithChildren(this StackPanel panel, IEnumerable<Control> children)
    {
        foreach (var c in children) panel.Children.Add(c);
        return panel;
    }
}
