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

    [Fact]
    public void InPlaceDefaultOpen_UsesSingleFolderForImplicitExplorerSession()
    {
        var folder = Path.GetFullPath(".");

        Assert.Equal(
            folder,
            ExplorerQuickFindLaunchPolicy.TryGetFolderForInPlaceDefaultOpen(
                isExplicitSession: false,
                isDesktopSession: false,
                [folder]));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void InPlaceDefaultOpen_DoesNotReplaceExplicitOrDesktopWindow(
        bool isExplicitSession,
        bool isDesktopSession)
    {
        Assert.Null(
            ExplorerQuickFindLaunchPolicy.TryGetFolderForInPlaceDefaultOpen(
                isExplicitSession,
                isDesktopSession,
                [Path.GetFullPath(".")]));
    }

    [Fact]
    public void InPlaceDefaultOpen_RejectsFilesAndMultipleSelections()
    {
        var folder = Path.GetFullPath(".");
        var file = typeof(ExplorerQuickFindLaunchPolicyTests).Assembly.Location;

        Assert.Null(
            ExplorerQuickFindLaunchPolicy.TryGetFolderForInPlaceDefaultOpen(
                isExplicitSession: false,
                isDesktopSession: false,
                [file]));
        Assert.Null(
            ExplorerQuickFindLaunchPolicy.TryGetFolderForInPlaceDefaultOpen(
                isExplicitSession: false,
                isDesktopSession: false,
                [folder, file]));
    }
}
