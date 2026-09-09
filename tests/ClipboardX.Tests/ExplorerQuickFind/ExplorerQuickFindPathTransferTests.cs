using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindPathTransferTests
{
    [Fact]
    public void FormatQuotedPaths_AlwaysQuotesEachFullPath()
    {
        var result = ExplorerQuickFindController.FormatQuotedPaths([
            @"C:\work\plain.txt",
            @"D:\folder with spaces",
        ]);

        Assert.Equal(
            $"\"C:\\work\\plain.txt\"{Environment.NewLine}\"D:\\folder with spaces\"",
            result);
    }

    [Fact]
    public void FormatQuotedPaths_SkipsBlankEntries()
    {
        Assert.Equal(
            "\"C:\\valid\"",
            ExplorerQuickFindController.FormatQuotedPaths(["", "  ", @"C:\valid"]));
    }
}
