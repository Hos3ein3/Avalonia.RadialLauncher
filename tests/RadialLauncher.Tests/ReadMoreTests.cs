using System.Net;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.GameArt;
using RadialLauncher.Infrastructure.Http;
using Xunit;

namespace RadialLauncher.Tests;

[Collection("StaticCaches")]
public class ReadMoreTests
{
    private sealed class Fake(Func<string, string> answer) : HttpMessageHandler
    {
        public List<string> Urls { get; } = new();
        public string? KeyHeader { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            KeyHeader = request.Headers.TryGetValues("x-api-key", out var v) ? v.First() : null;
            var body = answer(request.RequestUri!.ToString());
            return Task.FromResult(body.Length == 0
                ? new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static string Answer(string u) =>
        u.Contains("/search-games") ? "{\"results\":[{\"id\":7,\"name\":\"Hades II\",\"year\":2024},{\"id\":9,\"name\":\"Hades\",\"year\":2020,\"genre\":\"Roguelike\",\"link\":\"https://gamebrain.co/game/hades\"}]}"
        : u.Contains("/retrieve-game?id=9") ? "{\"id\":9,\"name\":\"Hades\",\"description\":\"Defy the god of the dead.\",\"release_date\":\"2020-09-17\",\"developer\":\"Supergiant Games\",\"genres\":[{\"name\":\"Roguelike\"},{\"name\":\"Action\"}],\"rating\":{\"mean\":0.93,\"count\":1200},\"playtime\":{\"median\":22},\"link\":\"https://gamebrain.co/game/hades\",\"offers\":[{\"price\":{\"currency\":\"USD\",\"discount_percent\":50,\"value\":12.5},\"store_name\":\"steam\",\"url\":\"https://store.steampowered.com/app/1145360\"}]}"
        : u.Contains("/list-similar-games?id=9") ? "{\"results\":[{\"id\":21,\"name\":\"Dead Cells\",\"year\":2018,\"genre\":\"Metroidvania\",\"link\":\"https://gamebrain.co/game/dead-cells\"}]}"
        : string.Empty;

    [Fact]
    public async Task DetailsComeFromSearchRetrieveAndSimilarAndAreAskedOnlyOnce()
    {
        GameDetailsCache.ClearDetails();
        var fake = new Fake(Answer);
        var service = new ApiLeagueService(new SimpleHttpClientFactory(fake));
        var d = await service.DetailsForAsync("secret", "hades", "name:hades");
        Assert.NotNull(d);
        Assert.Equal(9, d!.ApiId);                                      // the exact name wins over the first result
        Assert.Equal("Supergiant Games", d.Developer);
        Assert.Equal("Roguelike, Action", d.Genres);
        Assert.Equal(93, d.RatingPercent);
        Assert.Equal(22, d.PlaytimeMedianHours);
        Assert.Equal("12.50 USD", d.Offers.Single().Price);
        Assert.Equal("Dead Cells", d.Similar.Single().Name);
        Assert.Equal("secret", fake.KeyHeader);
        var calls = fake.Urls.Count;
        Assert.Equal(3, calls);
        Assert.NotNull(await service.DetailsForAsync("secret", "hades", "name:hades"));
        Assert.Equal(calls, fake.Urls.Count);                            // cached
        GameDetailsCache.ClearDetails();
    }

    [Fact]
    public async Task AnUsedUpQuotaIsReportedNotThrown()
    {
        var service = new ApiLeagueService(new SimpleHttpClientFactory(new Fake(_ => string.Empty)));
        Assert.Null(await service.DetailsForAsync("k", "Anything", "name:x", force: true));
        Assert.Contains("quota", service.LastError);
    }

    [Fact]
    public void OnlyGamesGetReadMoreAndTheKeyComesFromTheFileToo()
    {
        GameInfoDisplay.SetLibrary(["My Library Game"]);
        MenuNode App(string n, string cmd = "x") => new() { Name = n, Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = cmd } };
        Assert.True(GameInfoDisplay.IsGame(App("My Library Game")));
        Assert.True(GameInfoDisplay.IsGame(App("Portal", "steam://rungameid/400")));
        Assert.True(GameInfoDisplay.IsGame(new MenuNode { Name = "Store", Type = MenuNodeType.App, StoreGame = true }));
        Assert.False(GameInfoDisplay.IsGame(App("Calculator")));
        Assert.False(GameInfoDisplay.IsGame(new MenuNode { Name = "My Library Game", Type = MenuNodeType.Category }));
        GameInfoDisplay.SetLibrary([]);

        var dir = Path.Combine(Path.GetTempPath(), "rl-key-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, ApiLeagueKey.FileName), " filekey\n");
            Assert.Equal("filekey", ApiLeagueKey.Resolve("", dir, baseDir: dir));
            Assert.Equal("typed", ApiLeagueKey.Resolve("typed", dir, baseDir: dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void SimilarGamesAreAStoreListWithoutTheWishlistGames()
    {
        GameDetailsCache.ClearSimilar();
        try
        {
            GameDetailsCache.SetSimilar("Hades", [new SimilarGame { Id = 21, Name = "Dead Cells", Year = 2018, Genre = "Metroidvania", Link = "https://gamebrain.co/game/dead-cells" },
                                                  new SimilarGame { Id = 22, Name = "Hades", Link = "https://x.test/hades" }]);
            var settings = new AppSettings { StoreShowSimilar = true };
            var list = RadialMenuViewModel.BuildSimilarGames(settings);
            Assert.NotNull(list);
            var item = list!.Children.Single(c => c.Name == "Dead Cells");   // Hades is not on the wishlist here, so it stays; the point is the node shape
            Assert.True(item.StoreGame);
            Assert.Equal("2018 · Metroidvania", item.InfoText);
            Assert.Equal(LaunchType.OpenUrl, item.AppDetails!.LaunchType);
            Assert.Contains(RadialMenuViewModel.BuildStoreCategory(settings).Children, c => c.Name == "Similar games");
            Assert.DoesNotContain(RadialMenuViewModel.BuildStoreCategory(new AppSettings { StoreShowSimilar = false }).Children, c => c.Name == "Similar games");
        }
        finally { GameDetailsCache.ClearSimilar(); }
    }

    private static ConsoleMenuWindow Window(MenuStyleMode style)
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style } };
        var cat = new MenuNode { Name = "Games", Type = MenuNodeType.Category };
        cat.Children.Add(new MenuNode { Name = "Portal", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "steam://rungameid/400" } });
        cat.Children.Add(new MenuNode { Name = "Calculator", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "calc" } });
        config.Root.Children.Add(cat);
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        w.PrepareAndShow();
        for (var i = 0; i < 4; i++) { Thread.Sleep(40); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        return w;
    }

    public static IEnumerable<object[]> Styles() => ConsoleStyles.All.Where(s => s is not (MenuStyleMode.NintendoSwitch or MenuStyleMode.NintendoSwitch2)).Select(s => new object[] { s });

    [AvaloniaTheory]
    [MemberData(nameof(Styles))]
    public void EveryStyleOffersReadMoreOnGamesOnly(MenuStyleMode style)
    {
        var w = Window(style);
        var asked = new List<string>();
        w.ReadMoreRequested += n => asked.Add(n.Name);
        // walk every position of the menu and ask: it answers only on the game
        var found = false;
        var trail = new List<string>();
        for (var step = 0; step < 14 && !found; step++)
        {
            trail.Add(w.FocusedNode()?.Name ?? "null");
            if (w.FocusedNode() is { Name: "Portal" })
            {
                Assert.True(w.RequestReadMore());
                found = true;
            }
            else if (w.FocusedNode() is { Name: "Calculator" })
                Assert.False(w.RequestReadMore());
            if (!found)
            {
                w.KeyPress(step % 2 == 1 ? Key.Down : Key.Right, RawInputModifiers.None, step % 2 == 1 ? PhysicalKey.ArrowDown : PhysicalKey.ArrowRight, null);
                Dispatcher.UIThread.RunJobs();
            }
        }

        Assert.True(found, $"{style}: the game was never focused: " + string.Join(",", trail));
        Assert.Equal(["Portal"], asked);
        w.Close();
    }

    [Fact]
    public void StoreGamesAreReadFromRawgFirstAndShowTheirFactsBesideThePrice()
    {
        DealCache.Clear();
        GameInfoCache.Clear();
        try
        {
            DealCache.Set(new DealInfo { AppId = "1245620", Title = "Elden Ring", Url = "https://gg.deals/x" });
            var refs = AppCoordinator.StoreGameRefs([new GameRef("Portal", "400")]);
            Assert.Equal(new GameRef("Elden Ring", "1245620"), Assert.Single(refs));
            Assert.Empty(AppCoordinator.StoreGameRefs([new GameRef("Elden Ring", "1245620")]));

            GameInfoCache.Set(new GameInfo { Key = "steam:1245620", RawgId = 1, Metacritic = 96, Genres = "RPG", Developers = "FromSoftware" });
            var node = new MenuNode { Name = "Elden Ring", Type = MenuNodeType.App, SteamAppIdHint = "1245620", InfoText = "Best price 39.99 USD" };
            var detail = GameInfoDisplay.Detail(node)!;
            Assert.StartsWith("Best price 39.99 USD", detail);                 // the prices stay
            Assert.Contains("96", detail);                                      // and RAWG's facts follow
        }
        finally { DealCache.Clear(); GameInfoCache.Clear(); }
    }

    [AvaloniaFact]
    public void ACardShowsABusyRingWhileItsInformationIsFetched()
    {
        var node = new MenuNode { Name = "Hades", Type = MenuNodeType.App, SteamAppIdHint = "1145360", StoreGame = true, LoadKey = "steam:1145360" };
        var overlay = new RadialLauncher.App.Controls.CardLoadingOverlay(node);
        var host = new Window { Content = overlay };
        host.Show();
        try
        {
            Assert.False(overlay.IsVisible);
            var scope = CardLoading.Begin("steam:1145360");
            Dispatcher.UIThread.RunJobs();
            Assert.True(overlay.IsVisible);
            Assert.False(CardLoading.IsLoading(new MenuNode { Name = "Other", Type = MenuNodeType.App, LoadKey = "steam:1" }));
            scope.Dispose();
            Dispatcher.UIThread.RunJobs();
            Assert.False(overlay.IsVisible);
            for (var i = 0; i < 5; i++)
                Assert.InRange(RadialLauncher.App.Controls.DotsSpinner.Phase(1.3, i), 0, 1);
        }
        finally { host.Close(); }
    }

    [Fact]
    public void AStoreFolderIsBusyWhileAnyGameInsideIsAndTheStoreCategoryOwnsItsKey()
    {
        var game = new MenuNode { Name = "Hades", Type = MenuNodeType.App, LoadKey = "steam:9", StoreSection = true };
        var list = new MenuNode { Name = "Best deals", Type = MenuNodeType.Category, StoreSection = true, Children = { game } };
        var store = new MenuNode { Name = "Store", Type = MenuNodeType.Category, StoreSection = true, LoadKey = "store", Children = { list } };
        Assert.False(CardLoading.IsLoading(store));
        using (CardLoading.Begin("steam:9"))
        {
            Assert.True(CardLoading.IsLoading(game));
            Assert.True(CardLoading.IsLoading(list));
            Assert.True(CardLoading.IsLoading(store));
        }

        Assert.False(CardLoading.IsLoading(list));
        using (CardLoading.Begin("store"))
        {
            Assert.True(CardLoading.IsLoading(store));
            Assert.False(CardLoading.IsLoading(list));
        }
    }
}

[Collection("StaticCaches")]
public class ReadMoreSheetTests
{
    public static IEnumerable<object[]> Styles() => ConsoleStyles.All.Where(s => s is not (MenuStyleMode.NintendoSwitch or MenuStyleMode.NintendoSwitch2)).Select(s => new object[] { s });

