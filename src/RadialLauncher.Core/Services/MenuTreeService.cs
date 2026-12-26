using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.Core.Services;

public sealed class MenuTreeService
{
    public MenuNode? FindNode(MenuNode root, Guid id)
    {
        if (root.Id == id)
            return root;

        foreach (var child in root.Children)
        {
            var found = FindNode(child, id);
            if (found is not null)
                return found;
        }

        return null;
    }

    public MenuNode? FindParent(MenuNode root, Guid childId)
    {
        foreach (var child in root.Children)
        {
            if (child.Id == childId)
                return root;

            var found = FindParent(child, childId);
            if (found is not null)
                return found;
        }

        return null;
    }

    public MenuNode AddCategory(MenuNode parent, string name = "New Category")
    {
        if (parent.Type != MenuNodeType.Category)
            throw new InvalidOperationException("Items can only be added to a Category.");

        var node = new MenuNode
        {
            Id = Guid.NewGuid(),
            Name = GenerateUniqueSiblingName(parent, name),
            Type = MenuNodeType.Category
        };

        parent.Children.Add(node);
        return node;
    }

    public MenuNode AddApp(MenuNode parent, string name = "New App", string command = "")
    {
        if (parent.Type != MenuNodeType.Category)
            throw new InvalidOperationException("Items can only be added to a Category.");

        var node = new MenuNode
        {
            Id = Guid.NewGuid(),
            Name = GenerateUniqueSiblingName(parent, name),
            Type = MenuNodeType.App,
            AppDetails = new AppItemDetails
            {
                Command = command
            }
        };

        parent.Children.Add(node);
        return node;
    }

    public MenuNode? DuplicateNode(MenuNode root, Guid nodeId)
    {
        if (root.Id == nodeId)
            return null;

        var parent = FindParent(root, nodeId);
        if (parent is null)
            return null;

        var index = parent.Children.FindIndex(c => c.Id == nodeId);
        if (index < 0)
            return null;

        var original = parent.Children[index];
        var copy = CloneWithNewIds(original);
        copy.Name = GenerateUniqueSiblingName(parent, $"{original.Name} (Copy)");
        parent.Children.Insert(index + 1, copy);
        return copy;
    }

    public bool DeleteNode(MenuNode root, Guid nodeId)
    {
        if (root.Id == nodeId)
            return false;

        var parent = FindParent(root, nodeId);
        if (parent is null)
            return false;

        return parent.Children.RemoveAll(c => c.Id == nodeId) > 0;
    }

    public bool MoveUp(MenuNode root, Guid nodeId)
    {
        var parent = FindParent(root, nodeId);
        if (parent is null)
            return false;

        var index = parent.Children.FindIndex(c => c.Id == nodeId);
        if (index <= 0)
            return false;

        (parent.Children[index - 1], parent.Children[index]) = (parent.Children[index], parent.Children[index - 1]);
        return true;
    }

    public bool MoveDown(MenuNode root, Guid nodeId)
    {
        var parent = FindParent(root, nodeId);
        if (parent is null)
            return false;

        var index = parent.Children.FindIndex(c => c.Id == nodeId);
        if (index < 0 || index >= parent.Children.Count - 1)
            return false;

        (parent.Children[index + 1], parent.Children[index]) = (parent.Children[index], parent.Children[index + 1]);
        return true;
    }

    public bool MoveNode(MenuNode root, Guid nodeId, Guid targetParentId, int targetIndex)
    {
        if (root.Id == nodeId || nodeId == targetParentId)
            return false;

        var node = FindNode(root, nodeId);
        var currentParent = FindParent(root, nodeId);
        var targetParent = FindNode(root, targetParentId);

        if (node is null || currentParent is null || targetParent is null)
            return false;

        if (targetParent.Type != MenuNodeType.Category)
            return false;

        // Prevent moving a category into its own descendant
        if (node.Type == MenuNodeType.Category && FindNode(node, targetParentId) is not null)
            return false;

        var oldIndex = currentParent.Children.FindIndex(c => c.Id == nodeId);
        if (oldIndex < 0)
            return false;

        currentParent.Children.RemoveAt(oldIndex);

        if (ReferenceEquals(currentParent, targetParent) && oldIndex < targetIndex)
            targetIndex--;

        targetIndex = Math.Clamp(targetIndex, 0, targetParent.Children.Count);
        targetParent.Children.Insert(targetIndex, node);
        return true;
    }

