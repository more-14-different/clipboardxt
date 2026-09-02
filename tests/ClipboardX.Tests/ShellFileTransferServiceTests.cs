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