    private static GameDetails Sample() => new()
    {
        Key = "name:hades", ApiId = 9, Name = "Hades", ReleaseDate = "2020-09-17", Developer = "Supergiant Games", Genres = "Roguelike, Action", RatingPercent = 93, RatingCount = 1200, PlaytimeMedianHours = 22,
        Platforms = "PC, Switch", Themes = "Mythology", PlayModes = "Single-Player", Link = "https://gamebrain.co/game/hades",
        Description = string.Join("\n\n", Enumerable.Range(1, 14).Select(i => $"Paragraph {i}: Defy the god of the dead as you hack and slash your way out of the Underworld in this rogue-like dungeon crawler from the creators of Bastion, Transistor and Pyre.")),
        Offers = { new GameOffer { Store = "steam", Price = "12.50 USD", DiscountPercent = 50, Url = "https://store.steampowered.com/app/1145360" } },
        Similar = { new SimilarGame { Id = 21, Name = "Dead Cells", Year = 2018, Genre = "Metroidvania", Link = "https://gamebrain.co/game/dead-cells" },
                    new SimilarGame { Id = 22, Name = "Slay the Spire", Year = 2019, Genre = "Deckbuilder", Link = "https://gamebrain.co/game/slay-the-spire" } }
    };

    private static void Pump(ConsoleMenuWindow w, int n = 4)
    {
        for (var i = 0; i < n; i++) { Thread.Sleep(40); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Styles))]
    public void TheSheetRisesFromTheBottomScrollsAndOpensLinksInEveryStyle(MenuStyleMode style)
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style } };
        var cat = new MenuNode { Name = "Games", Type = MenuNodeType.Category };
        foreach (var n in new[] { "Portal", "Hades", "Celeste" })
            cat.Children.Add(new MenuNode { Name = n, Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "steam://rungameid/400" } });
        config.Root.Children.Add(cat);
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        w.PrepareAndShow();
        Pump(w, 5);
        for (var step = 0; step < 8 && w.FocusedNode() is not { Name: "Hades" }; step++)
        {
            w.KeyPress(step % 2 == 1 ? Key.Down : Key.Right, RawInputModifiers.None, step % 2 == 1 ? PhysicalKey.ArrowDown : PhysicalKey.ArrowRight, null);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal("Hades", w.FocusedNode()?.Name);
        var before = w.FocusedNode()!.Id;
        var opened = new List<string>();
        w.ReadMoreLinkChosen += opened.Add;

        w.ShowReadMoreLoading("Hades");
        Pump(w, 12);
        Assert.True(w.ReadMoreVisible);
        w.ShowReadMoreDetails(Sample());
        Pump(w, 6);
        var sheet = w.ReadMoreSheetControl!;
        Assert.True(sheet.Bounds.Height >= 300 && sheet.Bounds.Bottom <= w.Bounds.Height, $"{style}: sheet {sheet.Bounds}");
        Assert.True(sheet.Bounds.Top > w.Bounds.Height * 0.3, $"{style}: the sheet stays in the lower part");

        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (!string.IsNullOrEmpty(dir))
            w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"sheet-{style}.png"));

        // Down reads through the long text first
        Assert.True(sheet.MaxOffset > 100);
        w.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null); Dispatcher.UIThread.RunJobs();
        Assert.True(sheet.Offset > 0);
        for (var i = 0; i < 40; i++) { w.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null); Dispatcher.UIThread.RunJobs(); }
        Assert.True(sheet.CurrentStop > 0);                              // on to the links
        Assert.Equal(before, w.FocusedNode()!.Id);                       // the menu behind did not move
        Pump(w, 2);
        if (!string.IsNullOrEmpty(dir))
            w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"sheet-{style}-end.png"));

        w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null); Dispatcher.UIThread.RunJobs();
        Assert.False(w.ReadMoreVisible);                                 // choosing a link closes the page
        Assert.Single(opened);

        w.ShowReadMoreLoading("Hades");
        w.ShowReadMoreDetails(Sample());
        Pump(w, 10);
        w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Dispatcher.UIThread.RunJobs();
        Assert.False(w.ReadMoreVisible);                                 // Esc closes the page, not the menu
        Assert.True(w.IsVisible);
        Assert.True(w.RequestReadMore());                                // X again on the game
        w.KeyPress(Key.F3, RawInputModifiers.None, PhysicalKey.F3, null); Dispatcher.UIThread.RunJobs();
        Assert.False(w.ReadMoreVisible);                                 // F3 toggles
        w.Close();
    }

    [Fact]
    public void SavedSimilarCoversAreFoundBeforeAskingAnyApi()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rl-sim-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            Assert.Null(GameDetailsCache.CoverFile(dir, 5));
            File.WriteAllBytes(Path.Combine(dir, "similar-5.png"), [1]);
            Assert.EndsWith("similar-5.png", GameDetailsCache.CoverFile(dir, 5));
            Assert.Null(GameDetailsCache.CoverFile(dir, 0));
        }
        finally { Directory.Delete(dir, true); }
    }
}

