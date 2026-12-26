using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Controls;

/// <summary>Settings → Gallery: add pictures, sounds and videos to Assets/myMedia/gallery and open them in the launcher's own viewer / player.</summary>
public sealed class GalleryPanel : UserControl
{
    private IPlatformService? _platform;
    private AppSettings? _settings;
    private readonly StackPanel _list = new() { Spacing = 8 };
    private readonly TextBlock _where = new() { FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _count = new() { FontSize = 12, Opacity = 0.75 };

    public GalleryPanel()
    {
        var add = new Button { Content = "Add files…", MinHeight = 42, Margin = new Thickness(0, 0, 8, 6) };
        add.Click += async (_, _) => await AddAsync();
        var folder = new Button { Content = "Open the gallery folder", MinHeight = 42, Margin = new Thickness(0, 0, 8, 6) };
        folder.Click += (_, _) => OpenFolder();
        var refresh = new Button { Content = "Refresh", MinHeight = 42, Margin = new Thickness(0, 0, 8, 6) };
        refresh.Click += (_, _) => Rebuild();

        var head = new Border { Child = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Gallery", FontSize = 17, FontWeight = FontWeight.SemiBold },
                new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12,
                    Opacity = 0.8,
                    Text = "Put pictures, sounds and videos here and open them with RadialLauncher's own viewer and player (not the operating system's). " +
                           "Turn on the Gallery folder in the menu under Menu editor → Built-in categories. Pictures work as slideshows, sounds and videos as playlists; " +
                           "sound and video need the free VLC player installed."
                },
                _where,
                new WrapPanel { Children = { add, folder, refresh } },
                _count
            }
        } };
        head.Classes.Add("card");

        Content = new ScrollViewer
        {
            Content = new StackPanel { Spacing = 14, Margin = new Thickness(0, 10, 0, 0), Children = { head, _list } },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 14, 40)
        };
    }

    public void Load(IPlatformService platform, AppSettings? settings)
    {
        _platform = platform;
        _settings = settings;
        Rebuild();
    }

    private string Folder => GalleryService.Folder(_platform);

    private void Rebuild()
    {
        _where.Text = "Folder: " + Folder;
        _list.Children.Clear();
        var items = GalleryService.Scan(Folder);
        _count.Text = items.Count == 0 ? "No files yet." : $"{items.Count} file(s): {items.Count(i => i.Kind == GalleryKind.Image)} pictures, {items.Count(i => i.Kind == GalleryKind.Sound)} sounds, {items.Count(i => i.Kind == GalleryKind.Video)} videos.";
        foreach (var item in items)
            _list.Children.Add(Row(item));
    }

    private Control Row(GalleryItem item)
    {
        var icon = item.Kind switch { GalleryKind.Image => "builtin:photo", GalleryKind.Sound => "builtin:music", _ => "builtin:video" };
        var open = new Button { Content = item.Kind == GalleryKind.Image ? "View" : "Play", MinHeight = 40, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
        open.Click += (_, _) => GalleryService.Open(item.Path, _platform);
        var remove = new Button { Content = "Delete", MinHeight = 40 };
        var armed = false;
        remove.Click += (_, _) =>
        {
            if (!armed) { armed = true; remove.Content = "Press again to delete"; return; }
            try { File.Delete(item.Path); } catch { }
            Rebuild();
        };
        var relative = Path.GetRelativePath(Folder, item.Path);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 10 };
        row.Children.Add(new PathIcon { Data = BuiltInIcons.GetGeometry(icon), Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center });
        var name = new TextBlock { Text = relative, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(name, 1);
        Grid.SetColumn(open, 2);
        Grid.SetColumn(remove, 3);
        row.Children.Add(name);
        row.Children.Add(open);
        row.Children.Add(remove);
        var card = new Border { Child = row, Padding = new Thickness(12, 8) };
        card.Classes.Add("card");
        return card;
    }

    private async Task AddAsync()
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
            return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add to the gallery",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Pictures, sounds and videos")
                {
                    Patterns = SplashAssetsService.ImageFilePatterns.Concat(SplashAssetsService.AudioFilePatterns).Concat(SplashAssetsService.VideoFilePatterns).ToArray()
                },
                FilePickerFileTypes.All
            }
        });
        try
        {
            Directory.CreateDirectory(Folder);
            foreach (var f in files)
            {
                var src = f.Path.LocalPath;
                if (GalleryService.KindOf(src) is null)
                    continue;
                var dest = Path.Combine(Folder, Path.GetFileName(src));
                if (File.Exists(dest))
                    dest = Path.Combine(Folder, $"{Path.GetFileNameWithoutExtension(src)}-{DateTime.Now:yyyyMMddHHmmss}{Path.GetExtension(src)}");
                File.Copy(src, dest);
            }
        }
        catch { }
        Rebuild();
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = Folder, UseShellExecute = true });
        }
        catch { }
    }
}
