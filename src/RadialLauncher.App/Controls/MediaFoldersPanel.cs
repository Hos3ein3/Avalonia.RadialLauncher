using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.Controls;

/// <summary>Settings → Media: every media folder (startup, gallery, screen saver, menu sound) with its files and folders, add / new folder / open / delete.</summary>
public sealed class MediaFoldersPanel : UserControl
{
    private IPlatformService? _platform;
    private readonly StackPanel _host = new() { Spacing = 14 };
    private readonly HashSet<string> _expanded = new() { "startup" };
    public event Action? Changed;

    public MediaFoldersPanel()
    {
        Content = _host;
    }

    public void Load(IPlatformService? platform)
    {
        _platform = platform;
        Rebuild();
    }

    public void Rebuild()
    {
        _host.Children.Clear();
        foreach (var f in MediaFolderCatalog.All(_platform))
            _host.Children.Add(Section(f));
    }

    private Control Section(MediaFolderInfo folder)
    {
        var entries = MediaFolderCatalog.Scan(folder);
        var files = entries.Count(e => !e.IsFolder);
        var open = _expanded.Contains(folder.Id);

        var toggle = new Button { Content = open ? "Hide files" : $"Show files ({files})", MinHeight = 40, Margin = new Thickness(0, 0, 8, 6) };
        toggle.Click += (_, _) => { if (!_expanded.Remove(folder.Id)) _expanded.Add(folder.Id); Rebuild(); };
        var add = new Button { Content = "Add files…", MinHeight = 40, Margin = new Thickness(0, 0, 8, 6) };
        add.Click += async (_, _) => await AddAsync(folder, folder.Path);
        var openFolder = new Button { Content = "Open folder", MinHeight = 40, Margin = new Thickness(0, 0, 8, 6) };
        openFolder.Click += (_, _) => OpenInFileManager(folder.Path);
        var buttons = new WrapPanel { Children = { toggle, add, openFolder } };

        if (folder.AllowSubfolders)
        {
            var name = new TextBox { Watermark = "New folder name", MinWidth = 200, MinHeight = 40, Margin = new Thickness(0, 0, 8, 6) };
            var make = new Button { Content = "Create folder", MinHeight = 40, Margin = new Thickness(0, 0, 8, 6) };
            make.Click += (_, _) =>
            {
                if (MediaFolderCatalog.CreateSubfolder(folder, name.Text ?? string.Empty) is not null)
                {
                    _expanded.Add(folder.Id);
                    Changed?.Invoke();
                    Rebuild();
                }
            };
            buttons.Children.Add(name);
            buttons.Children.Add(make);
        }

        var body = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = folder.Title, FontSize = 16, FontWeight = FontWeight.SemiBold },
                new TextBlock { Text = folder.Description, FontSize = 12, Opacity = 0.8, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = folder.Path, FontSize = 11, Opacity = 0.6, TextWrapping = TextWrapping.Wrap },
                buttons
            }
        };

        if (open)
        {
            if (entries.Count == 0)
                body.Children.Add(new TextBlock { Text = "Nothing here yet.", Opacity = 0.65 });
            foreach (var e in entries)
                body.Children.Add(EntryRow(folder, e));
        }

        var card = new Border { Child = body, Padding = new Thickness(14) };
        card.Classes.Add("card");
        return card;
    }

    private Control EntryRow(MediaFolderInfo folder, MediaEntry entry)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto"), ColumnSpacing = 8 };
        var icon = entry.IsFolder ? "builtin:folder"
            : SplashAssetsService.ImageExtensions.Contains(Path.GetExtension(entry.FullPath)) ? "builtin:photo"
            : SplashAssetsService.AudioExtensions.Contains(Path.GetExtension(entry.FullPath)) ? "builtin:music" : "builtin:video";
        row.Children.Add(new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = 18, Height = 18, VerticalAlignment = VerticalAlignment.Center });
        var name = new TextBlock { Text = entry.Relative, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(name, 1);
        row.Children.Add(name);
        var size = new TextBlock { Text = entry.IsFolder ? "folder" : MediaFolderCatalog.Size(entry.Size), Opacity = 0.6, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(size, 2);
        row.Children.Add(size);

        if (entry.IsFolder)
        {
            var addHere = new Button { Content = "Add here…", MinHeight = 36 };
            addHere.Click += async (_, _) => await AddAsync(folder, entry.FullPath);
            Grid.SetColumn(addHere, 3);
            row.Children.Add(addHere);
        }
        else if (folder.Id == "gallery")
        {
            var view = new Button { Content = "Open", MinHeight = 36 };
            view.Click += (_, _) => GalleryService.Open(entry.FullPath, _platform);
            Grid.SetColumn(view, 3);
            row.Children.Add(view);
        }

        var del = new Button { Content = "Delete", MinHeight = 36 };
        var armed = false;
        del.Click += (_, _) =>
        {
            if (!armed) { armed = true; del.Content = "Press again"; return; }
            if (MediaFolderCatalog.Delete(folder, entry))
            {
                Changed?.Invoke();
                Rebuild();
            }
        };
        Grid.SetColumn(del, 4);
        row.Children.Add(del);
        return row;
    }

    private async Task AddAsync(MediaFolderInfo folder, string destination)
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
            return;
        var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add to " + folder.Title,
            AllowMultiple = true,
            FileTypeFilter = new[] { new FilePickerFileType("Media") { Patterns = folder.Patterns }, FilePickerFileTypes.All }
        });
        Directory.CreateDirectory(destination);
        foreach (var f in picked)
            Import(f.Path.LocalPath, destination);
        _expanded.Add(folder.Id);
        Changed?.Invoke();
        Rebuild();
    }

    /// <summary>Copies a file into a folder, never overwriting an existing one (a time stamp is added to the name instead).</summary>
    public static string Import(string source, string destinationFolder)
    {
        var name = Path.GetFileName(source);
        var dest = Path.Combine(destinationFolder, name);
        if (File.Exists(dest))
            dest = Path.Combine(destinationFolder, $"{Path.GetFileNameWithoutExtension(name)}-{DateTime.UtcNow:yyyyMMddHHmmssfff}{Path.GetExtension(name)}");
        File.Copy(source, dest, overwrite: false);
        return dest;
    }

    private static void OpenInFileManager(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = dir, UseShellExecute = true });
        }
        catch { }
    }
}
