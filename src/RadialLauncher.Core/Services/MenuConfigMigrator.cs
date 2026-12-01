using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

public static class MenuConfigMigrator
{
    /// <summary>
    /// Configuration for a fresh install: Classic menu style and an empty menu. Nothing is pre-filled; the user adds their own items.
    /// </summary>
    public static MenuConfig CreateDefaultConfig(IPlatformService? platform = null)
    {
        return new MenuConfig
        {
            SchemaVersion = MenuConfig.CurrentSchemaVersion,
            Settings = new AppSettings { MenuStyle = MenuStyleMode.Classic },
            Root = new MenuNode
            {
                Id = Guid.Empty,
                Name = "Home",
                Type = MenuNodeType.Category,
                Children = new List<MenuNode>()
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

        config.GameLibrary ??= new List<GameLibraryEntry>();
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
