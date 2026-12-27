using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>The tiny menu of an item (Start / F2): Open file location, Close application (while it runs), Change name, Cover art and, for apps and games, Refresh information.</summary>
public static class NodeOptionsMenu
{
    public const string Location = "location", Name = "name", Art = "art", Refresh = "refresh", Close = "close";

    /// <summary>Returns the chosen action, or null on Cancel / Esc / B. A DialogOverlay page: mouse, keyboard and controller.</summary>
    public static Task<string?> ShowAsync(MenuNode node, AppSettings settings, bool running = false)
    {
        var tcs = new TaskCompletionSource<string?>();
        Window dialog = null!;
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = node.Name, FontSize = 18, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });

        // each option has its icon, then its words
        static object Face(string icon, string text)
        {
            var glyph = new Avalonia.Controls.PathIcon { Data = RadialLauncher.App.Controls.BuiltInIcons.GetGeometry(icon), Width = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center };
            // the icon takes the colour of its button's text (white, or black on the focused pill)
            glyph.Bind(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty, new Avalonia.Data.Binding("Foreground") { RelativeSource = new Avalonia.Data.RelativeSource(Avalonia.Data.RelativeSourceMode.FindAncestor) { AncestorType = typeof(Button) } });
            return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { glyph, new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center } } };
        }

        void Add(string text, string result, string icon, bool first = false)
        {
            var b = new Button { Content = Face(icon, text), MinHeight = 52, MinWidth = 300, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(18, 8) };
            Avalonia.Automation.AutomationProperties.SetName(b, text);
            if (first)
                b.Tag = "default-focus";
            b.Click += (_, _) => { tcs.TrySetResult(result); dialog.Close(); };
            stack.Children.Add(b);
        }

        Add("Open file location", Location, "builtin:folder_open", first: true);
        if (running)
            Add("Close application", Close, "ui:close");
        Add("Change name", Name, "builtin:edit");
        Add("Cover art", Art, "builtin:file_image");
        if (node.Type == MenuNodeType.App)
            Add("Refresh game information", Refresh, "ui:refresh");
        var cancel = new Button { Content = Face("ui:arrow_back", "Cancel"), MinHeight = 52, MinWidth = 300, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(18, 8) };
        cancel.Click += (_, _) => dialog.Close();
        stack.Children.Add(cancel);

        var card = new Border
        {
            Width = 360, Padding = new Thickness(24), CornerRadius = new CornerRadius(18),
            Background = DialogOverlay.CardSurfaceBrush(settings), BorderThickness = new Thickness(1.5),
            Child = stack
        };
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
        dialog = DialogOverlay.Create("Item options", card, settings, null);
        dialog.Closed += (_, _) => tcs.TrySetResult(null);
        dialog.Show();
        return tcs.Task;
    }
}
