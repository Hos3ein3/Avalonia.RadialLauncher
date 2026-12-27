using RadialLauncher.Infrastructure.Http;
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
using Xunit;

namespace RadialLauncher.Tests;

public class GameArtServicesTests
{
    private sealed class Fake(Func<string, string> answer) : HttpMessageHandler
    {
        public List<string> Urls = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            var body = answer(request.RequestUri.ToString());
            return Task.FromResult(body.Length == 0
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task SteamGridDbListsGamesAndEachKindOfPicture()
    {
        var fake = new Fake(u =>
            u.Contains("/search/autocomplete/") ? "{\"success\":true,\"data\":[{\"id\":7,\"name\":\"Portal\"}]}"
            : u.Contains("/logos/") ? "{\"data\":[{\"id\":1,\"url\":\"https://x.test/logo.png\",\"thumb\":\"https://x.test/t.png\",\"width\":400,\"height\":150,\"style\":\"official\"}]}"
            : u.Contains("/games/steam/") ? "{\"data\":{\"id\":7,\"name\":\"Portal\"}}"
            : "{\"data\":[]}");
        var client = new SteamGridDbClient(new SimpleHttpClientFactory(fake));
        var games = await client.SearchAsync("key", "portal");
        Assert.Equal(7, Assert.Single(games).Id);
        Assert.Equal(7, (await client.BySteamIdAsync("key", "400"))!.Id);
        var logos = await client.AssetsAsync("key", 7, SgdbKind.Logo);
        Assert.Equal("https://x.test/logo.png", Assert.Single(logos).Url);
        Assert.Empty(await client.AssetsAsync("key", 7, SgdbKind.Icon));
        Assert.Empty(await client.SearchAsync("", "portal"));            // no key, nothing is sent
    }

    [Fact]
    public async Task ProtonDbRatingsAreFetchedAndRemembered()
    {
        ProtonDbCache.Clear();
        var service = new ProtonDbService(new SimpleHttpClientFactory(new Fake(u => u.Contains("/620.json") ? "{\"tier\":\"platinum\"}" : string.Empty)));
        var found = await service.FetchAsync(["620", "999"]);
        Assert.Equal(1, found);
        Assert.Equal("platinum", ProtonDbCache.TierFor("620"));
        Assert.Null(ProtonDbCache.TierFor("999"));

        var file = Path.Combine(Path.GetTempPath(), "protondb-" + Guid.NewGuid().ToString("N") + ".json");
        ProtonDbCache.Save(file);
        ProtonDbCache.Clear();
        ProtonDbCache.Load(file);
        Assert.Equal("platinum", ProtonDbCache.TierFor("620"));
        File.Delete(file);
        ProtonDbCache.Clear();
    }

    [Fact]
    public void SteamGamesAreRecognisedByTheirLaunchAddress()
    {
        var node = new MenuNode { Name = "Portal", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "steam://rungameid/400" } };
        Assert.Equal("400", ProtonDbCache.SteamAppIdOf(node));
        Assert.Null(ProtonDbCache.SteamAppIdOf(new MenuNode { AppDetails = new AppItemDetails { Command = "firefox" } }));
        Assert.Equal("Platinum", ProtonDbCache.Label("platinum"));
    }
}

public class MenuOptionsAndBadgeTests
{
    private static (ConsoleMenuWindow Window, RadialMenuViewModel Vm) Open(MenuStyleMode style, Action<MenuConfig>? tweak = null)
    {
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style } };
        foreach (var name in new[] { "One", "Two", "Three" })
            config.Root.Children.Add(new MenuNode { Name = name, Type = MenuNodeType.Category, Children = { new MenuNode { Name = name + " A", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "steam://rungameid/400" } } } });
        tweak?.Invoke(config);
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var window = new ConsoleMenuWindow(vm, style) { Width = 1400, Height = 800 };
        window.PrepareAndShow();
        for (var i = 0; i < 4; i++) { System.Threading.Thread.Sleep(50); Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
        return (window, vm);
    }

    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5)]
    [InlineData(MenuStyleMode.SteamBigPicture)]
    [InlineData(MenuStyleMode.XboxApp)]
    public void BumpersStepToThePreviousAndNextCategory(MenuStyleMode style)
    {
        var (w, _) = Open(style);
        var focused = new List<string>();
        w.StepCategory(1);
        focused.Add(w.FocusedNode()!.Name);
        w.StepCategory(1);
        focused.Add(w.FocusedNode()!.Name);
        w.StepCategory(-1);
        focused.Add(w.FocusedNode()!.Name);
        w.StepCategory(-5);
        focused.Add(w.FocusedNode()!.Name);
        Assert.Equal(new[] { "Two", "Three", "Two", "One" }, focused);
        w.Close();
    }

    [AvaloniaFact]
    public void StartOnAnItemAsksForTheOptionsOfThatItem()
    {
        var (w, _) = Open(MenuStyleMode.PlayStation5);
        MenuNode? asked = null;
        w.NodeOptionsRequested += n => asked = n;
        w.StepCategory(1);
        Assert.True(w.RequestNodeOptions());
        Assert.Equal("Two", asked?.Name);
        asked = null;
        w.KeyPress(Key.F2, RawInputModifiers.None, PhysicalKey.F2, null);      // the keyboard does the same
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Two", asked?.Name);
        w.Close();
    }

    private static bool HasProtonBadge(ConsoleMenuWindow w) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Avalonia.Controls.Control>()
            .Any(c => Avalonia.Controls.ToolTip.GetTip(c) is string t && t.StartsWith("ProtonDB: Gold"));

    [AvaloniaTheory]
    [MemberData(nameof(RadialLauncher.Tests.ConsoleOverflowTests.Styles), MemberType = typeof(RadialLauncher.Tests.ConsoleOverflowTests))]
    public void EveryConsoleAndLauncherStyleShowsTheProtonDbBadgeAsAnIconOnAColour(MenuStyleMode style)
    {
        ProtonDbCache.Clear();
        ProtonDbCache.Set("400", "gold");
        var (w, _) = Open(style);
        void Press(Key k, PhysicalKey p) { w.KeyPress(k, RawInputModifiers.None, p, null); Dispatcher.UIThread.RunJobs(); }
        var vertical = style is MenuStyleMode.XboxApp or MenuStyleMode.EpicGames or MenuStyleMode.GogGalaxy or MenuStyleMode.EaApp;
        if (vertical) Press(Key.Right, PhysicalKey.ArrowRight);
        if (style is MenuStyleMode.GogGalaxy or MenuStyleMode.EaApp or MenuStyleMode.EpicGames or MenuStyleMode.BattleNet) Press(Key.Down, PhysicalKey.ArrowDown);
        else if (!vertical) Press(Key.Down, PhysicalKey.ArrowDown);
        for (var i = 0; i < 4; i++) { System.Threading.Thread.Sleep(40); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.True(HasProtonBadge(w), $"no ProtonDB badge in {style}");
        // an icon on a coloured disc, not text
        var disc = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<Border>().First(b => Avalonia.Controls.ToolTip.GetTip(b) is string t && t.StartsWith("ProtonDB: Gold"));
        Assert.IsType<PathIcon>(disc.Child);
        Assert.DoesNotContain(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<TextBlock>(), t => (t.Text ?? "").StartsWith("ProtonDB"));
        w.Close();
        ProtonDbCache.Clear();
    }

    [AvaloniaFact]
    public void OthersWithoutARatingShowNoBadge()
    {
        ProtonDbCache.Clear();
        var (w, _) = Open(MenuStyleMode.XboxApp);
        w.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        for (var i = 0; i < 3; i++) { System.Threading.Thread.Sleep(40); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        Assert.False(HasProtonBadge(w));
        w.Close();
    }

    [AvaloniaFact]
    public void TheHintsTellAboutTheOptionsButton()
    {
        var (w, _) = Open(MenuStyleMode.PlayStation5);
        var texts = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
        Assert.Contains("Options", texts);
        Assert.Contains("F2", texts);
        w.Close();
    }

    [AvaloniaFact]
    public async Task TheCoverArtPageNeedsAKeyAndCancelsCleanly()
    {
        var node = new MenuNode { Name = "Portal", Type = MenuNodeType.App };
        var task = ArtworkPickerWindow.ShowAsync(null, new AppSettings(), node, string.Empty, new SteamGridDbClient());
        Dispatcher.UIThread.RunJobs();
        var text = string.Join(" ", Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(DialogOverlay.Top!).OfType<TextBlock>().Select(t => t.Text));
        Assert.Contains("SteamGridDB API key", text);
        DialogOverlay.Top!.Close();
        Assert.Null(await task);
    }
}

public class SteamGridDbKeyTests
{
    [Fact]
    public void TheTypedKeyWinsAndTheLocalFileIsTheDefault()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        Assert.Equal(string.Empty, SteamGridDbKey.Resolve("", null, dir));
        File.WriteAllText(Path.Combine(dir, SteamGridDbKey.FileName), "  filekey\n");
        Assert.Equal("filekey", SteamGridDbKey.Resolve("", null, dir));
        Assert.Equal("typed", SteamGridDbKey.Resolve(" typed ", null, dir));
        Directory.Delete(dir, true);
    }
}

