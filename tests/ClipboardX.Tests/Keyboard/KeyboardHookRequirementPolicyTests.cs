using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class KeyboardHookRequirementPolicyTests
{
    [Fact]
    public void IsRequired_ReturnsFalseForIdleContext()
    {
        var requirements = new KeyboardHookRequirements(
            PopupVisible: false,
            BatchMode: BatchPasteQueueMode.Off,
            BatchQueueCount: 0,
            AwaitingAltChordCleanup: false,
            AwaitingQueueCompletion: false,
            HasGlobalClipboardShortcutSounds: false,
            ReplacesSystemWinV: false,
            HasPendingPanelInputOwner: false);

        Assert.False(KeyboardHookRequirementPolicy.IsRequired(requirements));
    }

    [Theory]
    [InlineData(true, BatchPasteQueueMode.Off, 0, false, false, false, false, false)]
    [InlineData(false, BatchPasteQueueMode.Fifo, 1, false, false, false, false, false)]
    [InlineData(false, BatchPasteQueueMode.Off, 0, true, false, false, false, false)]
    [InlineData(false, BatchPasteQueueMode.Off, 0, false, true, false, false, false)]
    [InlineData(false, BatchPasteQueueMode.Off, 0, false, false, true, false, false)]
    [InlineData(false, BatchPasteQueueMode.Off, 0, false, false, false, true, false)]
    [InlineData(false, BatchPasteQueueMode.Off, 0, false, false, false, false, true)]
    public void IsRequired_ReturnsTrueForEachIndependentReason(
        bool popupVisible,
        BatchPasteQueueMode mode,
        int queueCount,
        bool awaitingAltCleanup,
        bool awaitingQueueCompletion,
        bool hasSounds,
        bool replacesWinV,
        bool hasPendingOwner)
    {
        var requirements = new KeyboardHookRequirements(
            popupVisible,
            mode,
            queueCount,
            awaitingAltCleanup,
            awaitingQueueCompletion,
            hasSounds,
            replacesWinV,
            hasPendingOwner);

        Assert.True(KeyboardHookRequirementPolicy.IsRequired(requirements));
    }

    [Fact]
    public void IsRequired_DoesNotKeepHookForQueueWhenModeIsOff()
    {
        var requirements = new KeyboardHookRequirements(
            PopupVisible: false,
            BatchMode: BatchPasteQueueMode.Off,
            BatchQueueCount: 5,
            AwaitingAltChordCleanup: false,
            AwaitingQueueCompletion: false,
            HasGlobalClipboardShortcutSounds: false,
            ReplacesSystemWinV: false,
            HasPendingPanelInputOwner: false);

        Assert.False(KeyboardHookRequirementPolicy.IsRequired(requirements));
    }
}
