using ClipboardManager.Services;

namespace ClipboardX.Tests;

public sealed class PanelPathTextFormatterTests
{
    [Theory]
    [InlineData((int)PanelPathTextFormat.FullPath, @"C:\work\parent\report.final.txt")]
    [InlineData((int)PanelPathTextFormat.QuotedFullPath, "\"C:\\work\\parent\\report.final.txt\"")]
    [InlineData((int)PanelPathTextFormat.ParentPath, @"C:\work\parent")]
    [InlineData((int)PanelPathTextFormat.QuotedParentPath, "\"C:\\work\\parent\"")]
    [InlineData((int)PanelPathTextFormat.ItemName, "report.final.txt")]
    [InlineData((int)PanelPathTextFormat.FileNameWithoutExtension, "report.final")]
    [InlineData((int)PanelPathTextFormat.ParentFolderName, "parent")]
    public void FormatSingle_ReturnsRequestedVariant(int format, string expected)
    {
        Assert.Equal(
            expected,
            PanelPathTextFormatter.FormatSingle(
                @"C:\work\parent\report.final.txt",
                (PanelPathTextFormat)format));
    }

    [Fact]
    public void Format_FolderNameHandlesEndingDirectorySeparator()
    {
        Assert.Equal(
            "child",
            PanelPathTextFormatter.FormatSingle(
                @"C:\work\parent\child\",
                PanelPathTextFormat.ItemName));
    }

    [Fact]
    public void Format_JoinsNonBlankResultsInSelectionOrder()
    {
        Assert.Equal(
            $"one.txt{Environment.NewLine}two.txt",
            PanelPathTextFormatter.Format(
                [@"C:\one.txt", " ", @"D:\two.txt"],
                PanelPathTextFormat.ItemName));
    }
}
