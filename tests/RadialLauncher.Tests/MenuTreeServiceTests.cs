using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using Xunit;

namespace RadialLauncher.Tests;

public sealed class MenuTreeServiceTests
{
    private readonly MenuTreeService _sut = new();

    private static MenuNode CreateRoot() => new()
    {
        Id = Guid.Empty,
        Name = "Home",
        Type = MenuNodeType.Category
    };

    [Fact]
    public void AddCategory_And_NestedLayers_WorksToArbitraryDepth()
    {
        var root = CreateRoot();
        var level1 = _sut.AddCategory(root, "Games");
        var level2 = _sut.AddCategory(level1, "Retro");
        var level3 = _sut.AddCategory(level2, "SNES");
        var app = _sut.AddApp(level3, "RetroArch", "retroarch");

        Assert.Single(root.Children);
        Assert.Equal("RetroArch", _sut.FindNode(root, app.Id)?.Name);
        Assert.Equal(level3.Id, _sut.FindParent(root, app.Id)?.Id);
    }

    [Fact]
    public void MoveUp_And_MoveDown_ReordersSiblings()
    {
        var root = CreateRoot();
        var first = _sut.AddApp(root, "First", "a");
        var second = _sut.AddApp(root, "Second", "b");
        var third = _sut.AddApp(root, "Third", "c");

        Assert.True(_sut.MoveDown(root, first.Id));
        Assert.Equal(new[] { second.Id, first.Id, third.Id }, root.Children.Select(c => c.Id));

        Assert.True(_sut.MoveUp(root, third.Id));
        Assert.Equal(new[] { second.Id, third.Id, first.Id }, root.Children.Select(c => c.Id));

        Assert.False(_sut.MoveUp(root, second.Id));
        Assert.False(_sut.MoveDown(root, first.Id));
    }

    [Fact]
    public void DuplicateNode_CreatesDeepCopyWithNewIds()
    {
        var root = CreateRoot();
        var cat = _sut.AddCategory(root, "Media");
        var app = _sut.AddApp(cat, "Spotify", "spotify");

        var copy = _sut.DuplicateNode(root, cat.Id);

        Assert.NotNull(copy);
        Assert.NotEqual(cat.Id, copy!.Id);
        Assert.Equal("Media (Copy)", copy.Name);
        Assert.Single(copy.Children);
        Assert.NotEqual(app.Id, copy.Children[0].Id);
        Assert.Equal("Spotify", copy.Children[0].Name);
    }

    [Fact]
    public void DeleteNode_RemovesNodeFromParent()
    {
        var root = CreateRoot();
        var cat = _sut.AddCategory(root, "Tools");
        var app = _sut.AddApp(cat, "Terminal", "konsole");

        Assert.True(_sut.DeleteNode(root, app.Id));
        Assert.Empty(cat.Children);
        Assert.False(_sut.DeleteNode(root, root.Id));
    }

    [Fact]
    public void MoveNode_PreventsMovingCategoryIntoOwnDescendant()
    {
        var root = CreateRoot();
        var parentCat = _sut.AddCategory(root, "Parent");
        var childCat = _sut.AddCategory(parentCat, "Child");

        Assert.False(_sut.MoveNode(root, parentCat.Id, childCat.Id, 0));
    }
}
