using Microsoft.Extensions.Logging.Abstractions;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.Storage;
using Xunit;

namespace RadialLauncher.Tests;

public sealed class MenuConfigStorageAndMigrationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _configPath;

    public MenuConfigStorageAndMigrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"RadialLauncherTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _configPath = Path.Combine(_tempDir, "menu.json");
    }

    [Fact]
    public async Task SaveAndLoad_RoundTripsNestedConfig()
    {
        var store = new JsonConfigStore(new FakePlatformService(), NullLogger<JsonConfigStore>.Instance, _configPath);
        var config = new MenuConfig
        {
            SchemaVersion = 1,
            ReduceAnimation = true,
            Root = new MenuNode
            {
                Id = Guid.Empty,
                Name = "Home",
                Type = MenuNodeType.Category,
                Children = new List<MenuNode>
                {
                    new()
                    {
                        Name = "Browsers",
                        Type = MenuNodeType.Category,
                        Children = new List<MenuNode>
                        {
                            new()
                            {
                                Name = "YouTube",
                                Type = MenuNodeType.App,
                                AppDetails = new AppItemDetails
                                {
                                    Command = "google-chrome",
                                    Arguments = "--profile-directory=\"Default\" https://youtube.com",
                                    WorkingDirectory = "/tmp",
                                    RunInTerminal = false
                                }
                            }
                        }
                    }
                }
            }
        };

        await store.SaveAsync(config);
        var loaded = await store.LoadAsync();

        Assert.True(loaded.ReduceAnimation);
        Assert.Single(loaded.Root.Children);
        Assert.Equal("Browsers", loaded.Root.Children[0].Name);
        Assert.Equal("YouTube", loaded.Root.Children[0].Children[0].Name);
        Assert.Equal("google-chrome", loaded.Root.Children[0].Children[0].AppDetails?.Command);
    }

    [Fact]
    public async Task LoadAsync_FirstRunCreatesClassicConfigWithEmptyMenu()
    {
        var store = new JsonConfigStore(new FakePlatformService(), NullLogger<JsonConfigStore>.Instance, _configPath);

        var loaded = await store.LoadAsync();

        Assert.Equal(MenuStyleMode.Classic, loaded.Settings.MenuStyle);
        Assert.Empty(loaded.Root.Children);
    }

    [Fact]
    public async Task LoadAsync_BacksUpCorruptedJsonAndLoadsDefaults()
    {
        await File.WriteAllTextAsync(_configPath, "{ invalid json !!!");
        var store = new JsonConfigStore(new FakePlatformService(), NullLogger<JsonConfigStore>.Instance, _configPath);

        var loaded = await store.LoadAsync();

        Assert.Equal(MenuConfig.CurrentSchemaVersion, loaded.SchemaVersion);
        Assert.Empty(loaded.Root.Children);
        Assert.Equal(MenuStyleMode.Classic, loaded.Settings.MenuStyle);
        var backups = Directory.GetFiles(_tempDir, "menu.corrupt.*.json");
        Assert.Single(backups);
    }

    [Fact]
    public void Migrate_UpgradesVersionZeroAndNormalizesNodes()
    {
        var legacy = new MenuConfig
        {
            SchemaVersion = 0,
            Root = new MenuNode
            {
                Id = Guid.NewGuid(),
                Name = "",
                Type = MenuNodeType.App,
                Children = new List<MenuNode>
                {
                    new() { Id = Guid.Empty, Name = "Steam", Type = MenuNodeType.App, AppDetails = null }
                }
            }
        };

        var migrated = MenuConfigMigrator.Migrate(legacy);

        Assert.Equal(MenuConfig.CurrentSchemaVersion, migrated.SchemaVersion);
        Assert.Equal(MenuNodeType.Category, migrated.Root.Type);
        Assert.Equal("Home", migrated.Root.Name);
        Assert.NotEqual(Guid.Empty, migrated.Root.Children[0].Id);
        Assert.NotNull(migrated.Root.Children[0].AppDetails);
    }

    [Theory]
    [InlineData(null, "0.00.001")]
    [InlineData("0.00.000", "0.00.001")]
    [InlineData("0.00.009", "0.00.010")]
    [InlineData("0.00.999", "0.01.000")]
    [InlineData("0.99.999", "1.00.000")]
    public void FormatNextVersion_FollowsZeroPaddedStyle(string? input, string expected)
    {
        Assert.Equal(expected, MenuConfig.FormatNextVersion(input));
    }

    [Fact]
    public async Task SaveAsync_IncrementsConfigVersionEachSave()
    {
        var path = Path.Combine(_tempDir, "versioned.json");
        var store = new JsonConfigStore(new FakePlatformService(), NullLogger<JsonConfigStore>.Instance, path);

        var loaded = await store.LoadAsync();
        Assert.Equal("0.00.000", loaded.Version);

        await store.SaveAsync(loaded);
        Assert.Equal("0.00.001", loaded.Version);

        await store.SaveAsync(loaded);
        Assert.Equal("0.00.002", loaded.Version);

        var reloaded = await store.LoadAsync();
        Assert.Equal("0.00.002", reloaded.Version);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private sealed class FakePlatformService : IPlatformService
    {
        public bool IsWindows => false;
        public bool IsLinux => true;
        public bool IsMacOS => false;
        public bool IsRunningInFlatpak => false;
        public string GetAppDataDirectory() => ".";
        public string GetConfigFilePath() => "./menu.json";
        public string GetLogsDirectory() => "./logs";
        public string GetRuntimeDirectory() => "./run";
        public (int X, int Y)? TryGetCursorPosition() => null;
        public bool TrySnapCursorTo(int x, int y) => false;
    }
}
