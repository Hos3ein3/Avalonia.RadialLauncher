using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>What was chosen in the picture picker: a built-in picture, a file of your own, or "no picture".</summary>
public sealed record AvatarChoice(Uri? Default, string? File, bool Remove);

/// <summary>
/// "Change picture": every built-in picture in a grid, plus "Upload a picture…" and "Remove picture". A normal prompt, so it works with
/// the mouse, the keyboard (Tab, arrows, Enter, Esc) and the controller.
/// </summary>
public static class AvatarPickerWindow
{
    public static Task<AvatarChoice?> ShowAsync(Window? owner, AppSettings settings, bool canRemove)
    {
        var tcs = new TaskCompletionSource<AvatarChoice?>();
        Window dialog = null!;
        var grid = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
        Button? first = null;
        foreach (var (name, uri) in ProfilePictureStore.DefaultAvatars())
        {
            var bmp = ProfilePictureStore.LoadAsset(uri, 112);
            var capturedUri = uri;
            var b = new Button
            {
                Width = 76, Height = 76, Margin = new Thickness(3), Padding = new Thickness(3), CornerRadius = new CornerRadius(14),
                Content = new Border { CornerRadius = new CornerRadius(11), ClipToBounds = true, Child = new Image { Source = bmp, Stretch = Stretch.UniformToFill } }
            };
            ToolTip.SetTip(b, name);
            b.Click += (_, _) => { tcs.TrySetResult(new AvatarChoice(capturedUri, null, false)); dialog.Close(); };
            first ??= b;
            grid.Children.Add(b);
        }

        var upload = new Button { Content = "Upload a picture…", MinHeight = 46, MinWidth = 170 };
        upload.Click += async (_, _) =>
        {
            var files = await dialog.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose a picture",
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("Pictures") { Patterns = SplashAssetsService.ImageFilePatterns }, FilePickerFileTypes.All }
            });
            if (files.Count == 0)
                return;
            tcs.TrySetResult(new AvatarChoice(null, files[0].Path.LocalPath, false));
            dialog.Close();
        };
        var remove = new Button { Content = "Remove picture", MinHeight = 46, IsVisible = canRemove };
        remove.Click += (_, _) => { tcs.TrySetResult(new AvatarChoice(null, null, true)); dialog.Close(); };
        var cancel = new Button { Content = "Cancel", MinHeight = 46, MinWidth = 110 };
        cancel.Click += (_, _) => dialog.Close();

        if (first is not null)
            first.Tag = "default-focus";
        var card = new Border
        {
            Width = 760,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(18),
            Background = DialogOverlay.CardSurfaceBrush(settings),
            BorderThickness = new Thickness(1.5),
            Child = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = "Change picture", FontSize = 22, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = "Pick one of the built-in pictures, or use a picture of your own.", Opacity = 0.75, FontSize = 13 },
                    new ScrollViewer { Content = grid, MaxHeight = 420, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled },
                    new WrapPanel { Children = { Spaced(upload), Spaced(remove), Spaced(cancel) } }
                }
            }
        };
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
        dialog = DialogOverlay.Create("Change picture", card, settings, null, owner);
        dialog.Closed += (_, _) => tcs.TrySetResult(null);
        dialog.Show();
        return tcs.Task;
    }

    private static Control Spaced(Control c)
    {
        c.Margin = new Thickness(0, 0, 10, 0);
        return c;
    }
}