[Collection("StaticCaches")]
public class GameInfoTests
{
    private sealed class Fake(Func<string, string> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = answer(request.RequestUri!.ToString());
            return Task.FromResult(body.Length == 0
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static string Answer(string u) =>
        u.Contains("api.rawg.io/api/games?") ? "{\"results\":[{\"id\":4200,\"released\":\"2007-04-09\",\"rating\":4.6,\"metacritic\":90,\"playtime\":11,\"genres\":[{\"name\":\"Puzzle\"},{\"name\":\"Action\"}],\"esrb_rating\":{\"name\":\"Teen\"}}]}"
        : u.Contains("api.rawg.io/api/games/4200") ? "{\"developers\":[{\"name\":\"Valve\"}],\"website\":\"https://x.test\"}"
        : u.Contains("GetOwnedGames") ? "{\"response\":{\"games\":[{\"appid\":400,\"playtime_forever\":725,\"rtime_last_played\":1700000000}]}}"
        : string.Empty;

    [Fact]
    public async Task RawgFactsAndSteamPlayTimeAreCombinedPerGame()
    {
        GameInfoCache.Clear();
        var service = new GameInfoService(new SimpleHttpClientFactory(new Fake(Answer)));
        var count = await service.FetchAsync([new GameRef("Portal", "400"), new GameRef("Unknown Game", null)], "rawgkey", "steamkey", "7656119");
        Assert.True(count >= 1);
        var info = GameInfoCache.Get("steam:400")!;
        Assert.Equal(4200, info.RawgId);
        Assert.Equal(90, info.Metacritic);
        Assert.Equal("Puzzle, Action", info.Genres);
        Assert.Equal("Valve", info.Developers);
        Assert.Equal(725, info.PlayedMinutes);
        Assert.Equal(2023, info.LastPlayedUtc!.Value.Year);
        GameInfoCache.Clear();
    }

    [Fact]
    public void ADescriptionIsCutAtTheEndOfASentence()
    {
        var text = "Portal is a puzzle game. You solve rooms with a portal gun. " + new string('x', 300);
        var s = GameInfoText.Shorten("A short one.");
        Assert.Equal("A short one.", s);
        Assert.Equal("Portal is a puzzle game. You solve rooms with a portal gun.", GameInfoText.Shorten(text, 100));
        Assert.Equal(string.Empty, GameInfoText.Shorten(null));
    }

    [Fact]
    public void TheInformationReadsNaturally()
    {
        var info = new GameInfo { Released = "2007-04-09", Genres = "Puzzle, Action", Developers = "Valve", Metacritic = 90, Rating = 4.6, AveragePlaytimeHours = 11, PlayedMinutes = 725, LastPlayedUtc = new DateTime(2026, 12, 20), RawgId = 1 };
        Assert.Equal("2007 · Puzzle, Action · Valve", GameInfoText.Headline(info));
        var detail = GameInfoText.Detail(info, new DateTime(2026, 12, 26));
        Assert.Equal("Metacritic 90 · rating 4.6/5 · about 11 h to beat · 12 h played · last played 6 days ago · via RAWG.io", detail);
        Assert.Equal("45 min played", GameInfoText.Played(45));
    }

    [AvaloniaFact]
    public void AGamesInformationAppearsOnItsTile()
    {
        GameInfoCache.Clear();
        GameInfoCache.Set(new GameInfo { Key = "steam:400", Released = "2007-04-09", Genres = "Puzzle", Metacritic = 90, RawgId = 1 });
        InputDeviceTracker.LatestSettings = new AppSettings { ShowGameInfo = true };
        var node = new MenuNode { Name = "Portal", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "steam://rungameid/400" } };
        Assert.Equal("2007 · Puzzle", GameInfoDisplay.Headline(node));
        Assert.Contains("Metacritic 90", GameInfoDisplay.Detail(node));
        InputDeviceTracker.LatestSettings = new AppSettings { ShowGameInfo = false };
        Assert.Null(GameInfoDisplay.Both(node));
        InputDeviceTracker.LatestSettings = null;
        GameInfoCache.Clear();
    }
}

public class ControllerOptionsAndArtTests
{
    private sealed class Fake : HttpMessageHandler
    {
        public int CoverPages;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var u = request.RequestUri!.ToString();
            string Items(int from, int count, string kind) =>
                "{\"data\":[" + string.Join(",", Enumerable.Range(from, count).Select(i => $"{{\"id\":{i},\"url\":\"https://x.test/{kind}{i}.png\",\"thumb\":\"https://x.test/t{kind}{i}.png\",\"width\":600,\"height\":900}}")) + "]}";
            string body;
            if (u.Contains("/search/autocomplete/")) body = "{\"data\":[{\"id\":7,\"name\":\"Portal\"}]}";
            else if (u.Contains("/grids/game/")) { CoverPages++; body = u.Contains("page=1") ? Items(100, 5, "c") : Items(1, 50, "c"); }
            else if (u.Contains("/logos/game/")) body = Items(200, 3, "l");
            else if (u.Contains("/icons/game/")) body = Items(300, 3, "i");
            else body = string.Empty;
            return Task.FromResult(body.Length == 0
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private static async Task Settle(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) { await Task.Delay(25); Dispatcher.UIThread.RunJobs(); }
    }

