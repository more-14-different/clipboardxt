using ClipboardManager;
using System.IO;

namespace ClipboardX.Tests;

public sealed class FileDialogJumpPickerCommitPathTests
{
    [Fact]
    public void TryNormalizeExistingCommitPath_AcceptsExistingFolder()
    {
        var directory = Directory.CreateTempSubdirectory("ClipboardX-CommitPath-");
        try
        {
            var pathWithSeparator = directory.FullName + Path.DirectorySeparatorChar;

            Assert.True(FileDialogJumpPickerWindow.TryNormalizeExistingCommitPath(
                pathWithSeparator,
                out var normalized));
            Assert.Equal(directory.FullName, normalized, ignoreCase: true);
        }
        finally
        {
            directory.Delete();
        }
    }

    [Fact]
    public void TryNormalizeExistingCommitPath_RejectsMissingFolder()
    {
        var missing = Path.Combine(
            Path.GetTempPath(),
            "ClipboardX-MissingCommitPath-" + Guid.NewGuid().ToString("N"));

        Assert.False(FileDialogJumpPickerWindow.TryNormalizeExistingCommitPath(
            missing,
            out var normalized));
        Assert.Equal(missing, normalized, ignoreCase: true);
    }

    [Fact]
    public void TryNormalizeExistingCommitPath_RejectsFile()
    {
        var file = Path.GetTempFileName();
        try
        {
            Assert.False(FileDialogJumpPickerWindow.TryNormalizeExistingCommitPath(file, out _));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryNormalizeExistingCommitPath_RejectsBlankPath(string? path)
    {
        Assert.False(FileDialogJumpPickerWindow.TryNormalizeExistingCommitPath(path, out var normalized));
        Assert.Equal("", normalized);
    }
}
