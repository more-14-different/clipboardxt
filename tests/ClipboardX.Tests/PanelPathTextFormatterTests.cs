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

    [Theory]
    [InlineData(true, (int)PanelPathItemKind.File, "粘贴完整路径和文件名", "粘贴文件名")]
    [InlineData(true, (int)PanelPathItemKind.Folder, "粘贴完整路径和文件夹名", "粘贴文件夹名")]
    [InlineData(true, (int)PanelPathItemKind.Mixed, "粘贴完整路径和文件(夹)名", "粘贴文件(夹)名")]
    [InlineData(false, (int)PanelPathItemKind.File, "复制文件文本", "复制文件名")]
    [InlineData(false, (int)PanelPathItemKind.Folder, "复制文件夹文本", "复制文件夹名")]
    [InlineData(false, (int)PanelPathItemKind.Mixed, "复制文件(夹)文本", "复制文件(夹)名")]
    public void MenuLabels_AdaptToSelectedItemKind(
        bool isPaste,
        int itemKind,
        string expectedGroup,
        string expectedItemName)
    {
        var labels = PanelPathTextMenuLabels.Create(
            isPaste,
            (PanelPathItemKind)itemKind);

        Assert.Equal(expectedGroup, labels.Group);
        Assert.Equal(expectedItemName, labels.ItemName);
    }

    [Theory]
    [InlineData(true, (int)PanelPathItemKind.File, "粘贴带引号的完整路径和文件名")]
    [InlineData(true, (int)PanelPathItemKind.Folder, "粘贴带引号的完整路径和文件夹名")]
    [InlineData(false, (int)PanelPathItemKind.Mixed, "复制带引号的完整路径和文件(夹)名")]
    public void QuotedFullPathLabel_AdaptsToSelectedItemKind(
        bool isPaste,
        int itemKind,
        string expected)
    {
        var labels = PanelPathTextMenuLabels.Create(
            isPaste,
            (PanelPathItemKind)itemKind);

        Assert.Equal(expected, labels.QuotedFullPath);
    }
}
