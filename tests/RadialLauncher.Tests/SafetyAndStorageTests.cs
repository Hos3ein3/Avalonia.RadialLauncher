using RadialLauncher.App.Services;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using Xunit;

namespace RadialLauncher.Tests;

[Collection("StaticCaches")]
public class SafetyAndStorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "rl-storage-" + Guid.NewGuid().ToString("N"));

    public SafetyAndStorageTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private void Put(string rel, int bytes)
    {
        var p = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, new byte[bytes]);
    }

    [Fact]
    public void TheScanSizesEachKindOfSavedData()
    {
        Put("game-art/a.jpg", 1000); Put("store-art/b.jpg", 500); Put("logs/x.log", 200); Put("menu.json", 50); Put("browser-profile/c/d.db", 4000);
        var scan = StorageUsage.Scan(_dir).ToDictionary(e => e.Category.Key);
        Assert.Equal(1500, scan["covers"].Bytes);
        Assert.Equal(2, scan["covers"].Files);
        Assert.Equal(200, scan["logs"].Bytes);
        Assert.Equal(4000, scan["browser"].Bytes);
        Assert.Equal(50, scan["kept"].Bytes);
        Assert.Equal(0, scan["icons"].Files);
    }

    [Fact]
    public void ClearingOneKindLeavesTheOthersAndNeverTouchesSettingsOrProfiles()
    {
        Put("game-art/a.jpg", 1000); Put("icon-cache/i.png", 10); Put("menu.json", 50); Put("users/me/u.json", 20); Put("sounds/s.wav", 30);
        var (files, bytes) = StorageUsage.Clear(_dir, "covers");
        Assert.Equal(1, files);
        Assert.Equal(1000, bytes);
        Assert.False(File.Exists(Path.Combine(_dir, "game-art/a.jpg")));
        Assert.True(File.Exists(Path.Combine(_dir, "icon-cache/i.png")));

        Assert.Equal((0, 0L), StorageUsage.Clear(_dir, "kept"));                 // not clearable
        Assert.Equal((0, 0L), StorageUsage.Clear(_dir, "nonsense"));
        Assert.True(File.Exists(Path.Combine(_dir, "menu.json")));
        Assert.True(File.Exists(Path.Combine(_dir, "users/me/u.json")));
        Assert.True(File.Exists(Path.Combine(_dir, "sounds/s.wav")));
    }

    [Fact]
    public void EveryClearableKindStaysOutOfTheKeptFiles()
    {
        var kept = StorageUsage.Find("kept")!.Paths;
        foreach (var c in StorageUsage.Categories.Where(c => c.Clearable))
            Assert.Empty(c.Paths.Intersect(kept));
        Assert.DoesNotContain(StorageUsage.Categories.Where(c => c.Clearable).SelectMany(c => c.Paths), p => p == "menu.json");
    }

    [Fact]
    public void ClearingFromTheViewModelScansAgain()
    {
        Put("site-icons/a.png", 300);
        Assert.Equal(300, StorageUsage.Scan(_dir).Single(e => e.Category.Key == "siteicons").Bytes);
        Assert.Equal(300, StorageUsage.Clear(_dir, "siteicons").Bytes);
        Assert.Equal(0, StorageUsage.Scan(_dir).Single(e => e.Category.Key == "siteicons").Files);
        Assert.Equal("1.5 KB", StorageUsage.FormatSize(1536));
        Assert.Equal("2 MB", StorageUsage.FormatSize(2 * 1048576));
    }

    [Fact]
    public void RestartsAreLimitedSoACrashAtStartupCannotLoop()
    {
        var now = DateTimeOffset.UtcNow;
        var state = CrashRecovery.StateFile(_dir);
        for (var i = 0; i < CrashRecovery.MaxRestarts; i++)
            Assert.True(CrashRecovery.MayRestart(state, now.AddSeconds(i), record: true));
        Assert.False(CrashRecovery.MayRestart(state, now.AddSeconds(10), record: true));
        Assert.True(CrashRecovery.MayRestart(state, now.AddMinutes(5), record: true));            // long enough later: fine again
    }

    [Fact]
    public void ACrashInsideTheWebEngineSwitchesTheBrowserToSafeMode()
    {
        Assert.True(CrashRecovery.InvolvesBrowser(new InvalidOperationException("x", new NullReferenceException("at WebViewCore.MacCatalystWebViewCore.ExecuteScriptAsync"))));
        Assert.False(CrashRecovery.InvolvesBrowser(new InvalidOperationException("plain")));
        Assert.False(CrashRecovery.ConsumeBrowserCrash(_dir));
        CrashRecovery.MarkBrowserCrash(_dir);
        Assert.True(CrashRecovery.ConsumeBrowserCrash(_dir));
        Assert.False(CrashRecovery.ConsumeBrowserCrash(_dir));                                   // only once
    }

    [Fact]
    public void StoreGamesShowTheInformationKeptFromRawg()
    {
        GameInfoCache.Clear();
        try
        {
            GameInfoCache.Set(new GameInfo { Key = "steam:1245620", RawgId = 1, Genres = "Action, RPG", Rating = 4.5, Summary = "A huge open-world action RPG." });
            var node = new MenuNode
            {
                Name = "Elden Ring", Type = MenuNodeType.App, SteamAppIdHint = "1245620",
                AppDetails = new AppItemDetails { LaunchType = LaunchType.OpenUrl, Command = "https://gg.deals/game/elden-ring/" }
            };
            Assert.Equal("1245620", ProtonDbCache.SteamAppIdOf(node));
            Assert.NotNull(GameInfoCache.Get(node));
            Assert.Contains("RPG", GameInfoDisplay.Headline(node));
            Assert.Equal("A huge open-world action RPG.", GameInfoDisplay.Summary(node));
            Assert.Equal("1245620", node.Clone().SteamAppIdHint);
        }
        finally { GameInfoCache.Clear(); }
    }
}
