using Microsoft.Extensions.Logging.Abstractions;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Storage;
using Xunit;

namespace RadialLauncher.Tests;

public sealed class UserProfileServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "radial-users-" + Guid.NewGuid().ToString("N"));

    private sealed class TempPlatform(string dir) : IPlatformService
    {
        public bool IsWindows => false;
        public bool IsLinux => true;
        public bool IsMacOS => false;
        public bool IsRunningInFlatpak => false;
        public string GetAppDataDirectory() => dir;
        public string GetConfigFilePath() => Path.Combine(dir, "menu.json");
        public string GetLogsDirectory() => Path.Combine(dir, "logs");
        public string GetRuntimeDirectory() => Path.Combine(dir, "run");
        public (int X, int Y)? TryGetCursorPosition() => null;
        public bool TrySnapCursorTo(int x, int y) => false;
    }

    private (UserProfileService Users, JsonConfigStore Store) Create()
    {
        Directory.CreateDirectory(_dir);
        var platform = new TempPlatform(_dir);
        var store = new JsonConfigStore(platform, NullLogger<JsonConfigStore>.Instance, platform.GetConfigFilePath());
        return (new UserProfileService(platform, store, NullLogger<UserProfileService>.Instance), store);
    }

    [Fact]
    public async Task FirstRunHasOneDefaultUser()
    {
        var (users, _) = Create();
        var index = await users.LoadAsync();

        Assert.Single(index.Users);
        Assert.Equal("Default", index.Active!.Name);
    }

    [Fact]
    public async Task SwitchingSwapsTheWholeSetupAndKeepsTheOldOne()
    {
        var (users, store) = Create();
        var original = await store.LoadAsync();
        original.Root.Children.Add(new MenuNode { Name = "Mine", Type = MenuNodeType.Category });
        original.Settings.Theme = ThemePreference.Light;
        await store.SaveAsync(original);

        await users.LoadAsync();
        var kid = await users.AddAsync("Kid", null); // empty Classic setup
        var kidConfig = await users.SwitchAsync(kid.Id, original);

        Assert.NotNull(kidConfig);
        Assert.Empty(kidConfig!.Root.Children);
        Assert.Equal(kid.Id, users.ActiveId);
        Assert.Empty((await store.LoadAsync()).Root.Children); // menu.json now holds the kid's setup

        var defaultId = users.Users.First(u => u.Id != kid.Id).Id;
        var back = await users.SwitchAsync(defaultId, kidConfig);
        Assert.Contains(back!.Root.Children, c => c.Name == "Mine");
        Assert.Equal(ThemePreference.Light, back.Settings.Theme);
    }

    [Fact]
    public async Task ActiveUserCannotBeDeletedAndNamesStayUnique()
    {
        var (users, _) = Create();
        await users.LoadAsync();
        var a = await users.AddAsync("Default", null);

        Assert.NotEqual("Default", a.Name); // a second "Default" gets a number
        Assert.False(await users.DeleteAsync(users.ActiveId));
        Assert.True(await users.DeleteAsync(a.Id));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* temp folder */ }
    }
}