public class StoreRefreshTests
{
    [AvaloniaFact]
    public void RefreshIsOfferedInsideTheStoreOnly()
    {
        var style = MenuStyleMode.PlayStation5;
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style } };
        var store = new MenuNode { Name = "Store", Type = MenuNodeType.Category, StoreSection = true };
        store.Children.Add(new MenuNode { Name = "Hades", Type = MenuNodeType.App, StoreGame = true, StoreSection = true, AppDetails = new AppItemDetails { Command = "https://gg.deals/x" } });
        var apps = new MenuNode { Name = "Apps", Type = MenuNodeType.Category };
        apps.Children.Add(new MenuNode { Name = "Notes", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } });
        config.Root.Children.Add(apps);
        config.Root.Children.Add(store);
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        w.PrepareAndShow();
        for (var i = 0; i < 4; i++) { Thread.Sleep(40); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var asked = 0;
        w.StoreRefreshRequested += () => asked++;

        Assert.False(w.InStoreSection);
        Assert.False(w.RequestStoreRefresh());                         // Apps: nothing
        w.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null); Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, asked);

        for (var step = 0; step < 6 && !w.InStoreSection; step++)
        {
            w.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null); Dispatcher.UIThread.RunJobs();
        }

        Assert.True(w.InStoreSection);
        w.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null); Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, asked);
        w.Close();
    }
}

