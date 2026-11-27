using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using Xunit;

namespace RadialLauncher.Tests;

public sealed class ValidationTests
{
    private readonly MenuTreeService _tree = new();

    [Fact]
    public void ValidateTree_RequiresNonEmptyUniqueNamesPerLayer()
    {
        var root = new MenuNode { Id = Guid.Empty, Name = "Home", Type = MenuNodeType.Category };
        _tree.AddApp(root, "", "steam");
        var catA = _tree.AddCategory(root, "Games");
        var dup = _tree.AddApp(root, "Spotify", "spotify");
        dup.Name = "Games"; // Duplicate name in same layer!
        _tree.AddApp(catA, "Steam", "steam");
        _tree.AddApp(root, "Steam", "steam"); // Same name in different layer is valid!

        var summary = _tree.ValidateTree(root, new FakeCommandChecker(available: true));

        Assert.False(summary.IsValid);
        Assert.Equal(2, summary.Issues.Count);
    }

    [Fact]
    public void ValidateTree_FlagsMissingExecutable()
    {
        var root = new MenuNode { Id = Guid.Empty, Name = "Home", Type = MenuNodeType.Category };
        var app = _tree.AddApp(root, "MissingApp", "does-not-exist");

        var summary = _tree.ValidateTree(root, new FakeCommandChecker(available: false));

        Assert.False(summary.IsValid);
        var issues = summary.GetIssuesForNode(app.Id);
        Assert.Single(issues);
        Assert.Equal(nameof(AppItemDetails.Command), issues[0].Field);
    }

    private sealed class FakeCommandChecker : ICommandAvailabilityChecker
    {
        private readonly bool _available;
        public FakeCommandChecker(bool available) => _available = available;
        public bool IsCommandAvailable(string command, string? workingDirectory = null) => _available;
        public bool IsAppAvailable(AppItemDetails? app) => _available;
    }
}
