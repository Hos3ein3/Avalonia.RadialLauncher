using Microsoft.Extensions.Logging.Abstractions;
using RadialLauncher.App.ViewModels;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Storage;
using Xunit;

namespace RadialLauncher.Tests;

public class UserScopeTests
{
    private sealed class MemoryStore : IConfigStore
    {
        private readonly Dictionary<string, MenuConfig> _files = new();
        public MenuConfig Main { get; private set; } = new();
        public Task<MenuConfig> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Main.Clone());
        public Task SaveAsync(MenuConfig config, CancellationToken cancellationToken = default) { Main = config.Clone(); return Task.CompletedTask; }
        public Task<MenuConfig> ImportFromFileAsync(string filePath, CancellationToken cancellationToken = default) => Task.FromResult(_files[filePath].Clone());
        public Task ExportToFileAsync(MenuConfig config, string filePath, CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(filePath, "x");             // the service looks for the file on disk
            _files[filePath] = config.Clone();
            return Task.CompletedTask;
        }
    }

    private sealed class Platform(string dir) : IPlatformService
    {
        public bool IsWindows => false;
        public bool IsLinux => true;
        public bool IsMacOS => false;
        public bool IsRunningInFlatpak => false;
        public string GetAppDataDirectory() => dir;
        public string GetConfigFilePath() => Path.Combine(dir, "menu.json");
        public string GetLogsDirectory() => Path.Combine(dir, "logs");
        public string GetRuntimeDirectory() => dir;
        public (int X, int Y)? TryGetCursorPosition() => null;
        public bool TrySnapCursorTo(int x, int y) => false;
    }

    private static MenuConfig Config(MenuStyleMode style, params string[] items)
    {
        var c = new MenuConfig();
        c.Settings.MenuStyle = style;
        foreach (var i in items)
            c.Root.Children.Add(new MenuNode { Name = i, Type = MenuNodeType.App, AppDetails = new AppItemDetails { Command = "x" } });
        return c;
    }

    [Fact]
    public void TwoUsersCanShareOneMenuAndOnlyHaveTheirOwnLook()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rl-users-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new MemoryStore();
            var svc = new UserProfileService(new Platform(dir), store, NullLogger<UserProfileService>.Instance);
            var index = svc.LoadAsync().GetAwaiter().GetResult();
            var kako = index.Users[0];
            var kakoConfig = Config(MenuStyleMode.PlayStation5, "Browser", "Steam");
            var lop = svc.AddAsync("Lop Konjedi", kakoConfig).GetAwaiter().GetResult();
            svc.SetScopeAsync(lop.Id, UserSwitchScope.LookOnly, default, kako.Id).GetAwaiter().GetResult();

            // Lop has his own style in his own file
            var lopOwn = Config(MenuStyleMode.XboxOne, "Browser", "Steam");
            svc.SwitchAsync(lop.Id, kakoConfig).GetAwaiter().GetResult();             // Kako → Lop
            // now Lop edits: the menu is shared, so a new item belongs to both
            var current = svc.SwitchAsync(kako.Id, Config(MenuStyleMode.XboxOne, "Browser", "Steam", "Spotify")).GetAwaiter().GetResult()!;   // Lop → Kako
            Assert.Equal(MenuStyleMode.PlayStation5, current.Settings.MenuStyle);                       // Kako keeps PS5
            Assert.Contains(current.Root.Children, c => c.Name == "Spotify");                            // and gets the item Lop added

            var back = svc.SwitchAsync(lop.Id, current).GetAwaiter().GetResult()!;                       // Kako → Lop again
            Assert.Equal(MenuStyleMode.XboxOne, back.Settings.MenuStyle);                                // Lop's own look
            Assert.Contains(back.Root.Children, c => c.Name == "Spotify");                               // same menu
            Assert.Equal(3, back.Root.Children.Count);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ThePartsAFullUserOwnsAreAllOfThemAndCustomUsersCanPickAny()
    {
        var u = new UserProfileInfo();
        Assert.Equal(SettingParts.All, u.Own);
        u.Scope = UserSwitchScope.LookOnly;
        Assert.Equal(SettingParts.MenuStyle | SettingParts.Colors, u.Own);
        u.Scope = UserSwitchScope.Custom;
        u.OwnParts = SettingParts.Sounds;
        Assert.Equal(SettingParts.Sounds, u.Own);

        var a = Config(MenuStyleMode.PlayStation5, "A");
        a.Settings.EnableSoundFeedback = false;
        var b = Config(MenuStyleMode.XboxOne, "B");
        b.Settings.EnableSoundFeedback = true;
        var merged = ConfigParts.Overlay(a, b, SettingParts.Sounds);
        Assert.True(merged.Settings.EnableSoundFeedback);                                // taken from b
        Assert.Equal(MenuStyleMode.PlayStation5, merged.Settings.MenuStyle);             // everything else from a
        Assert.Equal("A", merged.Root.Children[0].Name);
        Assert.Equal("B", ConfigParts.Overlay(a, b, SettingParts.Menu).Root.Children[0].Name);
    }

    [Fact]
    public void TheUserCardEditsTheScopeAndOnlyOffersUsersWithAWholeSetupToShareWith()
    {
        var kako = new UserProfileInfo { Name = "Kako" };
        var lop = new UserProfileInfo { Name = "Lop", Scope = UserSwitchScope.LookOnly, BaseUserId = kako.Id };
        var item = new UserProfileItemViewModel(lop.Id, lop.Name, false);
        item.LoadScope(lop, new[] { kako, lop });
        Assert.Equal(1, item.ScopeIndex);
        Assert.True(item.ShowBase);
        Assert.False(item.ShowCustomParts);
        Assert.Equal(new[] { "Kako" }, item.BaseOptions.Select(o => o.Name).ToArray());       // not itself, only whole setups

        var saved = new List<UserSwitchScope>();
        item.ScopeChanged = i => { saved.Add(i.Scope); return Task.CompletedTask; };
        item.ScopeIndex = 2;
        item.OwnSounds = true;
        Assert.Equal(new[] { UserSwitchScope.Custom, UserSwitchScope.Custom }, saved);
        Assert.True(item.OwnParts.HasFlag(SettingParts.Sounds));
        Assert.True(item.ShowCustomParts);
    }
}
