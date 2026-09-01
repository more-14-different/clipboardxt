using ClipboardManager.Services;
using System.IO;

namespace ClipboardX.Tests;

public sealed class FileTransferCommandTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(),
        "ClipboardX-FileTransferCommandTests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void TryCapture_CopyCommand_PreservesExplicitMultiSelectionAndRemovesDuplicates()
    {
        Directory.CreateDirectory(_tempDirectory);
        var file = Path.Combine(_tempDirectory, "one.txt");
        var folder = Path.Combine(_tempDirectory, "folder");
        File.WriteAllText(file, "one");
        Directory.CreateDirectory(folder);

        var captured = FileTransferCommand.TryCapture(
            [FileTransferCommand.CopyArgument, file, folder, file],
            out var request);

        Assert.True(captured);
        Assert.Equal(ShellFileTransferOperation.Copy, request.Operation);
        Assert.Equal([Path.GetFullPath(file), Path.GetFullPath(folder)], request.SourcePaths);
        Assert.True(request.AggregateAdjacent);
    }

    [Fact]
    public void ContextMenuCommand_PassesQuotedShellItemPath()
    {
        var command = ExplorerTransferContextMenuRegistration.BuildCommand(
            @"C:\Program Files\ClipboardX\ClipboardX.exe",
            FileTransferCommand.CopyArgument);

        Assert.Equal(
            "\"C:\\Program Files\\ClipboardX\\ClipboardX.exe\" --clipboardx-copy-to-selection \"%1\"",
            command);
    }

    [Fact]
    public void TryCapture_MoveCommand_IgnoresMissingExplicitPaths()
    {
        Directory.CreateDirectory(_tempDirectory);
        var file = Path.Combine(_tempDirectory, "move.txt");
        File.WriteAllText(file, "move");

        var captured = FileTransferCommand.TryCapture(
            [FileTransferCommand.MoveArgument, Path.Combine(_tempDirectory, "missing"), file],
            out var request);

        Assert.True(captured);
        Assert.Equal(ShellFileTransferOperation.Move, request.Operation);
        Assert.Equal([Path.GetFullPath(file)], request.SourcePaths);
    }

    [Fact]
    public void IsRequested_RecognizesSelectionCommands()
    {
        Assert.True(FileTransferCommand.IsRequested([FileTransferCommand.CopyArgument]));
        Assert.True(FileTransferCommand.IsRequested([FileTransferCommand.MoveArgument]));
        Assert.True(FileTransferCommand.IsRequested([FileTransferCommand.QuickFindArgument]));
        Assert.False(FileTransferCommand.IsRequested(["--unrelated"]));
    }

    [Fact]
    public void TryCapture_QuickFindAllowsEmptySelectionAndPreservesSourceWindow()
    {
        var captured = FileTransferCommand.TryCapture(
            [
                FileTransferCommand.QuickFindArgument,
                FileTransferCommand.FormatSourceWindowArgument(IntPtr.Zero),
            ],
            out var request);

        Assert.True(captured);
        Assert.True(request.OpenQuickFind);
        Assert.Empty(request.SourcePaths);
        Assert.Equal(0, request.SourceWindowHandle);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
            Directory.Delete(_tempDirectory, recursive: true);
    }
}