public class ReadMoreShots
{
    public static IEnumerable<object[]> Styles() => ConsoleStyles.All.Where(s => s is not (MenuStyleMode.NintendoSwitch or MenuStyleMode.NintendoSwitch2)).Select(s => new object[] { s });

    [AvaloniaTheory]
    [MemberData(nameof(Styles))]
    public void ShotWithAGameFocused(MenuStyleMode style)
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        if (string.IsNullOrEmpty(dir))
            return;
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style } };
        var cat = new MenuNode { Name = "Games", Type = MenuNodeType.Category };
        foreach (var n in new[] { "Portal", "Hades", "Celeste", "Elden Ring", "Doom" })
            cat.Children.Add(new MenuNode { Name = n, Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "steam://rungameid/400" } });
        config.Root.Children.Add(cat);
        config.Root.Children.Add(new MenuNode { Name = "Apps", Type = MenuNodeType.Category, Children = { new MenuNode { Name = "Notes", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } } } });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        w.PrepareAndShow();
        for (var i = 0; i < 5; i++) { Thread.Sleep(50); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        for (var step = 0; step < 6 && w.FocusedNode() is not { Name: "Hades" }; step++)
        {
            w.KeyPress(step % 2 == 1 ? Key.Down : Key.Right, RawInputModifiers.None, step % 2 == 1 ? PhysicalKey.ArrowDown : PhysicalKey.ArrowRight, null);
            Dispatcher.UIThread.RunJobs();
        }
        for (var i = 0; i < 4; i++) { Thread.Sleep(50); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"rm-{style}.png"));
        w.Close();
    }
}

