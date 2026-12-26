using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Views;

/// <summary>The tiny menu of an item (Start / F2): Open file location, Change name, Cover art and, for apps and games, Refresh information.</summary>
public static class NodeOptionsMenu
{
    public const string Location = "location", Name = "name", Art = "art", Refresh = "refresh";

    /// <summary>Returns the chosen action, or null on Cancel / Esc / B. A DialogOverlay page: mouse, keyboard and controller.</summary>
    public static Task<string?> ShowAsync(MenuNode node, AppSettings settings)
    {
        var tcs = new TaskCompletionSource<string?>();
        Window dialog = null!;
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = node.Name, FontSize = 18, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });

        void Add(string text, string result, bool first = false)
        {
            var b = new Button { Content = text, MinHeight = 52, MinWidth = 300, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(18, 8) };
            if (first)
                b.Tag = "default-focus";
            b.Click += (_, _) => { tcs.TrySetResult(result); dialog.Close(); };
            stack.Children.Add(b);
        }

        Add("Open file location", Location, first: true);
        Add("Change name", Name);
        Add("Cover art", Art);
        if (node.Type == MenuNodeType.App)
            Add("Refresh game information", Refresh);
        var cancel = new Button { Content = "Cancel", MinHeight = 52, MinWidth = 300, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(18, 8) };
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
