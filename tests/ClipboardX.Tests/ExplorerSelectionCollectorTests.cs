using ClipboardManager.Services;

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

}