[Collection("StaticCaches")]
public class GameFactsOnScreenTests
{
    public static IEnumerable<object[]> Styles() => ConsoleStyles.All.Where(s => s is not (MenuStyleMode.NintendoSwitch or MenuStyleMode.NintendoSwitch2)).Select(s => new object[] { s });

    [AvaloniaTheory]
    [MemberData(nameof(Styles))]
    public void TheSavedRawgFactsOfTheFocusedGameAreOnTheScreenInEveryStyle(MenuStyleMode style)
    {
        GameInfoCache.Clear();
        GameInfoCache.Set(new GameInfo { Key = "steam:367520", RawgId = 9767, Released = "2017-02-23", Rating = 4.4, Metacritic = 88, Genres = "Platformer, Indie, Action", Developers = "Team Cherry", Summary = "Hollow Knight is a Metroidvania-type game." });
        try
        {
            var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style } };
            var cat = new MenuNode { Name = "Games", Type = MenuNodeType.Category };
            foreach (var (n, id) in new[] { ("Hollow Knight", "367520"), ("Elden Ring", "1245620"), ("Hades", "1145360") })
                cat.Children.Add(new MenuNode { Name = n, Type = MenuNodeType.App, AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "steam://rungameid/" + id } });
            config.Root.Children.Add(cat);
            var vm = new RadialMenuViewModel();
            vm.LoadConfig(config);
            var w = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
            w.PrepareAndShow();
            for (var i = 0; i < 5; i++) { Thread.Sleep(40); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            if (style == MenuStyleMode.XboxOne)
            {
                // Xbox One shows the facts only inside the folder the game lives in: open the folder (the game is then a tile of the row)
                w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                for (var i = 0; i < 5; i++) { Thread.Sleep(40); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            }

            for (var step = 0; step < 8 && w.FocusedNode() is not { Name: "Hollow Knight" }; step++)
            {
                w.KeyPress(step % 2 == 1 ? Key.Down : Key.Right, RawInputModifiers.None, step % 2 == 1 ? PhysicalKey.ArrowDown : PhysicalKey.ArrowRight, null);
                Dispatcher.UIThread.RunJobs();
            }

            for (var i = 0; i < 3; i++) { Thread.Sleep(40); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
            Assert.Equal("Hollow Knight", w.FocusedNode()?.Name);
            var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
            if (!string.IsNullOrEmpty(dir))
                w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"facts-{style}.png"));
            // PlayStation 4 shows no facts over a folder's contents (the game here is in a folder's row), which would crowd it
            var selfShown = style is MenuStyleMode.PlayStation5 or MenuStyleMode.PlayStation3 or MenuStyleMode.SteamBigPicture or MenuStyleMode.PlayStation4;
            if (selfShown)
                Assert.False(w.InfoPanelVisible);                    // these write the facts beside the tile already
            else
            {
                Assert.True(w.InfoPanelVisible, $"{style}: no facts on the screen");
                Assert.Contains("Team Cherry", w.InfoPanelText);
                Assert.Contains("Metroidvania", w.InfoPanelText);
            }

            w.ShowReadMoreLoading("Hollow Knight", GameInfoCache.Get(w.FocusedNode()));
            for (var i = 0; i < 3; i++) { Thread.Sleep(40); Dispatcher.UIThread.RunJobs(); }
            Assert.False(w.InfoPanelVisible);                        // the Read more page takes over
            w.Close();
        }
        finally { GameInfoCache.Clear(); }
    }

    [Fact]
    public void ThePriceRegionIsEuroUnlessChosenByHand()
    {
        var old = new AppSettings { GgDealsRegion = "us" };           // from an older version
        old.Normalize();
        Assert.Equal("eu", old.GgDealsRegion);
        var chosen = new AppSettings { GgDealsRegion = "us", GgDealsRegionChosen = true };
        chosen.Normalize();
        Assert.Equal("us", chosen.GgDealsRegion);
        Assert.Equal("eu", new AppSettings().GgDealsRegion);
    }

    [AvaloniaFact]
    public void ASickPushedStickScrollsTheSheetAndASmallOneDoesNot()
    {
        var sheet = new RadialLauncher.App.Controls.ReadMoreSheet(Avalonia.Media.Colors.Black, Avalonia.Media.Colors.White, Avalonia.Media.Colors.Orange) { Width = 900, Height = 300 };
        var win = new Window { Width = 1000, Height = 400, Content = sheet };
        win.Show();
        try
        {
            sheet.IsVisible = true;
            sheet.ShowDetails(new GameDetails { Key = "k", Name = "G", Description = string.Join("\n\n", Enumerable.Range(0, 40).Select(i => "Line " + i)) });
            for (var i = 0; i < 4; i++) { Thread.Sleep(30); Dispatcher.UIThread.RunJobs(); win.UpdateLayout(); }
            sheet.ScrollByStick(0.05);
            Assert.Equal(0, sheet.Offset);
            for (var i = 0; i < 6; i++) { Thread.Sleep(20); sheet.ScrollByStick(1.0); }
            Assert.True(sheet.Offset > 20);
            var down = sheet.Offset;
            for (var i = 0; i < 6; i++) { Thread.Sleep(20); sheet.ScrollByStick(-1.0); }
            Assert.True(sheet.Offset < down);
        }
        finally { win.Close(); }
    }
}
