using ClipboardManager;
using System.IO;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindLaunchPolicyTests
{
    [Fact]
    public void TryGetSingleSelectedFolder_AcceptsExactlyOneFolder()
    {
        Assert.Equal(
            Path.GetFullPath("."),
            ExplorerQuickFindLaunchPolicy.TryGetSingleSelectedFolder([Path.GetFullPath(".")]));
    }

    [Fact]
    public void TryGetSingleSelectedFolder_RejectsAFileOrMultipleItems()
    {
        var file = typeof(ExplorerQuickFindLaunchPolicyTests).Assembly.Location;

        Assert.Null(ExplorerQuickFindLaunchPolicy.TryGetSingleSelectedFolder([file]));
        Assert.Null(ExplorerQuickFindLaunchPolicy.TryGetSingleSelectedFolder(
            [Path.GetFullPath("."), file]));
    }

    [Fact]
    public void ResolveFolder_PrefersSingleSelectedFolder()
    {
        Assert.Equal(
            @"C:\selected",
            ExplorerQuickFindLaunchPolicy.ResolveFolder(
                @"C:\selected",
                @"C:\in-place",
                @"C:\desktop"));
    }

    [Fact]
    public void ResolveFolder_UsesInPlaceFolderWithoutSingleFolderSelection()
    {
        Assert.Equal(
            @"C:\in-place",
            ExplorerQuickFindLaunchPolicy.ResolveFolder(
                null,
                @"C:\in-place",
                @"C:\desktop"));
    }

    [Fact]
    public void ResolveFolder_FallsBackToDesktopWhenNoContextFolderExists()
    {
        Assert.Equal(
            @"C:\desktop",
            ExplorerQuickFindLaunchPolicy.ResolveFolder(null, null, @"C:\desktop"));
    }
}
