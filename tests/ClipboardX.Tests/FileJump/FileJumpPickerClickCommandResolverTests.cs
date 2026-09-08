using ClipboardManager;
using static ClipboardManager.FileJumpPickerClickCommandResolver;

namespace ClipboardX.Tests;

public sealed class FileJumpPickerClickCommandResolverTests
{
    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    public void Resolve_NavigationPickerSwapsPlainAndCtrlClickActions(
        bool ctrl,
        bool commit,
        bool pasteText)
    {
        var command = Resolve(isTargetFolderMode: false, ctrl, shift: false);

        Assert.Equal(SelectionKind.Replace, command.Selection);
        Assert.Equal(commit, command.Commit);
        Assert.Equal(pasteText, command.PasteText);
    }

    [Fact]
    public void Resolve_UnmodifiedNavigationClickTransfersPath()
    {
        var command = Resolve(isTargetFolderMode: false, ctrl: false, shift: false);

        Assert.True(command.Commit);
        Assert.True(command.PasteText);
    }

    [Fact]
    public void Resolve_TargetPickerRetainsCtrlClickMultiSelection()
    {
        var command = Resolve(isTargetFolderMode: true, ctrl: true, shift: false);

        Assert.Equal(SelectionKind.Toggle, command.Selection);
        Assert.False(command.Commit);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resolve_ShiftClickExtendsSelectionWithoutCommitting(bool isTargetFolderMode)
    {
        var command = Resolve(isTargetFolderMode, ctrl: false, shift: true);

        Assert.Equal(SelectionKind.ExtendRange, command.Selection);
        Assert.False(command.Commit);
    }
}
