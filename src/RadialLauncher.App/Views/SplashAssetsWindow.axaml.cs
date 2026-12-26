using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RadialLauncher.App.Controls;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.Views;

public partial class SplashAssetsWindow : Window
{
    private readonly IPlatformService? _platform;
    private readonly IList<string> _removedBuiltInNames;
    private readonly Action? _onAssetsChanged;

    public SplashAssetsWindow()
    {
        InitializeComponent();
        RadialLauncher.App.Services.DialogOverlay.Register(this, always: true);
        _removedBuiltInNames = new List<string>();
    }

    public SplashAssetsWindow(
        IPlatformService? platform,
        IList<string> removedBuiltInNames,
        Action? onAssetsChanged = null) : this()
    {
        _platform = platform;
        _removedBuiltInNames = removedBuiltInNames;
        _onAssetsChanged = onAssetsChanged;
        RebuildLists();
    }

    private void RebuildLists()
    {
        RebuildImageList();
        RebuildSoundList();
    }

    private void RebuildImageList()
    {
        ImagesListPanel.Children.Clear();
        var images = SplashAssetsService.GetAssets(isImage: true, _removedBuiltInNames, _platform);
        if (images.Count == 0)
        {
            ImagesListPanel.Children.Add(new TextBlock
            {
                Text = "No splash images available. Click \"Add Image\" to add one.",
                Opacity = 0.7,
                Margin = new Thickness(8)
            });
            return;
        }

        foreach (var item in images)
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                ColumnSpacing = 12
            };

            var bmp = SplashAssetsService.TryLoadBitmap(item);
            if (bmp is not null)
            {
                var img = new Image
                {
                    Source = bmp,
                    Width = 56,
                    Height = 56,
                    Stretch = Stretch.UniformToFill
                };
                var thumb = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    ClipToBounds = true,
                    Child = img
                };
                row.Children.Add(thumb);
            }
            else
            {
                row.Children.Add(new PathIcon
                {
                    Data = Geometry.Parse(BuiltInIcons.PhotoIcon),
                    Width = 28,
                    Height = 28,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            var info = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = item.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = item.SourceLabel, FontSize = 11, Opacity = 0.65 }
                }
            };
            Grid.SetColumn(info, 1);
            row.Children.Add(info);

            var removeBtn = new Button
            {
                Content = "Remove",
                MinHeight = 36,
                VerticalAlignment = VerticalAlignment.Center
            };
            removeBtn.Click += (_, _) =>
            {
                SplashAssetsService.RemoveAsset(item, _removedBuiltInNames);
                _onAssetsChanged?.Invoke();
                RebuildLists();
            };
            Grid.SetColumn(removeBtn, 2);
            row.Children.Add(removeBtn);

            ImagesListPanel.Children.Add(new Border
            {
                Padding = new Thickness(10),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Gray,
                Child = row
            });
        }
    }

    private void RebuildSoundList()
    {
        SoundsListPanel.Children.Clear();
        var sounds = SplashAssetsService.GetAssets(isImage: false, _removedBuiltInNames, _platform);
        if (sounds.Count == 0)
        {
            SoundsListPanel.Children.Add(new TextBlock
            {
                Text = "No splash sounds available. Click \"Add Sound\" to add one.",
                Opacity = 0.7,
                Margin = new Thickness(8)
            });
            return;
        }

        foreach (var item in sounds)
        {
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"),
                ColumnSpacing = 10
            };

            row.Children.Add(new PathIcon
            {
                Data = Geometry.Parse(BuiltInIcons.AppPlay),
                Width = 20,
                Height = 20,
                VerticalAlignment = VerticalAlignment.Center
            });

            var info = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = item.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = item.SourceLabel, FontSize = 11, Opacity = 0.65 }
                }
            };
            Grid.SetColumn(info, 1);
            row.Children.Add(info);

            var playBtn = new Button
            {
                Content = "Play",
                MinHeight = 36,
                VerticalAlignment = VerticalAlignment.Center
            };
            playBtn.Click += (_, _) => SplashAssetsService.PlayAssetSoundAsync(item);
            Grid.SetColumn(playBtn, 2);
            row.Children.Add(playBtn);

            var removeBtn = new Button
            {
                Content = "Remove",
                MinHeight = 36,
                VerticalAlignment = VerticalAlignment.Center
            };
            removeBtn.Click += (_, _) =>
            {
                SplashAssetsService.RemoveAsset(item, _removedBuiltInNames);
                _onAssetsChanged?.Invoke();
                RebuildLists();
            };
            Grid.SetColumn(removeBtn, 3);
            row.Children.Add(removeBtn);

            SoundsListPanel.Children.Add(new Border
            {
                Padding = new Thickness(10),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Gray,
                Child = row
            });
        }
    }

    private async void OnAddImageClicked(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add Splash Image",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Images") { Patterns = SplashAssetsService.ImageFilePatterns },
                FilePickerFileTypes.All
            }
        });

        foreach (var file in files)
            SplashAssetsService.AddUserAsset(file.Path.LocalPath, isImage: true, _platform);

        if (files.Count > 0)
        {
            _onAssetsChanged?.Invoke();
            RebuildLists();
        }
    }

    private async void OnAddSoundClicked(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Add Splash Sound",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Audio Files") { Patterns = SplashAssetsService.AudioFilePatterns },
                FilePickerFileTypes.All
            }
        });

        foreach (var file in files)
            SplashAssetsService.AddUserAsset(file.Path.LocalPath, isImage: false, _platform);

        if (files.Count > 0)
        {
            _onAssetsChanged?.Invoke();
            RebuildLists();
        }
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e) => Close();
}
