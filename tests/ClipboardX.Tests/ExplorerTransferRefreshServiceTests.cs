using ClipboardManager.Services;
using System.IO;

namespace ClipboardX.Tests;

public sealed class ExplorerTransferRefreshServiceTests
{
    [Fact]
    public void BuildAffectedFolders_IncludesSourceParentsAndDestinationsOnce()
    {
        var folders = ExplorerTransferRefreshService.BuildAffectedFolders(
            [@"C:\source\one.txt", @"C:\source\folder", @"D:\other\two.txt"],
            [@"E:\target", @"e:\TARGET\"]);

        Assert.Equal(
            [@"C:\source", @"D:\other", @"E:\target"],
            folders,
            StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildAffectedFolders_IgnoresInvalidAndEmptyPaths()
    {
        var folders = ExplorerTransferRefreshService.BuildAffectedFolders(
            ["", "   ", "\0invalid"],
            ["", "\0invalid"]);

        Assert.Empty(folders);
    }

    [Fact]
    public void IsAffectedFolder_NormalizesTrailingSeparatorsAndCase()
    {
        Assert.True(ExplorerTransferRefreshService.IsAffectedFolder(
            @"c:\TARGET\",
            [Path.GetFullPath(@"C:\target")]));
        Assert.False(ExplorerTransferRefreshService.IsAffectedFolder(
            @"C:\unrelated",
            [Path.GetFullPath(@"C:\target")]));
    }
}
