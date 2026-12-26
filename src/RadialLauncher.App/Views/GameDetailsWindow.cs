using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Views;

/// <summary>"Read more" about a game (API League): facts, description, where to buy and similar games. A DialogOverlay page: mouse, keyboard and controller.</summary>
public static class GameDetailsWindow
{
    public static string Facts(GameDetails d)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(d.ReleaseDate)) parts.Add(d.ReleaseDate!);
        if (!string.IsNullOrWhiteSpace(d.Developer)) parts.Add(d.Developer!);
        if (!string.IsNullOrWhiteSpace(d.Genres)) parts.Add(d.Genres!);
        if (d.RatingPercent is { } r) parts.Add($"{r}% liked" + (d.RatingCount is { } c ? $" ({c:N0})" : ""));
        if (d.PlaytimeMedianHours is { } h && h > 0) parts.Add($"about {h} h to play");
        return string.Join(" · ", parts);
    }

    public static string ShortText(string? text, int max = 1200)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;
        var t = text.Replace("\r", "").Trim();
        return t.Length <= max ? t : t[..max].TrimEnd() + "…";
    }

    /// <summary>Returns the address to open (the game's page, a shop or a similar game), or null when closed.</summary>
    public static Task<string?> ShowAsync(GameDetails d, AppSettings settings)
    {
        var tcs = new TaskCompletionSource<string?>();
        Window dialog = null!;
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(new TextBlock { Text = d.Name, FontSize = 22, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap });
        if (Facts(d) is { Length: > 0 } facts)
            stack.Children.Add(new TextBlock { Text = facts, Opacity = 0.85, TextWrapping = TextWrapping.Wrap });
        var more = new[] { ("Platforms", d.Platforms), ("Themes", d.Themes), ("Modes", d.PlayModes) }.Where(x => !string.IsNullOrWhiteSpace(x.Item2)).Select(x => $"{x.Item1}: {x.Item2}").ToList();
        if (more.Count > 0)
            stack.Children.Add(new TextBlock { Text = string.Join("   ", more), Opacity = 0.7, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        var text = ShortText(string.IsNullOrWhiteSpace(d.Description) ? d.ShortDescription : d.Description);
        if (text.Length > 0)
            stack.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 6) });

        var firstDone = false;
        void Add(string label, string? result)
        {
            var b = new Button { Content = label, MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(16, 6) };
            if (!firstDone)
            {
                b.Tag = "default-focus";
                firstDone = true;
            }

            b.Click += (_, _) => { tcs.TrySetResult(result); dialog.Close(); };
            stack.Children.Add(b);
        }

        void Heading(string t) => stack.Children.Add(new TextBlock { Text = t, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 8, 0, 0) });

        if (!string.IsNullOrWhiteSpace(d.Link))
            Add("Open the full page", d.Link);

        var offers = d.Offers.Where(o => !string.IsNullOrWhiteSpace(o.Url)).ToList();
        if (offers.Count > 0)
        {
            Heading("Where to buy");
            foreach (var o in offers)
                Add($"{(o.Store.Length > 0 ? char.ToUpperInvariant(o.Store[0]) + o.Store[1..] : "Shop")}  {o.Price}" + (o.DiscountPercent > 0 ? $"  -{o.DiscountPercent}%" : ""), o.Url);
        }

        var similar = d.Similar.Where(s => !string.IsNullOrWhiteSpace(s.Link)).ToList();
        if (similar.Count > 0)
        {
            Heading("Similar games");
            foreach (var s in similar)
                Add(s.Name + (string.IsNullOrWhiteSpace(s.Genre) ? "" : "  ·  " + s.Genre) + (s.Year is { } y ? $"  ({y})" : ""), s.Link);
        }

        var close = new Button { Content = "Close", MinHeight = 48, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(16, 6), Margin = new Thickness(0, 8, 0, 0) };
        if (!firstDone)
            close.Tag = "default-focus";
        close.Click += (_, _) => dialog.Close();
        stack.Children.Add(close);

        var card = new Border
        {
            Width = 720, MaxHeight = 760, Padding = new Thickness(26), CornerRadius = new CornerRadius(18),
            Background = DialogOverlay.CardSurfaceBrush(settings), BorderThickness = new Thickness(1.5),
            Child = new ScrollViewer { VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, Content = stack }
        };
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
        dialog = DialogOverlay.Create("Read more", card, settings, null);
        dialog.Closed += (_, _) => tcs.TrySetResult(null);
        dialog.Show();
        return tcs.Task;
    }
}