    [AvaloniaFact]
    public async Task TheItemMenuIsUsableWithTheController()
    {
        var node = new MenuNode { Name = "Portal", Type = MenuNodeType.App };
        var task = NodeOptionsMenu.ShowAsync(node, new AppSettings());
        for (var i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
        DialogOverlay.HandleButton("DpadDown");                  // Open file location -> Change name
        DialogOverlay.HandleButton("DpadDown");                  // -> Cover art
        DialogOverlay.HandleButton("DpadDown");                  // -> Refresh game information
        DialogOverlay.HandleButton("FaceBottom");
        Assert.Equal("refresh", await task);

        var again = NodeOptionsMenu.ShowAsync(node, new AppSettings());
        Dispatcher.UIThread.RunJobs();
        DialogOverlay.HandleButton("FaceRight");                 // B goes back
        Assert.Null(await again);

        var category = NodeOptionsMenu.ShowAsync(new MenuNode { Name = "Folder", Type = MenuNodeType.Category }, new AppSettings());
        Dispatcher.UIThread.RunJobs();
        var labels = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(DialogOverlay.Top!).OfType<Button>().Select(b => b.Content as string).ToList();
        Assert.DoesNotContain("Refresh game information", labels);          // only apps and games have information
        DialogOverlay.Top!.Close();
        await category;
    }

    [AvaloniaFact]
    public async Task TheCoverArtPageIsUsableWithTheControllerAndLoadsMore()
    {
        var fake = new Fake();
        var node = new MenuNode { Name = "Portal", Type = MenuNodeType.App };
        var task = ArtworkPickerWindow.ShowAsync(null, new AppSettings(), node, "key", new SteamGridDbClient(new SimpleHttpClientFactory(fake)));
        IEnumerable<Button> Buttons() => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(DialogOverlay.Top!).OfType<Button>();
        await Settle(() => Buttons().Count(b => b.Width == 100 && b.Height == 150) >= 12);
        Assert.Equal(12, Buttons().Count(b => b.Width == 100 && b.Height == 150));       // the first covers

        // Load more: reached and pressed with the controller
        var more = Buttons().First(b => b.Content as string == "Load more" && b.Height == 150);
        Assert.True(more.IsVisible);
        more.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");
        await Settle(() => Buttons().Count(b => b.Width == 100 && b.Height == 150) >= 24);
        Assert.Equal(24, Buttons().Count(b => b.Width == 100 && b.Height == 150));

        // pick a cover with A, then Save
        var thumb = Buttons().First(b => b.Width == 100 && b.Height == 150);
        thumb.Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");
        Buttons().First(b => b.Content as string == "Save").Focus(Avalonia.Input.NavigationMethod.Directional);
        DialogOverlay.HandleButton("FaceBottom");
        var choice = await task;
        Assert.NotNull(choice);
        Assert.Equal(1, choice!.Cover!.Id);
        Assert.Null(choice.Logo);
        Assert.False(choice.UseDefaultLogo);             // the logo stays as it is unless one is picked
    }

    [AvaloniaFact]
    public async Task ARowWithFewPicturesHasNoLoadMoreWhenThereIsNothingMore()
    {
        var node = new MenuNode { Name = "Portal", Type = MenuNodeType.App };
        var task = ArtworkPickerWindow.ShowAsync(null, new AppSettings(), node, "key", new SteamGridDbClient(new SimpleHttpClientFactory(new Fake())));
        IEnumerable<Button> Buttons() => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(DialogOverlay.Top!).OfType<Button>();
        await Settle(() => Buttons().Count(b => b.Width == 72 && b.Height == 72) >= 3);
        var iconMore = Buttons().First(b => b.Content as string == "Load more" && b.Height == 72);
        Assert.False(iconMore.IsVisible);
        DialogOverlay.Top!.Close();
        await task;
    }
}

[Collection("StaticCaches")]
public class RawgQuotaTests
{
    private sealed class Counting : HttpMessageHandler
    {
        public int RawgCalls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var u = request.RequestUri!.ToString();
            string body;
            if (u.Contains("api.rawg.io/api/games?")) { RawgCalls++; body = u.Contains("nothing-known") ? "{\"results\":[]}" : "{\"results\":[{\"id\":1,\"released\":\"2020-01-01\",\"genres\":[{\"name\":\"RPG\"}]}]}"; }
            else if (u.Contains("api.rawg.io/api/games/")) { RawgCalls++; body = "{\"developers\":[{\"name\":\"Dev\"}]}"; }
            else body = "{}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task RawgIsAskedOncePerGameAndAgainOnlyOnRequest()
    {
        GameInfoCache.Clear();
        var handler = new Counting();
        var service = new GameInfoService(new SimpleHttpClientFactory(handler));
        var games = new[] { new GameRef("Hades", null), new GameRef("nothing-known", null) };
        await service.FetchAsync(games, "k", "", "");
        var firstRound = handler.RawgCalls;
        Assert.Equal(3, firstRound);                        // Hades: search + details; the unknown game: search only
        await service.FetchAsync(games, "k", "", "");
        Assert.Equal(firstRound, handler.RawgCalls);        // remembered, also the game RAWG did not know: no request is spent
        Assert.NotNull(GameInfoCache.Get("name:nothing-known")?.RawgCheckedUtc);
        await service.FetchAsync([games[0]], "k", "", "", null, default, force: true);
        Assert.Equal(firstRound + 2, handler.RawgCalls);    // "Refresh game information" asks again
        GameInfoCache.Clear();
    }

