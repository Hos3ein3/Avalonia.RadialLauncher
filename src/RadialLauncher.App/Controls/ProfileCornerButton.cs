using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;

namespace RadialLauncher.App.Controls;

/// <summary>The current user's picture in the top-left corner of a menu; choosing it opens the profile switch page.</summary>
public sealed class ProfileCornerButton : Button
{
    public double ButtonSize { get; set; } = 44;

    public ProfileCornerButton()
    {
        VerticalAlignment = VerticalAlignment.Center;
        AttachedToVisualTree += (_, _) => { HeaderActions.Changed += Rebuild; Rebuild(); };
        DetachedFromVisualTree += (_, _) => HeaderActions.Changed -= Rebuild;
        Click += (_, _) => HeaderActions.Invoke?.Invoke(HeaderActionKind.Profile);
        ToolTip.SetTip(this, HeaderActions.Title(HeaderActionKind.Profile));
    }

    public void Rebuild()
    {
        var settings = HeaderActions.Settings?.Invoke();
        var style = HeaderActions.CurrentStyle?.Invoke() ?? settings?.MenuStyle ?? RadialLauncher.Core.Models.MenuStyleMode.Auto;
        IsVisible = settings is not null && HeaderActions.Visible(settings, style, HeaderActionKind.Profile);
        MinWidth = MinHeight = ButtonSize;
        CornerRadius = new CornerRadius(14);
        Padding = new Thickness(4, 3);
        Control face = HeaderActions.Avatar?.Invoke() is { } picture
            ? new Border { Width = ButtonSize - 6, Height = ButtonSize - 6, CornerRadius = new CornerRadius(ButtonSize), ClipToBounds = true, Child = new Image { Source = picture, Stretch = Stretch.UniformToFill }, HorizontalAlignment = HorizontalAlignment.Center }
            : new PathIcon { Data = BuiltInIcons.GetGeometry("builtin:user"), Width = ButtonSize * 0.5, Height = ButtonSize * 0.5, Margin = new Thickness(0, 5), HorizontalAlignment = HorizontalAlignment.Center };
        // the name of the profile sits under its picture
        Content = new StackPanel
        {
            Spacing = 2,
            Children =
            {
                face,
                new TextBlock { Text = HeaderActions.UserName?.Invoke() ?? string.Empty, FontSize = 11, MaxWidth = 96, TextTrimming = TextTrimming.CharacterEllipsis, HorizontalAlignment = HorizontalAlignment.Center }
            }
        };
        MinHeight = ButtonSize;
        VerticalAlignment = VerticalAlignment.Top;
    }
}
