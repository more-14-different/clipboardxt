using System.IO;
using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FolderUseCommandTests
{
    [Fact]
    public void TryParse_AcceptsExistingDirectoryAndSource()
    {
        var expected = Path.GetFullPath(Path.GetTempPath());

        var parsed = FolderUseCommand.TryParse(
            [FolderUseCommand.RecordArgument, expected, FolderUseCommand.SourceArgument, "ahk的win-c"],
            out var request);

        Assert.True(parsed);
        Assert.Equal(
            expected.TrimEnd(Path.DirectorySeparatorChar),
            request.Path.TrimEnd(Path.DirectorySeparatorChar),
            StringComparer.OrdinalIgnoreCase);
        Assert.Equal("ahk的win-c", request.Source);
    }

    [Fact]
    public void TryParse_RejectsMissingOrNonexistentDirectory()
    {
        Assert.False(FolderUseCommand.TryParse([FolderUseCommand.RecordArgument], out _));
        Assert.False(FolderUseCommand.TryParse(
            [FolderUseCommand.RecordArgument, Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))],
            out _));
    }
}