    [Fact]
    public void TheRawgKeyFileIsTheDefaultLikeTheOtherKeys()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, RawgKey.FileName), "abc\n");
        Assert.Equal("abc", RawgKey.Resolve("", null, dir));
        Assert.Equal("typed", RawgKey.Resolve("typed", null, dir));
        Directory.Delete(dir, true);
    }
}

[Collection("StaticCaches")]
public class GameArtShotTests
{
    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5)]
    [InlineData(MenuStyleMode.PlayStation3)]
    [InlineData(MenuStyleMode.XboxApp)]
    [InlineData(MenuStyleMode.EpicGames)]
    [InlineData(MenuStyleMode.SteamBigPicture)]
    [InlineData(MenuStyleMode.Xbox360)]
    [InlineData(MenuStyleMode.NintendoSwitch2)]
    [InlineData(MenuStyleMode.NintendoSwitch)]
    public void GameTilesShowCoverLogoBadgeAndInformation(MenuStyleMode style)
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        var cover = Environment.GetEnvironmentVariable("COVER_PNG");
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(cover)) return;
        ProtonDbCache.Clear(); GameInfoCache.Clear();
        ProtonDbCache.Set("620", "platinum"); ProtonDbCache.Set("400", "gold");
        GameInfoCache.Set(new GameInfo { Key = "steam:620", RawgId = 1, Released = "2011-04-19", Genres = "Puzzle, Platformer", Developers = "Valve", Metacritic = 95, Rating = 4.6, AveragePlaytimeHours = 9, PlayedMinutes = 725, LastPlayedUtc = DateTime.UtcNow.AddDays(-3), Summary = "Portal 2 is a first-person puzzle game. Solve test chambers with the portal gun and a cast of memorable characters." });
        InputDeviceTracker.LatestSettings = new AppSettings { ShowGameInfo = true };
        var config = new MenuConfig { Settings = new AppSettings { MenuStyle = style } };
        var games = new MenuNode { Name = "Games", Type = MenuNodeType.Category };
        games.Children.Add(new MenuNode { Name = "Portal 2", Type = MenuNodeType.App, CoverArtPath = cover, LogoPath = Environment.GetEnvironmentVariable("LOGO_PNG"), AppDetails = new AppItemDetails { Command = "steam://rungameid/620" } });
        games.Children.Add(new MenuNode { Name = "Portal", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "steam://rungameid/400" } });
        games.Children.Add(new MenuNode { Name = "Firefox", Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "firefox" } });
        config.Root.Children.Add(games);
        config.Root.Children.Add(new MenuNode { Name = "Media", Type = MenuNodeType.Category });
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        w.PrepareAndShow();
        w.Width = 1600; w.Height = 900;
        void Press(Key k, PhysicalKey p) { w.KeyPress(k, RawInputModifiers.None, p, null); Dispatcher.UIThread.RunJobs(); }
        var vertical = style is MenuStyleMode.XboxApp or MenuStyleMode.EpicGames;
        Press(vertical ? Key.Right : Key.Down, vertical ? PhysicalKey.ArrowRight : PhysicalKey.ArrowDown);
        for (var i = 0; i < 6; i++) { System.Threading.Thread.Sleep(50); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"game-{style}.png"));
        w.Close();
        ProtonDbCache.Clear(); GameInfoCache.Clear(); InputDeviceTracker.LatestSettings = null;
    }
}

