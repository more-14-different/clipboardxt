using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpDialogNavigationWorkerTests
{
    [Fact]
    public void Execute_WhenNavigationFails_DoesNotReadOrCollect()
    {
        var readCalled = false;
        var collectCalled = false;
        var worker = new FileJumpDialogNavigationWorker(
            (_, _, _) => false,
            _ => { readCalled = true; return "ignored"; },
            (_, _, _) => { collectCalled = true; return []; });

        var result = worker.Execute(Request());

        Assert.False(result.Navigated);
        Assert.False(readCalled);
        Assert.False(collectCalled);
    }

    [Fact]
    public void Execute_UsesObservedFolderForMemoryAndSettings()
    {
        string? collectedMemory = null;
        var candidates = new List<FileJumpCandidate>
        {
            new("Explorer", "C:\\observed")
        };
        var worker = new FileJumpDialogNavigationWorker(
            (_, _, _) => true,
            _ => " C:\\observed ",
            (_, memory, _) =>
            {
                collectedMemory = memory;
                return candidates;
            });

        var result = worker.Execute(Request());

        Assert.True(result.Navigated);
        Assert.Equal("C:\\observed", collectedMemory);
        Assert.Equal(" C:\\observed ", result.FolderForSettings);
        Assert.Same(candidates, result.Candidates);
    }

    [Fact]
    public void Execute_WhenReadFails_UsesRememberedFolderForCollection()
    {
        string? collectedMemory = null;
        var worker = new FileJumpDialogNavigationWorker(
            (_, _, _) => true,
            _ => throw new InvalidOperationException(),
            (_, memory, _) =>
            {
                collectedMemory = memory;
                return [];
            });

        var result = worker.Execute(Request());

        Assert.True(result.Navigated);
        Assert.Equal("C:\\remembered", collectedMemory);
        Assert.Equal("C:\\requested", result.FolderForSettings);
    }

    [Fact]
    public void Execute_WhenCollectionFails_PreservesSuccessfulNavigationResult()
    {
        var worker = new FileJumpDialogNavigationWorker(
            (_, _, _) => true,
            _ => "C:\\observed",
            (_, _, _) => throw new InvalidOperationException());

        var result = worker.Execute(Request());

        Assert.True(result.Navigated);
        Assert.Equal("C:\\observed", result.FolderForSettings);
        Assert.Null(result.Candidates);
    }

    private static FileJumpDialogNavigationRequest Request() => new(
        new IntPtr(42),
        "C:\\requested",
        AllowInject: true,
        RememberedFolder: "C:\\remembered",
        RecentFolders: ["C:\\recent"]);
}