    public ValidationSummary ValidateTree(MenuNode root, ICommandAvailabilityChecker commandChecker)
    {
        var issues = new List<ValidationIssue>();
        ValidateChildren(root, commandChecker, issues);
        return new ValidationSummary(issues);
    }

    private static void ValidateChildren(
        MenuNode parent,
        ICommandAvailabilityChecker commandChecker,
        List<ValidationIssue> issues)
    {
        var seenNames = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var seenShortcuts = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);

        foreach (var child in parent.Children)
        {
            var trimmedName = child.Name?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(trimmedName))
            {
                issues.Add(new ValidationIssue(child.Id, nameof(MenuNode.Name), "Name is required."));
            }
            else if (seenNames.ContainsKey(trimmedName))
            {
                issues.Add(new ValidationIssue(child.Id, nameof(MenuNode.Name),
                    $"Name '{trimmedName}' must be unique within this layer."));
            }
            else
            {
                seenNames[trimmedName] = child.Id;
            }

            var trimmedShortcut = child.ShortcutKey?.Trim() ?? string.Empty;
            if (!string.IsNullOrEmpty(trimmedShortcut))
            {
                if (seenShortcuts.ContainsKey(trimmedShortcut))
                {
                    issues.Add(new ValidationIssue(child.Id, nameof(MenuNode.ShortcutKey),
                        $"Shortcut key '{trimmedShortcut}' must be unique within this layer."));
                }
                else
                {
                    seenShortcuts[trimmedShortcut] = child.Id;
                }
            }

            if (child.Type == MenuNodeType.App)
            {
                var cmd = child.AppDetails?.Command?.Trim() ?? string.Empty;
                var launchType = child.AppDetails?.LaunchType ?? LaunchType.Executable;

                if (string.IsNullOrEmpty(cmd))
                {
                    var label = launchType switch
                    {
                        LaunchType.Flatpak => "Flatpak App ID is required.",
                        LaunchType.DesktopOrUrl => "URL or .desktop entry is required.",
                        LaunchType.OpenUrl => "Web address is required.",
                        LaunchType.OpenBrowser => "Web address is required (or 'home' for the home page).",
                        LaunchType.ShellCommand => "Shell command is required.",
                        LaunchType.KeyboardShortcut => "Keyboard shortcut is required.",
                        _ => "Executable path or command is required."
                    };
                    issues.Add(new ValidationIssue(child.Id, nameof(AppItemDetails.Command), label));
                }
                else if (launchType == LaunchType.Executable &&
                         !commandChecker.IsCommandAvailable(cmd, child.AppDetails?.WorkingDirectory))
                {
                    issues.Add(new ValidationIssue(child.Id, nameof(AppItemDetails.Command),
                        $"Executable '{cmd}' was not found at that path or on PATH."));
                }
            }
            else
            {
                ValidateChildren(child, commandChecker, issues);
            }
        }
    }

    private static string GenerateUniqueSiblingName(MenuNode parent, string baseName)
    {
        var existing = parent.Children
            .Select(c => c.Name.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!existing.Contains(baseName))
            return baseName;

        var counter = 2;
        while (existing.Contains($"{baseName} {counter}"))
            counter++;

        return $"{baseName} {counter}";
    }

    private static MenuNode CloneWithNewIds(MenuNode source)
    {
        return new MenuNode
        {
            Id = Guid.NewGuid(),
            Name = source.Name,
            IconPath = source.IconPath,
            Type = source.Type,
            AppDetails = source.AppDetails?.Clone(),
            Children = source.Children.Select(CloneWithNewIds).ToList()
        };
    }
}
