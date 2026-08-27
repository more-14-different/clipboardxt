using ClipboardManager.Services;

namespace ClipboardX.Tests;

public sealed class FileJumpCommitIntentResolverTests
{
    private readonly FileJumpCommitIntentResolver _resolver = new();

    [Theory]
    [InlineData(TargetFolderPickerPurpose.Export)]
    [InlineData(TargetFolderPickerPurpose.Copy)]
    [InlineData(TargetFolderPickerPurpose.Move)]
    public void Resolve_TargetFolderOperationTakesPrecedence(
        TargetFolderPickerPurpose purpose)
    {
        var intent = _resolver.Resolve(
            purpose,
            pasteText: true,
            dialogHwnd: new IntPtr(42),
            requestedPath: " raw path ",
            normalizedPath: "C:\\normalized");

        Assert.Equal(FileJumpCommitKind.TargetFolderOperation, intent.Kind);
        Assert.Equal("C:\\normalized", intent.ActionPath);
    }

    [Fact]
    public void Resolve_NavigatePasteProducesTransferTextIntent()
    {
        var intent = _resolver.Resolve(
            TargetFolderPickerPurpose.Navigate,
            pasteText: true,
            dialogHwnd: new IntPtr(42),
            requestedPath: " raw path ",
            normalizedPath: "C:\\normalized");

        Assert.Equal(FileJumpCommitKind.TransferText, intent.Kind);
        Assert.Equal(" raw path ", intent.ActionPath);
    }

    [Fact]
    public void Resolve_NavigateWithoutDialogProducesOpenFolderIntent()
    {
        var intent = _resolver.Resolve(
            TargetFolderPickerPurpose.Navigate,
            pasteText: false,
            dialogHwnd: IntPtr.Zero,
            requestedPath: " raw path ",
            normalizedPath: "C:\\normalized");

        Assert.Equal(FileJumpCommitKind.OpenFolder, intent.Kind);
        Assert.Equal("C:\\normalized", intent.ActionPath);
    }

    [Fact]
    public void Resolve_NavigateWithDialogPreservesRequestedPath()
    {
        var intent = _resolver.Resolve(
            TargetFolderPickerPurpose.Navigate,
            pasteText: false,
            dialogHwnd: new IntPtr(42),
            requestedPath: " raw path ",
            normalizedPath: "C:\\normalized");

        Assert.Equal(FileJumpCommitKind.NavigateDialog, intent.Kind);
        Assert.Equal(" raw path ", intent.ActionPath);
    }
}
