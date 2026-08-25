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

    [Theory]
    [InlineData("Progman")]
    [InlineData("progman")]
    [InlineData("WorkerW")]
    [InlineData("WORKERW")]
    public void IsDesktopHostClass_AcceptsDesktopHosts(string windowClass)
    {
        Assert.True(ExplorerSelectionCollector.IsDesktopHostClass(windowClass));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("CabinetWClass")]
    [InlineData("Shell_TrayWnd")]
    public void IsDesktopHostClass_RejectsOtherWindows(string? windowClass)
    {
        Assert.False(ExplorerSelectionCollector.IsDesktopHostClass(windowClass));
    }

    [Theory]
    [InlineData("CabinetWClass")]
    [InlineData("explorewclass")]
    [InlineData("Progman")]
    [InlineData("WORKERW")]
    public void IsExplorerHostClass_AcceptsExplorerAndDesktopHosts(string windowClass)
    {
        Assert.True(ExplorerSelectionCollector.IsExplorerHostClass(windowClass));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Notepad")]
    public void IsExplorerHostClass_RejectsOtherWindows(string? windowClass)
    {
        Assert.False(ExplorerSelectionCollector.IsExplorerHostClass(windowClass));
    }
}
