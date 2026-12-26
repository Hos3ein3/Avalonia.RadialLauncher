using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.GameArt;

namespace RadialLauncher.App.Views;

/// <summary>What the person picked: a new cover, logo and / or icon (null = keep what is there); <see cref="UseDefaultLogo"/> removes the logo.</summary>
public sealed record ArtworkChoice(SgdbAsset? Cover, SgdbAsset? Logo, SgdbAsset? Icon, bool UseDefaultLogo)
{
    public bool IsEmpty => Cover is null && Logo is null && Icon is null && !UseDefaultLogo;
}

/// <summary>
/// "Cover art": covers, logos and icons from SteamGridDB for one item. Every row ends with a "Load more" button. The logo row starts on
/// "Use default" (no logo), so a logo is only used when the person picks one. A DialogOverlay page: mouse, keyboard and controller.
/// </summary>
public static class ArtworkPickerWindow
{
    private const int Chunk = 12;

    /// <summary>One row of pictures: what was fetched (a page of up to 50 at a time), how much is shown, and the next page to ask for.</summary>
    private sealed class Row
    {
        public SgdbKind Kind;
        public StackPanel Panel = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
        public List<SgdbAsset> Buffer = new();
        public int Shown;
        public int NextPage;
        public bool End;
        public Button? More;
        public double W, H;
    }

    public static Task<ArtworkChoice?> ShowAsync(Window? owner, AppSettings settings, MenuNode node, string apiKey, SteamGridDbClient client)
    {
        var tcs = new TaskCompletionSource<ArtworkChoice?>();
        Window dialog = null!;
        var cts = new CancellationTokenSource();

        SgdbAsset? cover = null, logo = null, icon = null;
        var defaultLogo = string.IsNullOrWhiteSpace(node.LogoPath);       // true = no logo (the default look)
        SgdbGame? current = null;
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.85 };
        var search = new TextBox { Text = node.Name, MinHeight = 44, Watermark = "Game name (A opens the keyboard)", MinWidth = 260 };
        var find = new Button { Content = "Search", MinHeight = 44, MinWidth = 100 };
        var games = new ComboBox { MinHeight = 44, MinWidth = 260, PlaceholderText = "Matching games" };
        var save = new Button { Content = "Save", MinHeight = 48, MinWidth = 120, Tag = "default-focus", FontWeight = FontWeight.SemiBold };
        var cancel = new Button { Content = "Cancel", MinHeight = 48, MinWidth = 110 };

        var coverRow = new Row { Kind = SgdbKind.Cover, W = 100, H = 150 };
        var logoRow = new Row { Kind = SgdbKind.Logo, W = 150, H = 72 };
        var iconRow = new Row { Kind = SgdbKind.Icon, W = 72, H = 72 };
        Button? useDefault = null;