[Collection("StaticCaches")]
public class StoreTests
{
    private sealed class Fake(Func<string, string> answer) : HttpMessageHandler
    {
        public List<string> Urls = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            var body = answer(request.RequestUri.ToString());
            return Task.FromResult(body.Length == 0 ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private const string Prices = "{\"success\":true,\"data\":{\"620\":{\"title\":\"Portal 2\",\"url\":\"https://gg.deals/game/portal-2/\",\"prices\":{\"currentRetail\":\"1.99\",\"currentKeyshops\":null,\"historicalRetail\":\"0.99\",\"historicalKeyshops\":\"4.29\",\"currency\":\"USD\"}},\"400\":{\"title\":\"Portal\",\"url\":\"https://gg.deals/game/portal/\",\"prices\":{\"currentRetail\":\"4.99\",\"currentKeyshops\":\"3.50\",\"historicalRetail\":\"0.99\",\"historicalKeyshops\":\"1.10\",\"currency\":\"USD\"}},\"999\":null}}";

    [Fact]
    public void TheWishlistReadsIdsAndStoreLinks()
    {
        var ids = DealCache.ParseWishlist("620\nhttps://store.steampowered.com/app/1145360/Hades/\n# a comment\n\n620\nnonsense");
        Assert.Equal(new[] { "620", "1145360" }, ids);
        Assert.Equal("$1.99", DealCache.Money(1.99m, "USD"));
        Assert.Equal("€5.00", DealCache.Money(5m, "EUR"));
    }

    [Fact]
    public async Task PricesAreFetchedInOneRequestAndKeptWithTheirLinks()
    {
        DealCache.Clear();
        var fake = new Fake(u => u.Contains("by-steam-app-id") ? Prices : string.Empty);
        var found = await new StoreService(new SimpleHttpClientFactory(fake)).PricesAsync("key", ["620", "400", "999"], "de");
        Assert.Equal(2, found);
        Assert.Single(fake.Urls);
        Assert.Contains("region=de", fake.Urls[0]);
        var portal2 = DealCache.Get("620")!;
        Assert.Equal(1.99m, portal2.BestNow);
        Assert.Equal(0.99m, portal2.LowestEver);
        Assert.Equal("https://gg.deals/game/portal-2/", portal2.Url);
        Assert.Equal("shops $1.99 · lowest ever $0.99 · prices by gg.deals", DealCache.Detail(portal2));
        Assert.Equal(3.50m, DealCache.Get("400")!.BestNow);               // the cheaper of shops and keyshops
        DealCache.Clear();
    }

    [Fact]
    public async Task PricingNeverAsksForMoreThanTheMinuteAllowsAndWaitsForTheNextOne()
    {
        // gg.deals: 100 records a minute, an over-limit request gets nothing back; 250 games therefore take three minutes, with no request over 100 ids
        DealCache.Clear();
        var clock = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var waited = TimeSpan.Zero;
        var budget = new GgDealsBudget
        {
            Now = () => clock,
            Delay = (t, _) => { clock += t; waited += t; return Task.CompletedTask; }
        };
        var sizes = new List<int>();
        var fake = new Fake(u =>
        {
            var ids = System.Text.RegularExpressions.Regex.Match(u, "ids=([^&]+)").Groups[1].Value.Split(',');
            sizes.Add(ids.Length);
            Assert.True(ids.Length <= 100);
            return "{\"success\":true,\"data\":{" + string.Join(",", ids.Select(i => $"\"{i}\":{{\"title\":\"G{i}\",\"url\":\"https://gg.deals/game/g{i}/\",\"prices\":{{\"currentRetail\":\"5.00\",\"currentKeyshops\":null,\"historicalRetail\":\"2.00\",\"historicalKeyshops\":null,\"currency\":\"EUR\"}}}}")) + "}}";
        });
        var found = await new StoreService(new SimpleHttpClientFactory(fake), budget).PricesAsync("key", Enumerable.Range(1000, 250).Select(i => i.ToString()), "eu");
        Assert.Equal(250, found);
        Assert.Equal(250, sizes.Sum());
        Assert.True(waited >= TimeSpan.FromSeconds(120), "it waited for the following minutes");
        Assert.True(budget.Available <= 100);
        DealCache.Clear();
    }

    [Fact]
    public async Task WhenTheHourIsUsedUpNothingMoreIsAsked()
    {
        var clock = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var budget = new GgDealsBudget { PerHour = 150, Now = () => clock, Delay = (t, _) => { clock += t; return Task.CompletedTask; } };
        Assert.Equal(100, await budget.ReserveAsync(100));
        Assert.Equal(50, await budget.ReserveAsync(100));          // only 50 are left of the hour (after the minute turns)
        Assert.Equal(0, await budget.ReserveAsync(100));
        clock += TimeSpan.FromMinutes(61);
        Assert.Equal(100, await budget.ReserveAsync(100));         // the hour has passed
    }

    [Fact]
    public async Task TheSteamWishlistOfAPublicProfileIsRead()
    {
        var fake = new Fake(u => u.Contains("GetWishlist") ? "{\"response\":{\"items\":[{\"appid\":620},{\"appid\":400}]}}" : string.Empty);
        Assert.Equal(new[] { "620", "400" }, await new StoreService(new SimpleHttpClientFactory(fake)).SteamWishlistAsync("7656119"));
        Assert.Empty(await new StoreService(new SimpleHttpClientFactory(new Fake(_ => string.Empty))).SteamWishlistAsync("7656119"));
    }

    private const string Featured = "{\"specials\":{\"items\":[{\"id\":620,\"name\":\"Portal 2\",\"discount_percent\":50,\"original_price\":1999,\"final_price\":999,\"currency\":\"USD\"},{\"id\":400,\"name\":\"Portal\",\"discount_percent\":80,\"original_price\":999,\"final_price\":199,\"currency\":\"USD\"}]},\"top_sellers\":{\"items\":[{\"id\":1245620,\"name\":\"ELDEN RING\",\"discount_percent\":0,\"original_price\":5999,\"final_price\":5999,\"currency\":\"USD\"}]},\"new_releases\":{\"items\":[{\"id\":5425390,\"name\":\"Nebula\",\"discount_percent\":20,\"original_price\":1900,\"final_price\":1520,\"currency\":\"USD\"}]}}";

    [Fact]
    public async Task SteamsPopularBestDealsAndNewListsAreReadWithTheirDiscounts()
    {
        DealCache.Clear();
        var store = new StoreService(new SimpleHttpClientFactory(new Fake(u => u.Contains("featuredcategories") ? Featured : string.Empty)));
        Assert.Equal(4, await store.FeaturedAsync("us"));
        Assert.Equal(new[] { "1245620" }, DealCache.List("popular"));
        Assert.Equal(new[] { "400", "620" }, DealCache.List("best"));          // the biggest discount first
        Assert.Equal(new[] { "5425390" }, DealCache.List("new"));
        Assert.Equal(80, DealCache.Get("400")!.DiscountPercent);
        Assert.Equal(1.99m, DealCache.Get("400")!.SteamPrice);
        Assert.Equal(9.99m, DealCache.Get("400")!.SteamRegularPrice);
        DealCache.Clear();
    }

    [Fact]
    public async Task TheStoreHasASubCategoryPerList()
    {
        DealCache.Clear();
        var store = new StoreService(new SimpleHttpClientFactory(new Fake(u => u.Contains("featuredcategories") ? Featured : u.Contains("by-steam-app-id") && u.Contains("prices") ? Prices : "{\"success\":true,\"data\":{}}")));
        var settings = new AppSettings { ShowStore = true, StoreWishlist = "620\n400", StoreIncludeSteamWishlist = false };
        var result = await store.RefreshAllAsync(settings, "key", null, TimeSpan.Zero);
        Assert.True(result.Priced >= 2);
        var category = RadialMenuViewModel.BuildStoreCategory(settings);
        Assert.Equal(new[] { "Your wishlist", "Most popular", "Best deals", "New releases", "Stores and sites", "More deals on gg.deals" }, category.Children.Select(c => c.Name));      // none of them is at its lowest price ever yet
        var wishlist = category.Children[0];
        Assert.Equal(new[] { "Portal 2", "Portal" }, wishlist.Children.Select(c => c.Name));      // cheapest first
        Assert.Equal("$1.99", wishlist.Children[0].PriceBadge);
        Assert.Equal("-50%", wishlist.Children[0].DiscountBadge);
        Assert.Equal(LaunchType.OpenUrl, wishlist.Children[0].AppDetails!.LaunchType);
        Assert.Equal("https://gg.deals/game/portal-2/", wishlist.Children[0].AppDetails!.Command);
        Assert.Contains("-50% on Steam ($19.99 → $9.99)", wishlist.Children[0].InfoText);
        Assert.Contains("Elden", category.Children[1].Children[0].Name, StringComparison.OrdinalIgnoreCase);      // popular, priced from Steam only (gg.deals had none)
        Assert.Equal(new[] { "Portal 2", "Portal" }, category.Children[2].Children.Select(c => c.Name));      // best deals: in the order of gg.deals' prices (the biggest cut under the regular price first), not Steam's
        // a game at its lowest price ever gets the Historical low list
        DealCache.Set(new DealInfo { AppId = "620", Title = "Portal 2", Url = "https://gg.deals/game/portal-2/", CurrentRetail = 0.99m, HistoricalRetail = 0.99m, PricesUtc = DateTime.UtcNow });
        DealCache.SetList("low", DealCache.AllDeals().Where(x => x.AtHistoricalLow).Select(x => x.AppId));
        Assert.Contains(RadialMenuViewModel.BuildStoreCategory(settings).Children, c => c.Name == "Historical low" && c.Children[0].HistoricalLow);
        // each list can be switched off
        settings.StoreShowPopular = false; settings.StoreShowLow = false;
        Assert.DoesNotContain(RadialMenuViewModel.BuildStoreCategory(settings).Children, c => c.Name is "Most popular" or "Historical low");
        DealCache.Clear();
        var empty = RadialMenuViewModel.BuildStoreCategory(settings);
        Assert.Equal(new[] { "Stores and sites", "More deals on gg.deals" }, empty.Children.Select(c => c.Name));      // nothing fetched yet: the shop icons and the link
        Assert.NotNull(SystemCategoryCatalog.All.FirstOrDefault(e => e.Key == "store"));
    }

    [Fact]
    public void AGameAtItsLowestPriceEverIsFlagged()
    {
        var d = new DealInfo { AppId = "1", CurrentRetail = 5.00m, HistoricalRetail = 4.95m, DiscountPercent = 75, SteamPrice = 5m, SteamRegularPrice = 20m, Bundles = ["Humble Choice"] };
        Assert.True(d.AtHistoricalLow);
        var text = DealCache.Detail(d);
        Assert.StartsWith("★ at its lowest price ever", text);
        Assert.Contains("in a bundle: Humble Choice", text);
        Assert.False(new DealInfo { CurrentRetail = 9m, HistoricalRetail = 4m }.AtHistoricalLow);
    }

    public static IEnumerable<object[]> Styles() => ConsoleStyles.All.Where(s => s is not (MenuStyleMode.NintendoSwitch or MenuStyleMode.NintendoSwitch2)).Select(s => new object[] { s });

    [AvaloniaTheory]
    [MemberData(nameof(Styles))]
    public async Task EveryConsoleAndLauncherStyleShowsThePriceOfAStoreItem(MenuStyleMode style)
    {
        DealCache.Clear();
        await new StoreService(new SimpleHttpClientFactory(new Fake(_ => Prices))).PricesAsync("key", ["620", "400"], "us");
        var settings = new AppSettings { MenuStyle = style, ShowStore = true, StoreWishlist = "620\n400", StoreIncludeSteamWishlist = false };
        var config = new MenuConfig { Settings = settings };
        config.Root.Children.Add(RadialMenuViewModel.BuildStoreCategory(settings).Children[0]);        // the wishlist list
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, style) { Width = 1400, Height = 800 };
        w.PrepareAndShow();
        void Press(Key k, PhysicalKey p) { w.KeyPress(k, RawInputModifiers.None, p, null); Dispatcher.UIThread.RunJobs(); }
        var vertical = style is MenuStyleMode.XboxApp or MenuStyleMode.EpicGames or MenuStyleMode.GogGalaxy or MenuStyleMode.EaApp;
        if (vertical) Press(Key.Right, PhysicalKey.ArrowRight);
        if (style is MenuStyleMode.GogGalaxy or MenuStyleMode.EaApp or MenuStyleMode.EpicGames or MenuStyleMode.BattleNet) Press(Key.Down, PhysicalKey.ArrowDown);
        else if (!vertical) Press(Key.Down, PhysicalKey.ArrowDown);
        for (var i = 0; i < 4; i++) { await Task.Delay(40); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        var texts = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(w).OfType<TextBlock>().Select(t => t.Text ?? "").ToList();
        Assert.Contains("$1.99", texts);
        w.Close();
        DealCache.Clear();
    }
}

[Collection("StaticCaches")]
public class StoreShotTests
{
    [AvaloniaTheory]
    [InlineData(MenuStyleMode.PlayStation5)]
    [InlineData(MenuStyleMode.EpicGames)]
    [InlineData(MenuStyleMode.SteamBigPicture)]
    public async Task StoreShot(MenuStyleMode style)
    {
        var dir = Environment.GetEnvironmentVariable("CONSOLE_SHOTS");
        var cover = Environment.GetEnvironmentVariable("COVER_PNG");
        if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(cover)) return;
        DealCache.Clear();
        var art = Directory.CreateTempSubdirectory().FullName;
        DealCache.ArtFolder = art;
        foreach (var id in new[] { "620", "400", "1245620", "5425390" }) File.Copy(cover, Path.Combine(art, id + ".jpg"));
        DealCache.Set(new DealInfo { AppId = "620", Title = "Portal 2", Url = "https://gg.deals/game/portal-2/", CurrentRetail = 0.99m, HistoricalRetail = 0.99m, DiscountPercent = 95, SteamPrice = 0.99m, SteamRegularPrice = 19.99m, Bundles = ["Humble Valve Bundle"] });
        DealCache.Set(new DealInfo { AppId = "400", Title = "Portal", Url = "https://gg.deals/game/portal/", CurrentRetail = 4.99m, CurrentKeyshops = 3.5m, HistoricalRetail = 0.99m, DiscountPercent = 50, SteamPrice = 4.99m, SteamRegularPrice = 9.99m });
        DealCache.Set(new DealInfo { AppId = "1245620", Title = "ELDEN RING", Url = "https://gg.deals/game/elden-ring/", CurrentRetail = 41.99m, HistoricalRetail = 35m, SteamPrice = 59.99m, SteamRegularPrice = 59.99m });
        DealCache.Set(new DealInfo { AppId = "5425390", Title = "Nebula", Url = "https://store.steampowered.com/app/5425390/", DiscountPercent = 20, SteamPrice = 15.20m, SteamRegularPrice = 19m });
        DealCache.SetList("popular", ["1245620", "620"]);
        DealCache.SetList("best", ["620", "400"]);
        DealCache.SetList("new", ["5425390"]);
        DealCache.SetList("low", ["620"]);
        var settings = new AppSettings { MenuStyle = style, ShowStore = true, StoreWishlist = "620\n400", StoreIncludeSteamWishlist = false };
        var config = new MenuConfig { Settings = settings };
        var store = RadialMenuViewModel.BuildStoreCategory(settings);
        foreach (var list in store.Children.Where(c => c.Type == MenuNodeType.Category)) config.Root.Children.Add(list);   // the lists as the menu's categories
        var vm = new RadialMenuViewModel();
        vm.LoadConfig(config);
        var w = new ConsoleMenuWindow(vm, style) { Width = 1600, Height = 900 };
        w.PrepareAndShow();
        w.Width = 1600; w.Height = 900;
        void Press(Key k, PhysicalKey p) { w.KeyPress(k, RawInputModifiers.None, p, null); Dispatcher.UIThread.RunJobs(); }
        for (var i = 0; i < 4; i++) { await Task.Delay(50); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"store-lists-{style}.png"));
        Press(style == MenuStyleMode.EpicGames ? Key.Right : Key.Down, style == MenuStyleMode.EpicGames ? PhysicalKey.ArrowRight : PhysicalKey.ArrowDown);
        if (style == MenuStyleMode.EpicGames) Press(Key.Down, PhysicalKey.ArrowDown);
        for (var i = 0; i < 6; i++) { await Task.Delay(50); Dispatcher.UIThread.RunJobs(); w.UpdateLayout(); }
        w.CaptureRenderedFrame()?.Save(Path.Combine(dir, $"store-{style}.png"));
        w.Close();
        DealCache.Clear();
        DealCache.ArtFolder = null;
    }
}
