using System;
using System.IO;
using ClipboardManager;
using ClipboardManager.Services;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindItemActionTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "ClipboardX-QuickFindItemActionTests-" + Guid.NewGuid().ToString("N"));

    [Theory]
    [InlineData((int)PanelPathItemKind.File, "所选文件操作", "将所选文件复制到剪贴板")]
    [InlineData((int)PanelPathItemKind.Folder, "所选文件夹操作", "将所选文件夹复制到剪贴板")]
    [InlineData((int)PanelPathItemKind.Mixed, "所选文件(夹)操作", "将所选文件(夹)复制到剪贴板")]
    public void Labels_AdaptToSelectedItemKind(
        int itemKind,
        string expectedGroup,
        string expectedDefaultAction)
    {
        var labels = SelectedItemActionLabels.Create(
            (PanelPathItemKind)itemKind);

        Assert.Equal(expectedGroup, labels.Group);
        Assert.Equal(expectedDefaultAction, labels.CopyToClipboard);
    }

    [Theory]
    [InlineData((int)PanelPathItemKind.File, "文件", CommandIconKind.File, "直接打开文件", "普通打开文件", "以管理员身份打开文件", "用 Helix 打开文件", "用 Zed 打开文件")]
    [InlineData((int)PanelPathItemKind.Folder, "文件夹", CommandIconKind.Folder, "直接打开文件夹", "普通打开文件夹", "以管理员身份打开文件夹", "用 Helix 打开文件夹", "用 Zed 打开文件夹")]
    [InlineData((int)PanelPathItemKind.Mixed, "文件(夹)", CommandIconKind.FileFolder, "直接打开文件(夹)", "普通打开文件(夹)", "以管理员身份打开文件(夹)", "用 Helix 打开文件(夹)", "用 Zed 打开文件(夹)")]
    public void Presentation_AdaptsLabelsAndIconToSelectedItemKind(
        int itemKind,
        string expectedNoun,
        CommandIconKind expectedIcon,
        string expectedDirectOpen,
        string expectedOpenNormally,
        string expectedOpenAsAdministrator,
        string expectedOpenWithHelix,
        string expectedOpenWithZed)
    {
        var presentation = SelectedPathItemPresentation.Create(
            (PanelPathItemKind)itemKind);

        Assert.Equal(expectedNoun, presentation.Noun);
        Assert.Equal(expectedIcon, presentation.IconKind);
        Assert.Equal(expectedDirectOpen, presentation.DirectOpen);
        Assert.Equal(expectedOpenNormally, presentation.OpenNormally);
        Assert.Equal(expectedOpenAsAdministrator, presentation.OpenAsAdministrator);
        Assert.Equal(expectedOpenWithHelix, presentation.OpenWithHelix);
        Assert.Equal(expectedOpenWithZed, presentation.OpenWithZed);
    }

    [Fact]
    public void PrepareSources_CopyKeepsDirectChildrenForShellCollisionSemantics()
    {
        var destination = Directory.CreateDirectory(Path.Combine(_root, "destination")).FullName;
        var directFile = Path.Combine(destination, "direct.txt");
        File.WriteAllText(directFile, "direct");
        var nestedFolder = Directory.CreateDirectory(Path.Combine(destination, "nested")).FullName;
        var nestedFile = Path.Combine(nestedFolder, "nested.txt");
        File.WriteAllText(nestedFile, "nested");

        var sources = ExplorerQuickFindCurrentFolderTransferPlanner.PrepareSources(
            [directFile, nestedFile],
            destination,
            ShellFileTransferOperation.Copy);

        Assert.Equal([directFile, nestedFile], sources);
    }

    [Fact]
    public void PrepareSources_MoveSkipsItemsAlreadyInCurrentFolder()
    {
        var destination = Directory.CreateDirectory(Path.Combine(_root, "destination")).FullName;
        var directFile = Path.Combine(destination, "direct.txt");
        File.WriteAllText(directFile, "direct");
        var nestedFolder = Directory.CreateDirectory(Path.Combine(destination, "nested")).FullName;
        var nestedFile = Path.Combine(nestedFolder, "nested.txt");
        File.WriteAllText(nestedFile, "nested");

        var sources = ExplorerQuickFindCurrentFolderTransferPlanner.PrepareSources(
            [destination, directFile, nestedFile],
            destination,
            ShellFileTransferOperation.Move);

        Assert.Equal([nestedFile], sources);
    }

    [Theory]
    [InlineData((int)ShellFileTransferOperation.Copy)]
    [InlineData((int)ShellFileTransferOperation.Move)]
    public void PrepareSources_SkipsFolderThatContainsCurrentFolder(int operation)
    {
        var ancestor = Directory.CreateDirectory(Path.Combine(_root, "ancestor")).FullName;
        var destination = Directory.CreateDirectory(Path.Combine(ancestor, "destination")).FullName;

        var sources = ExplorerQuickFindCurrentFolderTransferPlanner.PrepareSources(
            [ancestor],
            destination,
            (ShellFileTransferOperation)operation);

        Assert.Empty(sources);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
