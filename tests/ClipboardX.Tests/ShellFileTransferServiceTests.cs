using ClipboardManager.Services;
using System.IO;

namespace ClipboardX.Tests;

public sealed class ShellFileTransferServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "ClipboardX-ShellFileTransferServiceTests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void BuildDestinationSteps_Copy_CopiesToEveryDistinctExistingFolder()
    {
        var first = CreateDirectory("first");
        var second = CreateDirectory("second");

        var steps = ShellFileTransferService.BuildDestinationSteps(
            [first, second, first.ToUpperInvariant(), Path.Combine(_root, "missing")],
            ShellFileTransferOperation.Copy);

        Assert.Equal(2, steps.Count);
        Assert.All(steps, step => Assert.Equal(ShellFileTransferOperation.Copy, step.Operation));
        Assert.Equal(new[] { first, second }, steps.Select(step => step.DestinationFolder));
    }

    [Fact]
    public void BuildDestinationSteps_MultipleMove_CopiesToEarlierFoldersAndMovesToLast()
    {
        var first = CreateDirectory("first");
        var second = CreateDirectory("second");
        var last = CreateDirectory("last");

        var steps = ShellFileTransferService.BuildDestinationSteps(
            [first, second, last],
            ShellFileTransferOperation.Move);

        Assert.Equal(
            new[]
            {
                new ShellFileTransferStep(first, ShellFileTransferOperation.Copy),
                new ShellFileTransferStep(second, ShellFileTransferOperation.Copy),
                new ShellFileTransferStep(last, ShellFileTransferOperation.Move),
            },
            steps);
    }

    [Fact]
    public void BuildDestinationSteps_SingleMove_RemainsAMove()
    {
        var destination = CreateDirectory("only");

        var step = Assert.Single(ShellFileTransferService.BuildDestinationSteps(
            [destination],
            ShellFileTransferOperation.Move));

        Assert.Equal(new ShellFileTransferStep(destination, ShellFileTransferOperation.Move), step);
    }

    [Fact]
    public void BuildMetadataPlan_CopyCountsSourceWithoutMovingMetadata()
    {
        var result = new ShellFileTransferResult(
            true,
            false,
            0,
            1,
            [new ShellFileTransferMapping(@"C:\source\item", @"D:\copy\item", ShellFileTransferOperation.Copy)]);

        var decision = Assert.Single(ShellFileTransferMetadataPlan.Build(
            ShellFileTransferOperation.Copy,
            result));

        Assert.Equal(@"C:\source\item", decision.SourcePath);
        Assert.Null(decision.MovedDestinationPath);
    }

    [Fact]
    public void BuildMetadataPlan_MultiTargetMoveUsesOnlyFinalMoveDestination()
    {
        var result = new ShellFileTransferResult(
            true,
            false,
            0,
            1,
            [
                new ShellFileTransferMapping(@"C:\source\item", @"D:\copy\item", ShellFileTransferOperation.Copy),
                new ShellFileTransferMapping(@"C:\source\item", @"E:\moved\item", ShellFileTransferOperation.Move),
            ]);

        var decision = Assert.Single(ShellFileTransferMetadataPlan.Build(
            ShellFileTransferOperation.Move,
            result));

        Assert.Equal(@"E:\moved\item", decision.MovedDestinationPath);
    }

    [Fact]
    public void BuildMetadataPlan_FailedOrSkippedItemsWithoutCompletionDoNotCount()
    {
        var result = new ShellFileTransferResult(false, true, 0, 2);

        Assert.Empty(ShellFileTransferMetadataPlan.Build(
            ShellFileTransferOperation.Move,
            result));
    }

    [Fact]
    public async Task ExecuteAsync_CopyReportsActualCompletedItemPath()
    {
        var sourceFolder = CreateDirectory("source");
        var destination = CreateDirectory("destination");
        var source = Path.Combine(sourceFolder, "mapped.txt");
        await File.WriteAllTextAsync(source, "mapped");

        var result = await ShellFileTransferService.ExecuteAsync(
            [source],
            destination,
            ShellFileTransferOperation.Copy);

        Assert.True(result.Succeeded);
        var mapping = Assert.Single(result.Completed);
        Assert.Equal(Path.GetFullPath(source), mapping.SourcePath, ignoreCase: true);
        Assert.Equal(Path.Combine(destination, "mapped.txt"), mapping.DestinationPath, ignoreCase: true);
        Assert.Equal(ShellFileTransferOperation.Copy, mapping.Operation);
    }

    [Fact]
    public async Task ExecuteAsync_MoveReportsActualCompletedItemPath()
    {
        var sourceFolder = CreateDirectory("move-source");
        var destination = CreateDirectory("move-destination");
        var source = Path.Combine(sourceFolder, "moved.txt");
        await File.WriteAllTextAsync(source, "moved");

        var result = await ShellFileTransferService.ExecuteAsync(
            [source],
            destination,
            ShellFileTransferOperation.Move);

        Assert.True(result.Succeeded);
        var mapping = Assert.Single(result.Completed);
        Assert.Equal(Path.GetFullPath(source), mapping.SourcePath, ignoreCase: true);
        Assert.Equal(Path.Combine(destination, "moved.txt"), mapping.DestinationPath, ignoreCase: true);
        Assert.Equal(ShellFileTransferOperation.Move, mapping.Operation);
        Assert.False(File.Exists(source));
    }

    [Fact]
    public async Task ExecuteAsync_CopyFolderReportsActualCompletedItemPath()
    {
        var sourceParent = CreateDirectory("folder-copy-source");
        var destination = CreateDirectory("folder-copy-destination");
        var source = Path.Combine(sourceParent, "project");
        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "child.txt"), "copied folder");

        var result = await ShellFileTransferService.ExecuteAsync(
            [source],
            destination,
            ShellFileTransferOperation.Copy);

        Assert.True(result.Succeeded);
        var mapping = Assert.Single(result.Completed);
        var copiedPath = Path.Combine(destination, "project");
        Assert.Equal(Path.GetFullPath(source), mapping.SourcePath, ignoreCase: true);
        Assert.Equal(copiedPath, mapping.DestinationPath, ignoreCase: true);
        Assert.Equal(ShellFileTransferOperation.Copy, mapping.Operation);
        Assert.True(File.Exists(Path.Combine(copiedPath, "child.txt")));
        Assert.True(Directory.Exists(source));
    }

    [Fact]
    public async Task ExecuteAsync_MoveFolderReportsActualCompletedItemPath()
    {
        var sourceParent = CreateDirectory("folder-move-source");
        var destination = CreateDirectory("folder-move-destination");
        var source = Path.Combine(sourceParent, "project");
        Directory.CreateDirectory(source);
        await File.WriteAllTextAsync(Path.Combine(source, "child.txt"), "moved folder");

        var result = await ShellFileTransferService.ExecuteAsync(
            [source],
            destination,
            ShellFileTransferOperation.Move);

        Assert.True(result.Succeeded);
        var mapping = Assert.Single(result.Completed);
        var movedPath = Path.Combine(destination, "project");
        Assert.Equal(Path.GetFullPath(source), mapping.SourcePath, ignoreCase: true);
        Assert.Equal(movedPath, mapping.DestinationPath, ignoreCase: true);
        Assert.Equal(ShellFileTransferOperation.Move, mapping.Operation);
        Assert.True(File.Exists(Path.Combine(movedPath, "child.txt")));
        Assert.False(Directory.Exists(source));
    }

    private string CreateDirectory(string name)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
