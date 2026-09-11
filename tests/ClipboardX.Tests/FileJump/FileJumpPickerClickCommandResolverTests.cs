using ClipboardManager;
using static ClipboardManager.FileJumpPickerClickCommandResolver;

namespace ClipboardX.Tests;

public sealed class FileJumpPickerClickCommandResolverTests
{
    [Fact]
    public void Resolve_UnmodifiedNavigationClickMatchesEnterNavigation()
    {
        var command = Resolve(ctrl: false, shift: false);

        Assert.Equal(SelectionKind.Replace, command.Selection);
        Assert.True(command.Commit);
    }

    [Fact]
    public void Resolve_CtrlClickAlwaysTogglesSelectionWithoutCommitting()
    {
        var command = Resolve(ctrl: true, shift: false);

        Assert.Equal(SelectionKind.Toggle, command.Selection);
        Assert.False(command.Commit);
    }

    [Fact]
    public void Resolve_ShiftClickExtendsSelectionWithoutCommitting()
    {
        var command = Resolve(ctrl: false, shift: true);

        Assert.Equal(SelectionKind.ExtendRange, command.Selection);
        Assert.False(command.Commit);
    }
}
