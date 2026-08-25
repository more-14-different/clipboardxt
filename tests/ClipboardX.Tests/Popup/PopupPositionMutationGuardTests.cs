using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class PopupPositionMutationGuardTests
{
    [Fact]
    public void TryConsumeDpiMoveAllowance_DecrementsOnlyForExternalMoves()
    {
        var guard = new PopupPositionMutationGuard();
        guard.AllowDpiMoves(2);
        guard.SetInternalMove(true);

        Assert.False(guard.TryConsumeDpiMoveAllowance());
        Assert.Equal(2, guard.RemainingDpiMoveAllowance);

        guard.SetInternalMove(false);
        Assert.True(guard.TryConsumeDpiMoveAllowance());
        Assert.True(guard.TryConsumeDpiMoveAllowance());
        Assert.False(guard.TryConsumeDpiMoveAllowance());
    }

    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, true, true)]
    [InlineData(true, true, true, false)]
    public void ShouldBlockExternalMove_RespectsResizeAndPopupState(
        bool isResizing,
        bool isDragging,
        bool popupVisible,
        bool expected)
    {
        var guard = new PopupPositionMutationGuard();

        Assert.Equal(expected, guard.ShouldBlockExternalMove(isResizing, isDragging, popupVisible));
    }

    [Fact]
    public void ShouldBlockExternalMove_UsesPresentationLock()
    {
        var guard = new PopupPositionMutationGuard();
        guard.SetPresentationLock(true);

        Assert.True(guard.ShouldBlockExternalMove(
            isResizing: false,
            isDragging: false,
            popupVisible: false));

        guard.SetInternalMove(true);
        Assert.False(guard.ShouldBlockExternalMove(
            isResizing: false,
            isDragging: false,
            popupVisible: false));
    }
}
