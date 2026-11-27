using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

public static class MenuConfigMigrator
{
    public static MenuConfig CreateDefaultConfig(IPlatformService? platform = null)
    {
        var isWindows = platform?.IsWindows ?? OperatingSystem.IsWindows();
        var isMac = platform?.IsMacOS ?? OperatingSystem.IsMacOS();

        var chromeCmd = isWindows ? "chrome.exe"
            : isMac ? "/Applications/Google Chrome.app"
            : "google-chrome";

        var steamCmd = isWindows ? "steam.exe"
            : isMac ? "/Applications/Steam.app"
            : "steam";

        var spotifyCmd = isWindows ? "spotify.exe"
            : isMac ? "/Applications/Spotify.app"
            : "spotify";

        return new MenuConfig
        {
            SchemaVersion = MenuConfig.CurrentSchemaVersion,
            Settings = new AppSettings(),
            Root = new MenuNode
            {
                Id = Guid.Empty,
                Name = "Home",
                Type = MenuNodeType.Category,
                Children = new List<MenuNode>
                {
                    new()
                    {
                        Id = Guid.NewGuid(),
                        Name = "Browsers",
                        Type = MenuNodeType.Category,
                        Children = new List<MenuNode>
                        {
                            new()
                            {
                                Id = Guid.NewGuid(),
                                Name = "YouTube (Chrome)",
                                Type = MenuNodeType.App,
                                AppDetails = new AppItemDetails
                                {
                                    Command = chromeCmd,
                                    Arguments = "--profile-directory=\"Default\" https://www.youtube.com"
                                }
                            }
                        }
                    },
                    new()
                    {
                        Id = Guid.NewGuid(),
                        Name = "Steam",
                        Type = MenuNodeType.App,
                        AppDetails = new AppItemDetails
                        {
                            Command = steamCmd,
                            Arguments = "-bigpicture"
                        }
                    },
                    new()
                    {
                        Id = Guid.NewGuid(),
                        Name = "Spotify",
                        Type = MenuNodeType.App,
                        AppDetails = new AppItemDetails
                        {
                            Command = spotifyCmd
                        }
                    }
                }
            }
        };
    }

    public static MenuConfig Migrate(MenuConfig? config)
    {
        if (config is null)
            return CreateDefaultConfig();

        if (config.SchemaVersion < MenuConfig.CurrentSchemaVersion)
        {
            config.SchemaVersion = MenuConfig.CurrentSchemaVersion;
        }

        config.Settings ??= new AppSettings();
        config.Settings.Normalize();

        config.Root ??= new MenuNode
        {
            Id = Guid.Empty,
            Name = "Home",
            Type = MenuNodeType.Category
        };

        NormalizeNode(config.Root, isRoot: true);
        return config;
    }

    public static bool ContainsExecutableCommands(MenuConfig config)
    {
        return HasCommandsRecursive(config.Root);
    }

    private static bool HasCommandsRecursive(MenuNode node)
    {
        if (node.Type == MenuNodeType.App && !string.IsNullOrWhiteSpace(node.AppDetails?.Command))
            return true;

        return node.Children.Any(HasCommandsRecursive);
    }

    private static void NormalizeNode(MenuNode node, bool isRoot)
    {
        if (isRoot)
        {
            node.Type = MenuNodeType.Category;
            if (string.IsNullOrWhiteSpace(node.Name))
                node.Name = "Home";
        }
        else if (node.Id == Guid.Empty)
        {
            node.Id = Guid.NewGuid();
        }

        node.Children ??= new List<MenuNode>();

        if (node.Type == MenuNodeType.App)
        {
            node.AppDetails ??= new AppItemDetails();
        }

        foreach (var child in node.Children)
        {
            NormalizeNode(child, isRoot: false);
        }
    }
}
