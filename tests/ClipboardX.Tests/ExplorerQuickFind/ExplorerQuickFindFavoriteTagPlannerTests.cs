using ClipboardManager.Services;

namespace ClipboardX.Tests;

public sealed class ExplorerQuickFindFavoriteTagPlannerTests
{
    [Fact]
    public void BatchAddGroupsFilesByTheirOwnParentAndSkipsFolders()
    {
        var mutations = ExplorerQuickFindFavoriteTagPlanner.Build(
        [
            new(@"C:\clients\alpha\brief.docx", IsDirectory: false),
            new(@"C:\clients\beta\budget.xlsx", IsDirectory: false),
            new(@"D:\archive\alpha\notes.txt", IsDirectory: false),
            new(@"C:\clients\projects", IsDirectory: true),
        ], isAddingFavorites: true);

        Assert.Collection(
            mutations,
            alpha =>
            {
                Assert.Equal("alpha", alpha.Tag);
                Assert.Equal(
                    [@"C:\clients\alpha\brief.docx", @"D:\archive\alpha\notes.txt"],
                    alpha.Paths);
            },
            beta =>
            {
                Assert.Equal("beta", beta.Tag);
                Assert.Equal([@"C:\clients\beta\budget.xlsx"], beta.Paths);
            });
    }

    [Fact]
    public void SingleAddDoesNotCreateTagMutations()
    {
        var selection = new[]
        {
            new ExplorerQuickFindFavoriteSelection(@"C:\work\single.txt", IsDirectory: false),
        };

        Assert.Empty(ExplorerQuickFindFavoriteTagPlanner.Build(selection, isAddingFavorites: true));
    }

    [Fact]
    public void FavoriteRemovalDoesNotCreateTagMutations()
    {
        ExplorerQuickFindFavoriteSelection[] selection =
        [
            new(@"C:\work\first.txt", IsDirectory: false),
            new(@"D:\other\second.txt", IsDirectory: false),
        ];

        Assert.Empty(ExplorerQuickFindFavoriteTagPlanner.Build(selection, isAddingFavorites: false));
    }
}
