using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;

namespace RadialLauncher.App.Views;

/// <summary>
/// "Scan this computer" results: everything that was found, in categories. The person ticks what goes into the menu; each category
/// has Select all / None. Works with mouse, keyboard and controller (it is a DialogOverlay page).
/// </summary>
public static class ScanSuggestionsWindow
{
    public static Task<IReadOnlyList<ScanSuggestion>?> ShowAsync(Window? owner, AppSettings settings, IReadOnlyList<ScanSuggestion> found, int alreadyInMenu)
    {
        var tcs = new TaskCompletionSource<IReadOnlyList<ScanSuggestion>?>();
        Window dialog = null!;
        var add = new Button { MinHeight = 48, MinWidth = 190, Tag = "default-focus", FontWeight = FontWeight.SemiBold };
        var recommended = new Button { Content = "Recommended", MinHeight = 48, MinWidth = 130 };
        var none = new Button { Content = "Select none", MinHeight = 48, MinWidth = 120 };
        var cancel = new Button { Content = "Cancel", MinHeight = 48, MinWidth = 100 };
        var boxes = new List<(ScanSuggestion S, CheckBox Box)>();
        var syncing = false;

        void Refresh() => add.Content = $"Add selected ({found.Count(f => f.Selected)})";

        var list = new StackPanel { Spacing = 4 };
        foreach (var group in found.GroupBy(f => f.Category))
        {
            var items = group.ToList();
            var title = new TextBlock { Text = $"{group.Key}  ({items.Count})", FontSize = 16, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            var all = new Button { Content = "Select all", MinHeight = 38, Margin = new Thickness(8, 0, 6, 0) };
            var clear = new Button { Content = "None", MinHeight = 38 };
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 4), Children = { title, all, clear } };
            list.Children.Add(head);
            var mine = new List<(ScanSuggestion S, CheckBox Box)>();
            foreach (var s in items)
            {
                var box = new CheckBox
                {
                    IsChecked = s.Selected, MinHeight = 38,
                    Content = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 10,
                        Children = { new TextBlock { Text = s.Name, VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = s.Source ?? string.Empty, Opacity = 0.55, FontSize = 11, VerticalAlignment = VerticalAlignment.Center } }
                    }
                };
                var captured = s;
                box.IsCheckedChanged += (_, _) => { if (!syncing) { captured.Selected = box.IsChecked == true; Refresh(); } };
                mine.Add((s, box));
                boxes.Add((s, box));
                list.Children.Add(box);
            }
            void SetAll(bool value)
            {
                syncing = true;
                foreach (var (s, b) in mine) { s.Selected = value; b.IsChecked = value; }
                syncing = false;
                Refresh();
            }
            all.Click += (_, _) => SetAll(true);
            clear.Click += (_, _) => SetAll(false);
        }

        void SetEveryone(Func<ScanSuggestion, bool> pick)
        {
            syncing = true;
            foreach (var (s, b) in boxes) { s.Selected = pick(s); b.IsChecked = s.Selected; }
            syncing = false;
            Refresh();
        }
        recommended.Click += (_, _) => SetEveryone(s => AppCategorizer.SelectedByDefault(s.Category));
        none.Click += (_, _) => SetEveryone(_ => false);
        add.Click += (_, _) => { tcs.TrySetResult(found.Where(f => f.Selected).ToList()); dialog.Close(); };
        cancel.Click += (_, _) => dialog.Close();
        Refresh();

        var summary = found.Count == 0
            ? "Nothing new was found" + (alreadyInMenu > 0 ? $" ({alreadyInMenu} programs are already in your menu)." : ".")
            : $"{found.Count} programs and games found" + (alreadyInMenu > 0 ? $" ({alreadyInMenu} already in your menu are not shown)" : string.Empty) + ". Tick what you want in your menu; each kind gets its own folder.";

        var footer = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var b in found.Count == 0 ? new[] { cancel } : new[] { add, recommended, none, cancel })
        {
            b.Margin = new Thickness(0, 0, 8, 0);
            footer.Children.Add(b);
        }
        if (found.Count == 0)
            cancel.Content = "Close";

        var card = new Border
        {
            Width = 720, Padding = new Thickness(26), CornerRadius = new CornerRadius(22),
            Background = DialogOverlay.CardSurfaceBrush(settings), BorderThickness = new Thickness(1.5),
            Child = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Scan this computer", FontSize = 22, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = summary, FontSize = 13, Opacity = 0.8, TextWrapping = TextWrapping.Wrap },
                    new ScrollViewer { Content = list, MaxHeight = 460, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsVisible = found.Count > 0 },
                    footer
                }
            }
        };
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
        dialog = DialogOverlay.Create("Scan this computer", card, settings, null, owner);
        dialog.Closed += (_, _) => tcs.TrySetResult(null);
        dialog.Show();
        return tcs.Task;
    }
}