        IBrush Edge(bool selected) => selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(70, 160, 170, 185));
        IBrush Fill() => new SolidColorBrush(Color.FromArgb(40, 120, 130, 150));

        void Mark(Row row, Button chosen)
        {
            foreach (var b in row.Panel.Children.OfType<Button>().Where(b => !ReferenceEquals(b, row.More)))
                b.BorderBrush = Edge(ReferenceEquals(b, chosen));
        }

        void Choose(Row row, SgdbAsset asset, Button button)
        {
            switch (row.Kind)
            {
                case SgdbKind.Cover: cover = asset; break;
                case SgdbKind.Icon: icon = asset; break;
                default: logo = asset; defaultLogo = false; break;
            }

            Mark(row, button);
            if (row.Kind == SgdbKind.Logo && useDefault is not null)
                useDefault.BorderBrush = Edge(false);
        }

        Button AddThumb(Row row, SgdbAsset a)
        {
            var image = new Image { Stretch = Stretch.Uniform };
            var b = new Button { Width = row.W, Height = row.H, Padding = new Thickness(3), Content = image, Background = Fill(), BorderThickness = new Thickness(3), BorderBrush = Edge(false) };
            b.Click += (_, _) => Choose(row, a, b);
            var at = row.Panel.Children.IndexOf(row.More!);
            row.Panel.Children.Insert(at < 0 ? row.Panel.Children.Count : at, b);
            _ = LoadThumbAsync(client, a.ThumbUrl, image, cts.Token);
            return b;
        }

        // shows the next few pictures; asks SteamGridDB for the next page when what was fetched is used up
        async Task ShowMoreAsync(Row row, SgdbGame game, bool focusNew = false)
        {
            if (row.Shown >= row.Buffer.Count && !row.End)
            {
                var page = await client.AssetsAsync(apiKey, game.Id, row.Kind, 50, cts.Token, row.NextPage);
                row.NextPage++;
                if (page.Count < 50)
                    row.End = true;                    // SteamGridDB pages hold 50: a shorter one is the last
                row.Buffer.AddRange(page.Where(p => row.Buffer.All(x => x.Id != p.Id)));
            }

            Button? firstNew = null;
            var upTo = Math.Min(row.Buffer.Count, row.Shown + Chunk);
            for (; row.Shown < upTo; row.Shown++)
            {
                var added = AddThumb(row, row.Buffer[row.Shown]);
                firstNew ??= added;
            }
            if (row.More is not null)
                row.More.IsVisible = !(row.End && row.Shown >= row.Buffer.Count);
            if (focusNew)
                firstNew?.Focus(NavigationMethod.Directional);
        }

        void ResetRow(Row row, SgdbGame game, string label)
        {
            row.Panel.Children.Clear();
            row.Buffer.Clear();
            row.Shown = 0;
            row.NextPage = 0;
            row.End = false;
            if (row.Kind == SgdbKind.Logo)
            {
                useDefault = new Button
                {
                    Width = 150, Height = 72, Padding = new Thickness(6), BorderThickness = new Thickness(3),
                    Content = new TextBlock { Text = "Use default\n(no logo)", TextAlignment = TextAlignment.Center, FontSize = 13, VerticalAlignment = VerticalAlignment.Center },
                    BorderBrush = Edge(defaultLogo && logo is null), Background = Fill()
                };
                useDefault.Click += (_, _) =>
                {
                    defaultLogo = true;
                    logo = null;
                    Mark(row, useDefault);
                };
                row.Panel.Children.Add(useDefault);
            }

            var more = new Button { Content = "Load more", Height = row.H, MinWidth = 110, Padding = new Thickness(12, 0), BorderThickness = new Thickness(2), IsVisible = false };
            row.More = more;
            more.Click += async (_, _) =>
            {
                more.IsEnabled = false;
                status.Text = $"Loading more {label}…";
                try { await ShowMoreAsync(row, game, focusNew: true); status.Text = string.Empty; }
                catch (OperationCanceledException) { }
                catch (Exception ex) { status.Text = "SteamGridDB could not be reached: " + ex.Message; }
                finally { more.IsEnabled = true; }
            };
            row.Panel.Children.Add(more);
        }

        async Task LoadAssetsAsync(SgdbGame game)
        {
            current = game;
            status.Text = $"Loading pictures for “{game.Name}”…";
            try
            {
                foreach (var (row, label) in new[] { (coverRow, "covers"), (logoRow, "logos"), (iconRow, "icons") })
                {
                    ResetRow(row, game, label);
                    await ShowMoreAsync(row, game);
                }

                var total = coverRow.Buffer.Count + logoRow.Buffer.Count + iconRow.Buffer.Count;
                status.Text = total == 0
                    ? $"SteamGridDB has no pictures for “{game.Name}”. Try another name."
                    : "Pick what you like, then Save. “Load more” shows further pictures. Nothing changes until you pick it.";
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                status.Text = "SteamGridDB could not be reached: " + ex.Message;
            }
        }

        async Task SearchAsync()
        {
            status.Text = "Searching…";
            try
            {
                var list = new List<SgdbGame>();
                if (ProtonDbCache.SteamAppIdOf(node) is { } sid && await client.BySteamIdAsync(apiKey, sid, cts.Token) is { } exact)
                    list.Add(exact);
                list.AddRange((await client.SearchAsync(apiKey, search.Text ?? node.Name, cts.Token)).Where(g => list.All(x => x.Id != g.Id)));
                games.ItemsSource = list;
                if (list.Count == 0)
                {
                    status.Text = "No game with that name on SteamGridDB.";
                    return;
                }

                games.SelectedIndex = 0;                      // loads its pictures
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                status.Text = "SteamGridDB could not be reached: " + ex.Message;
            }
        }

        games.DisplayMemberBinding = new Avalonia.Data.Binding(nameof(SgdbGame.Name));
        games.SelectionChanged += async (_, _) =>
        {
            if (games.SelectedItem is SgdbGame g && !ReferenceEquals(g, current))
                await LoadAssetsAsync(g);
        };
        find.Click += async (_, _) => await SearchAsync();
        save.Click += (_, _) =>
        {
            var choice = new ArtworkChoice(cover, logo, icon, defaultLogo && logo is null && !string.IsNullOrWhiteSpace(node.LogoPath));
            tcs.TrySetResult(choice.IsEmpty ? null : choice);
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();

        Control Section(string title, string hint, Row row) => new StackPanel
        {
            Spacing = 4,
            Children =
            {
                new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 14 },
                new TextBlock { Text = hint, FontSize = 11, Opacity = 0.65 },
                new ScrollViewer { Content = row.Panel, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled }
            }
        };

        var body = string.IsNullOrWhiteSpace(apiKey)
            ? (Control)new TextBlock { Text = "Pictures come from SteamGridDB. Add your free SteamGridDB API key first: Settings → Game Settings → SteamGridDB API key.", TextWrapping = TextWrapping.Wrap, FontSize = 14 }
            : new StackPanel
            {
                Spacing = 10,
                Children =
                {
                    new WrapPanel { Children = { search, find, games } },
                    Section("Cover", "The big picture of the tile", coverRow),
                    Section("Logo", "Shown instead of the name. Leave on “Use default” to keep the name.", logoRow),
                    Section("Icon", "The small picture", iconRow),
                    status
                }
            };

        foreach (var b in new Control[] { search, find, games })
            b.Margin = new Thickness(0, 0, 8, 6);
        var footer = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var b in string.IsNullOrWhiteSpace(apiKey) ? new[] { cancel } : new[] { save, cancel })
        {
            b.Margin = new Thickness(0, 0, 8, 0);
            footer.Children.Add(b);
        }

        if (string.IsNullOrWhiteSpace(apiKey))
            cancel.Content = "Close";

        var card = new Border
        {
            Width = 900, Padding = new Thickness(26), CornerRadius = new CornerRadius(22),
            Background = DialogOverlay.CardSurfaceBrush(settings), BorderThickness = new Thickness(1.5),
            Child = new StackPanel
            {
                Spacing = 12,
                Children = { new TextBlock { Text = $"Cover art — {node.Name}", FontSize = 22, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }, body, footer }
            }
        };
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
        dialog = DialogOverlay.Create("Cover art", card, settings, null, owner);
        dialog.Closed += (_, _) => { cts.Cancel(); tcs.TrySetResult(null); };
        dialog.Show();
        if (!string.IsNullOrWhiteSpace(apiKey))
            _ = SearchAsync();
        return tcs.Task;
    }

    private static async Task LoadThumbAsync(SteamGridDbClient client, string url, Image target, CancellationToken ct)
    {
        try
        {
            var bytes = await client.DownloadAsync(url, ct);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                using var ms = new MemoryStream(bytes);
                target.Source = new Bitmap(ms);
            });
        }
        catch { }
    }
}
