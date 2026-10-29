using ClipboardManager.Services;
using System.IO;

namespace ClipboardX.Tests;

public sealed class ExplorerSelectionCollectorTests
{
    [Fact]
    public void SourceWindowArgument_RoundTripsWithoutDependingOnLaterForeground()
    {
        var source = new IntPtr(0x1234ABCD);
        var argument = FileTransferCommand.FormatSourceWindowArgument(source);

        Assert.Equal(source, FileTransferCommand.ReadSourceWindowArgument(
            [FileTransferCommand.CopyArgument, argument],
            new IntPtr(99)));
    }

    [Fact]
    public void SourceWindowArgument_UsesFallbackWhenMissingOrMalformed()
    {
        var fallback = new IntPtr(456);

        Assert.Equal(fallback, FileTransferCommand.ReadSourceWindowArgument(
            [FileTransferCommand.CopyArgument], fallback));
        Assert.Equal(fallback, FileTransferCommand.ReadSourceWindowArgument(
            [FileTransferCommand.CopyArgument, FileTransferCommand.SourceWindowArgumentPrefix + "not-hex"],
            fallback));
    }

    [Fact]
    public void ClipboardFallback_RestoresForeignDataWithoutSynchronousOleFlush()
    {
        var source = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(),
            "src", "ClipboardX.Windows", "Services", "ExplorerSelection",
            "ExplorerClipboardSelectionFallback.cs"));

        Assert.Contains("Clipboard.SetDataObject(backup, false)", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Clipboard.SetDataObject(backup, true)", source, StringComparison.Ordinal);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "clipboardx.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

}
