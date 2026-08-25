using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpAutoInteractionTrackerTests
{
    [Fact]
    public void ArmAndDisarm_OwnDialogTargetLifecycle()
    {
        var tracker = new FileJumpAutoInteractionTracker();
        var dialog = new IntPtr(42);
        var root = new IntPtr(84);

        tracker.Arm(dialog, root);

        Assert.True(tracker.IsArmedFor(dialog));
        Assert.True(tracker.IsWithinArmedRoot(root));
        Assert.Equal(dialog, tracker.ArmedDialog);
        Assert.Equal(root, tracker.ArmedRoot);

        tracker.Disarm();

        Assert.Equal(IntPtr.Zero, tracker.ArmedDialog);
        Assert.Equal(IntPtr.Zero, tracker.ArmedRoot);
        Assert.False(tracker.IsWithinArmedRoot(IntPtr.Zero));
    }

    [Fact]
    public void FirstJumpDone_CanBeMarkedAndClearedIndependently()
    {
        var tracker = new FileJumpAutoInteractionTracker();
        var root = new IntPtr(84);
        tracker.Arm(new IntPtr(42), root);

        tracker.MarkFirstJumpDone(root);

        Assert.True(tracker.HasCompletedFirstJump(root));
        tracker.ClearFirstJumpDone();
        Assert.False(tracker.HasCompletedFirstJump(root));
        Assert.True(tracker.IsWithinArmedRoot(root));
    }

    [Fact]
    public void PickerOpened_CanBeMarkedAndClearedIndependently()
    {
        var tracker = new FileJumpAutoInteractionTracker();
        var root = new IntPtr(84);

        tracker.MarkPickerOpened(root);

        Assert.True(tracker.HasOpenedPicker(root));
        tracker.ClearPickerOpened();
        Assert.False(tracker.HasOpenedPicker(root));
    }
}
