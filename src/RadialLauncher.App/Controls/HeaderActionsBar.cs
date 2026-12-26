using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;

namespace RadialLauncher.App.Controls;

/// <summary>The Task manager, Profile (with the user's picture) and Power buttons, placed next to Manage and Settings in every menu.</summary>
public sealed class HeaderActionsBar : StackPanel
{
    public double ButtonSize { get; set; } = 44;
    public double Radius { get; set; } = 22;
    public double IconSize { get; set; } = 15;
    /// <summary>The Profile button: here for Radial and Dock; every other menu shows it in the top-left corner instead.</summary>
    public bool IncludeProfile { get; set; } = true;

    public HeaderActionsBar()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 8;
        VerticalAlignment = VerticalAlignment.Center;
        AttachedToVisualTree += (_, _) => { HeaderActions.Changed += Rebuild; Rebuild(); };
        DetachedFromVisualTree += (_, _) => HeaderActions.Changed -= Rebuild;
    }

    public Button? ButtonFor(HeaderActionKind kind) => Children.OfType<Button>().FirstOrDefault(b => b.Tag is HeaderActionKind k && k == kind);

    public void Rebuild()
    {
        Children.Clear();
        var settings = HeaderActions.Settings?.Invoke();
        if (settings is null)
        {
            IsVisible = false;
            return;
        }

        var style = HeaderActions.CurrentStyle?.Invoke() ?? settings.MenuStyle;
        foreach (var kind in HeaderActions.All.Where(k => (IncludeProfile || k != HeaderActionKind.Profile) && HeaderActions.Visible(settings, style, k)))
            Children.Add(MakeButton(kind));
        IsVisible = Children.Count > 0;
    }

    private Button MakeButton(HeaderActionKind kind)
    {
        Control content = new PathIcon { Data = BuiltInIcons.GetGeometry(HeaderActions.Icon(kind)), Width = IconSize, Height = IconSize };
        if (kind == HeaderActionKind.Profile && HeaderActions.Avatar?.Invoke() is { } picture)
        {
            content = new Border
            {
                Width = ButtonSize - 10, Height = ButtonSize - 10, CornerRadius = new CornerRadius(ButtonSize),
                ClipToBounds = true, Child = new Image { Source = picture, Stretch = Stretch.UniformToFill }
            };
        }

        var b = new Button
        {
            Content = content,
            MinWidth = ButtonSize,
            MinHeight = ButtonSize,
            CornerRadius = new CornerRadius(Radius),
            Padding = new Thickness(kind == HeaderActionKind.Profile && content is Border ? 4 : 8),
            Tag = kind
        };
        ToolTip.SetTip(b, HeaderActions.Title(kind));
        b.Click += (_, _) => HeaderActions.Invoke?.Invoke(kind);
        return b;
    }
}
